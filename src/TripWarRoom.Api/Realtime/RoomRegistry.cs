using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;
using TripWarRoom.Application.Abstractions;

namespace TripWarRoom.Api.Realtime;

/// <summary>
/// In-memory fan-out for every open Trip Room. One registry entry per room, one connection record per
/// open socket, and per-socket send locks so two concurrent broadcasts cannot interleave frames.
/// </summary>
public sealed class RoomRegistry(ILogger<RoomRegistry> logger) : ITripEventPublisher
{
    private sealed class Connection(Guid userId, WebSocket socket)
    {
        public Guid UserId { get; } = userId;
        public WebSocket Socket { get; } = socket;
        public SemaphoreSlim SendLock { get; } = new(1, 1);
    }

    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, Connection>> _rooms = new();

    public string Add(Guid tripId, Guid userId, WebSocket socket)
    {
        var connectionId = Guid.NewGuid().ToString("N");
        var room = _rooms.GetOrAdd(tripId, _ => new ConcurrentDictionary<string, Connection>());
        room[connectionId] = new Connection(userId, socket);
        logger.LogInformation("Socket {ConnectionId} joined room {TripId} (user {UserId}); {Count} connected.",
            connectionId, tripId, userId, room.Count);
        return connectionId;
    }

    public Task RemoveAsync(Guid tripId, string connectionId)
    {
        if (_rooms.TryGetValue(tripId, out var room))
        {
            if (room.TryRemove(connectionId, out var connection)) connection.SendLock.Dispose();
            if (room.IsEmpty) _rooms.TryRemove(tripId, out _);
        }

        return Task.CompletedTask;
    }

    public IReadOnlyCollection<Guid> ConnectedParticipants(Guid tripId) =>
        _rooms.TryGetValue(tripId, out var room)
            ? room.Values.Select(c => c.UserId).Distinct().ToList()
            : [];

    public async Task PublishAsync(Guid tripId, string eventName, object payload, CancellationToken ct = default)
    {
        if (!_rooms.TryGetValue(tripId, out var room) || room.IsEmpty) return;

        var frame = JsonSerializer.SerializeToUtf8Bytes(new
        {
            @event = eventName,
            tripId,
            payload,
            ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        }, SerializerOptions);

        foreach (var connection in room.Values)
        {
            if (connection.Socket.State != WebSocketState.Open) continue;

            await connection.SendLock.WaitAsync(ct);
            try
            {
                await connection.Socket.SendAsync(frame, WebSocketMessageType.Text, true, ct);
            }
            catch (Exception ex) when (ex is WebSocketException or ObjectDisposedException)
            {
                logger.LogDebug(ex, "Dropping frame for a closed socket in room {TripId}.", tripId);
            }
            finally
            {
                connection.SendLock.Release();
            }
        }
    }

    public static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };
}
