using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Domain.Enums;
using Xunit;

namespace TripWarRoom.IntegrationTests;

/// <summary>
/// The PRD requires RBAC on both entry points. The REST surface is covered elsewhere; these tests prove
/// the socket gateway cannot be used to get around a rule, and that a reconnect restores the board.
/// </summary>
public class SocketRbacTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private async Task<(HttpClient Client, AuthResponse Auth)> RegisterAsync(string role)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(
            $"{Guid.NewGuid():N}@example.com", $"{role} traveller", "boardroom1", Enum.Parse<UserRole>(role), 60m, ["vegetarian"]), Json);
        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, auth);
    }

    private async Task<TripResponse> RoomAsync(HttpClient leader)
    {
        var start = new DateOnly(2027, 4, 1);
        var response = await leader.PostAsJsonAsync("/api/v1/trips",
            new CreateTripRequest("Lisbon, Portugal", start, start.AddDays(1), 400m, 6), Json);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TripResponse>(Json))!;
    }

    private static async Task<JsonElement> ReadEventAsync(WebSocket socket, string expected, CancellationToken ct)
    {
        var buffer = new byte[32 * 1024];
        var builder = new MemoryStream();

        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, ct);
            builder.Write(buffer, 0, result.Count);
            if (!result.EndOfMessage) continue;

            var frame = JsonDocument.Parse(Encoding.UTF8.GetString(builder.ToArray())).RootElement;
            builder.SetLength(0);
            if (frame.GetProperty("event").GetString() == expected) return frame;
        }
    }

    [Fact]
    public async Task ViewerOnTheSocket_CannotPin_AndIsToldWhy()
    {
        var (leader, _) = await RegisterAsync("Planner");
        var trip = await RoomAsync(leader);

        var (viewer, viewerAuth) = await RegisterAsync("Viewer");
        var join = await viewer.PostAsJsonAsync("/api/v1/trips/join",
            new JoinTripRequest(trip.InviteCode, TripRole.Viewer), Json);
        join.EnsureSuccessStatusCode();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var socketClient = factory.Server.CreateWebSocketClient();
        using var socket = await socketClient.ConnectAsync(
            new Uri($"ws://localhost/ws/trips/{trip.TripId}?access_token={viewerAuth.AccessToken}"), timeout.Token);

        await ReadEventAsync(socket, "trip.sync.snapshot", timeout.Token);

        var venues = await leader.GetFromJsonAsync<JsonElement>("/api/v1/destinations/Lisbon,%20Portugal/venues", Json);
        var venueId = venues.GetProperty("venues").EnumerateArray().First().GetProperty("venueId").GetGuid();

        await socket.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            @event = "trip.board.pin",
            payload = new { venueId, dayIndex = 0, startTime = "19:00:00", endTime = "20:00:00" }
        })), WebSocketMessageType.Text, true, timeout.Token);

        var error = await ReadEventAsync(socket, "trip.error", timeout.Token);
        Assert.Contains("Planner", error.GetProperty("payload").GetProperty("message").GetString());

        var board = await leader.GetFromJsonAsync<BoardSnapshotResponse>($"/api/v1/trips/{trip.TripId}/board", Json);
        Assert.Empty(board!.Items);
    }

    [Fact]
    public async Task Reconnecting_ReturnsTheWholeBoardAgain()
    {
        var (leader, auth) = await RegisterAsync("Planner");
        var trip = await RoomAsync(leader);

        var venues = await leader.GetFromJsonAsync<JsonElement>("/api/v1/destinations/Lisbon,%20Portugal/venues", Json);
        var venueId = venues.GetProperty("venues").EnumerateArray().First().GetProperty("venueId").GetGuid();

        var pinned = await leader.PostAsJsonAsync($"/api/v1/trips/{trip.TripId}/items",
            new PinItemRequest(venueId, 0, new TimeOnly(18, 0), new TimeOnly(19, 0)), Json);
        pinned.EnsureSuccessStatusCode();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var socketClient = factory.Server.CreateWebSocketClient();
        var url = new Uri($"ws://localhost/ws/trips/{trip.TripId}?access_token={auth.AccessToken}");

        using (var first = await socketClient.ConnectAsync(url, timeout.Token))
        {
            await ReadEventAsync(first, "trip.sync.snapshot", timeout.Token);
            await first.CloseAsync(WebSocketCloseStatus.NormalClosure, "dropping", CancellationToken.None);
        }

        using var second = await socketClient.ConnectAsync(url, timeout.Token);
        var snapshot = await ReadEventAsync(second, "trip.sync.snapshot", timeout.Token);
        Assert.Equal(1, snapshot.GetProperty("payload").GetProperty("items").GetArrayLength());
    }
}
