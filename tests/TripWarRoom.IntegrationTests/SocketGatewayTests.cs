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

public class SocketGatewayTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private async Task<(HttpClient Client, AuthResponse Auth)> RegisterAsync()
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(
            $"{Guid.NewGuid():N}@example.com", "Socket Traveller", "boardroom1", UserRole.Planner, 60m, ["vegetarian"]), Json);
        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, auth);
    }

    private static async Task<JsonElement> ReadEventAsync(WebSocket socket, string expectedEvent, CancellationToken ct)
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

            if (frame.GetProperty("event").GetString() == expectedEvent) return frame;
        }
    }

    [Fact]
    public async Task TwoClientsInARoom_SecondClientReceivesTheBoardUpdate()
    {
        var (leader, auth) = await RegisterAsync();
        var start = new DateOnly(2027, 3, 1);
        var tripResponse = await leader.PostAsJsonAsync("/api/v1/trips",
            new CreateTripRequest("Lisbon, Portugal", start, start.AddDays(2), 400m, 6), Json);
        tripResponse.EnsureSuccessStatusCode();
        var trip = (await tripResponse.Content.ReadFromJsonAsync<TripResponse>(Json))!;

        var (planner, plannerAuth) = await RegisterAsync();
        var join = await planner.PostAsJsonAsync("/api/v1/trips/join", new JoinTripRequest(trip.InviteCode, TripRole.Planner), Json);
        join.EnsureSuccessStatusCode();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var socketClient = factory.Server.CreateWebSocketClient();

        using var leaderSocket = await socketClient.ConnectAsync(
            new Uri($"ws://localhost/ws/trips/{trip.TripId}?access_token={auth.AccessToken}"), timeout.Token);
        var leaderSnapshot = await ReadEventAsync(leaderSocket, "trip.sync.snapshot", timeout.Token);
        Assert.Equal(trip.TripId, leaderSnapshot.GetProperty("tripId").GetGuid());

        using var plannerSocket = await socketClient.ConnectAsync(
            new Uri($"ws://localhost/ws/trips/{trip.TripId}?access_token={plannerAuth.AccessToken}"), timeout.Token);
        var plannerSnapshot = await ReadEventAsync(plannerSocket, "trip.sync.snapshot", timeout.Token);
        Assert.Equal(0, plannerSnapshot.GetProperty("payload").GetProperty("items").GetArrayLength());

        var venues = await leader.GetFromJsonAsync<JsonElement>("/api/v1/destinations/Lisbon,%20Portugal/venues", Json);
        var venueId = venues.GetProperty("venues").EnumerateArray()
            .First(v => v.GetProperty("category").GetString() == "dinner").GetProperty("venueId").GetGuid();

        var pinFrame = JsonSerializer.Serialize(new
        {
            @event = "trip.board.pin",
            payload = new { venueId, dayIndex = 0, startTime = "19:00:00", endTime = "20:30:00" }
        });
        await leaderSocket.SendAsync(Encoding.UTF8.GetBytes(pinFrame), WebSocketMessageType.Text, true, timeout.Token);

        var update = await ReadEventAsync(plannerSocket, "trip.board.update", timeout.Token);
        var payload = update.GetProperty("payload");
        Assert.Equal(venueId, payload.GetProperty("venueId").GetGuid());
        Assert.Equal("Drafting", payload.GetProperty("lifecycleStage").GetString());

        await leaderSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
    }
}
