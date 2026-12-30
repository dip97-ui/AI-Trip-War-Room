using System.Net.WebSockets;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using TripWarRoom.Application.Abstractions;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Application.Services;
using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Exceptions;

namespace TripWarRoom.Api.Realtime;

/// <summary>
/// The board sync gateway. One socket per Trip Room, authenticated with the same JWT as the REST API,
/// carrying the PRD 7.3.4 event envelope in both directions. Every inbound event is dispatched to the
/// same application services the REST controllers use, so a socket can never bypass a rule.
/// </summary>
public sealed class TripSocketHandler(
    IServiceScopeFactory scopeFactory,
    RoomRegistry registry,
    ILogger<TripSocketHandler> logger)
{
    private const int MaxFrameBytes = 64 * 1024;

    public async Task HandleAsync(HttpContext context, Guid tripId)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("This endpoint only accepts WebSocket connections.");
            return;
        }

        var userId = ResolveUserId(context.User);
        if (userId is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsync("A valid access token is required to join a room.");
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var trips = scope.ServiceProvider.GetRequiredService<ITripRepository>();
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var board = scope.ServiceProvider.GetRequiredService<IBoardService>();

        try
        {
            await TripAccess.ResolveAsync(trips, users, tripId, userId.Value, context.RequestAborted);
        }
        catch (DomainException ex)
        {
            context.Response.StatusCode = ex is NotFoundException ? StatusCodes.Status404NotFound : StatusCodes.Status403Forbidden;
            await context.Response.WriteAsync(ex.Message);
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        var connectionId = registry.Add(tripId, userId.Value, socket);

        await RecordPresenceAsync(scope.ServiceProvider, tripId, userId.Value, joined: true);

        try
        {
            var snapshot = await board.GetSnapshotAsync(tripId, userId.Value, context.RequestAborted);
            await SendAsync(socket, new { @event = "trip.sync.snapshot", tripId, payload = snapshot, ts = Now() }, context.RequestAborted);

            await registry.PublishAsync(tripId, "trip.presence.update", new
            {
                participantId = userId.Value,
                action = "joined",
                participantCount = registry.ConnectedParticipants(tripId).Count
            }, context.RequestAborted);

            await ReceiveLoopAsync(context, scope.ServiceProvider, tripId, userId.Value, socket);
        }
        catch (OperationCanceledException)
        {
        }
        catch (WebSocketException ex)
        {
            logger.LogInformation(ex, "Socket for user {UserId} in room {TripId} closed unexpectedly.", userId, tripId);
        }
        finally
        {
            await registry.RemoveAsync(tripId, connectionId);
            await RecordPresenceAsync(scope.ServiceProvider, tripId, userId.Value, joined: false);
            await registry.PublishAsync(tripId, "trip.presence.update", new
            {
                participantId = userId.Value,
                action = "left",
                participantCount = registry.ConnectedParticipants(tripId).Count
            });
        }
    }

    private async Task ReceiveLoopAsync(HttpContext context, IServiceProvider services, Guid tripId, Guid userId, WebSocket socket)
    {
        var buffer = new byte[8 * 1024];
        var message = new MemoryStream();

        while (socket.State == WebSocketState.Open && !context.RequestAborted.IsCancellationRequested)
        {
            message.SetLength(0);
            WebSocketReceiveResult result;

            do
            {
                result = await socket.ReceiveAsync(buffer, context.RequestAborted);

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None);
                    return;
                }

                message.Write(buffer, 0, result.Count);
                if (message.Length > MaxFrameBytes)
                {
                    await SendErrorAsync(socket, "Frame too large. Keep board events under 64 KB.", context.RequestAborted);
                    return;
                }
            }
            while (!result.EndOfMessage);

            var json = Encoding.UTF8.GetString(message.ToArray());
            await DispatchAsync(services, tripId, userId, socket, json, context.RequestAborted);
        }
    }

    private async Task DispatchAsync(IServiceProvider services, Guid tripId, Guid userId, WebSocket socket, string json, CancellationToken ct)
    {
        SocketEnvelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<SocketEnvelope>(json, RoomRegistry.SerializerOptions);
        }
        catch (JsonException)
        {
            await SendErrorAsync(socket, "Could not parse that frame as JSON.", ct);
            return;
        }

        if (envelope?.Event is null)
        {
            await SendErrorAsync(socket, "Every frame needs an event name.", ct);
            return;
        }

        var payload = envelope.Payload;

        try
        {
            switch (envelope.Event)
            {
                case "trip.sync.ping":
                {
                    // Clients may send an integer or a fractional millisecond clock, so both are accepted.
                    long clientSentAt = 0;
                    if (payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("clientSentAt", out var sent))
                    {
                        if (!sent.TryGetInt64(out clientSentAt) && sent.TryGetDouble(out var fractional))
                        {
                            clientSentAt = (long)Math.Round(fractional);
                        }
                    }
                    await SendAsync(socket, new
                    {
                        @event = "trip.sync.pong",
                        tripId,
                        payload = new { clientSentAt, serverReceivedAt = Now() },
                        ts = Now()
                    }, ct);
                    break;
                }

                case "trip.board.pin":
                {
                    var request = Deserialize<PinItemRequest>(payload);
                    await services.GetRequiredService<IBoardService>().PinAsync(tripId, userId, request, ct);
                    break;
                }

                case "trip.board.move":
                {
                    var body = Deserialize<MoveItemPayload>(payload);
                    await services.GetRequiredService<IBoardService>()
                        .MoveAsync(tripId, userId, body.ItemId, new MoveItemRequest(body.DayIndex, body.StartTime, body.EndTime, body.PositionVersion), ct);
                    break;
                }

                case "trip.board.lock":
                {
                    var body = Deserialize<ItemIdPayload>(payload);
                    await services.GetRequiredService<IBoardService>().LockAsync(tripId, userId, body.ItemId, ct);
                    break;
                }

                case "trip.board.unlock":
                {
                    var body = Deserialize<ItemIdPayload>(payload);
                    await services.GetRequiredService<IBoardService>().UnlockAsync(tripId, userId, body.ItemId, ct);
                    break;
                }

                case "trip.board.remove":
                {
                    var body = Deserialize<ItemIdPayload>(payload);
                    await services.GetRequiredService<IBoardService>().RemoveAsync(tripId, userId, body.ItemId, ct);
                    break;
                }

                case "trip.chat.send":
                {
                    var body = Deserialize<ChatPayload>(payload);
                    await services.GetRequiredService<IChatService>().PostAsync(tripId, userId, body.Body, ct);
                    break;
                }

                case "trip.vote.open":
                {
                    var body = Deserialize<OpenVoteRequest>(payload);
                    await services.GetRequiredService<IVoteService>().OpenAsync(tripId, userId, body, ct);
                    break;
                }

                case "trip.vote.cast":
                {
                    var body = Deserialize<CastVotePayload>(payload);
                    await services.GetRequiredService<IVoteService>().CastAsync(tripId, userId, body.VoteId, new CastVoteRequest(body.ChoiceItemId), ct);
                    break;
                }

                case "trip.vote.resolve":
                {
                    var body = Deserialize<VoteIdPayload>(payload);
                    await services.GetRequiredService<IVoteService>().ResolveAsync(tripId, userId, body.VoteId, ct);
                    break;
                }

                case "trip.ai.ask":
                {
                    var body = Deserialize<AskConciergeRequest>(payload);
                    await services.GetRequiredService<IConciergeService>().AskAsync(tripId, userId, body, ct);
                    break;
                }

                default:
                    await SendErrorAsync(socket, $"Unknown event '{envelope.Event}'.", ct);
                    break;
            }
        }
        catch (DomainException ex)
        {
            await SendErrorAsync(socket, ex.Message, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Socket event {Event} failed for room {TripId}.", envelope.Event, tripId);
            await SendErrorAsync(socket, "The server could not apply that event.", ct);
        }
    }

    private async Task RecordPresenceAsync(IServiceProvider services, Guid tripId, Guid userId, bool joined)
    {
        try
        {
            var presence = services.GetRequiredService<IPresenceRepository>();
            var unitOfWork = services.GetRequiredService<IUnitOfWork>();
            await presence.AddAsync(new RoomPresenceEvent(Guid.NewGuid(), tripId, userId, joined, DateTimeOffset.UtcNow));
            await unitOfWork.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not record presence for room {TripId}.", tripId);
        }
    }

    private static async Task SendAsync(WebSocket socket, object envelope, CancellationToken ct)
    {
        if (socket.State != WebSocketState.Open) return;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(envelope, RoomRegistry.SerializerOptions);
        await socket.SendAsync(bytes, WebSocketMessageType.Text, true, ct);
    }

    private static Task SendErrorAsync(WebSocket socket, string message, CancellationToken ct) =>
        SendAsync(socket, new { @event = "trip.error", payload = new { message }, ts = Now() }, ct);

    private static T Deserialize<T>(JsonElement payload) where T : class
    {
        if (payload.ValueKind != JsonValueKind.Object)
        {
            throw new ValidationFailedException("This event needs a JSON object payload.");
        }

        return JsonSerializer.Deserialize<T>(payload.GetRawText(), RoomRegistry.SerializerOptions)
            ?? throw new ValidationFailedException("The event payload was empty.");
    }

    private static Guid? ResolveUserId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private sealed record SocketEnvelope(string? Event, JsonElement Payload);
    private sealed record MoveItemPayload(Guid ItemId, int DayIndex, TimeOnly StartTime, TimeOnly EndTime, int PositionVersion);
    private sealed record ItemIdPayload(Guid ItemId);
    private sealed record ChatPayload(string Body);
    private sealed record CastVotePayload(Guid VoteId, Guid ChoiceItemId);
    private sealed record VoteIdPayload(Guid VoteId);
}
