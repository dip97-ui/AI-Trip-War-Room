using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Domain.Enums;
using Xunit;

namespace TripWarRoom.IntegrationTests;

public class TripFlowTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private async Task<(HttpClient Client, AuthResponse Auth)> RegisterAsync(string role = "Planner", decimal ceiling = 0m, params string[] tags)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(
            $"{Guid.NewGuid():N}@example.com", "Traveller", "boardroom1",
            Enum.Parse<UserRole>(role), ceiling, tags), Json);

        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, auth);
    }

    private async Task<TripResponse> CreateTripAsync(HttpClient client, decimal budget = 400m, int days = 3)
    {
        var start = new DateOnly(2027, 3, 1);
        var response = await client.PostAsJsonAsync("/api/v1/trips", new CreateTripRequest(
            "Lisbon, Portugal", start, start.AddDays(days - 1), budget, 6), Json);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TripResponse>(Json))!;
    }

    private static async Task<List<Guid>> DinnerVenuesAsync(HttpClient client, decimal maxPrice = 60m)
    {
        var venues = await client.GetFromJsonAsync<JsonElement>("/api/v1/destinations/Lisbon,%20Portugal/venues", Json);
        return venues.GetProperty("venues").EnumerateArray()
            .Where(v => v.GetProperty("category").GetString() == "dinner" && v.GetProperty("pricePerPerson").GetDecimal() <= maxPrice)
            .Select(v => v.GetProperty("venueId").GetGuid())
            .ToList();
    }

    [Fact]
    public async Task ProtectedEndpoint_RequiresToken()
    {
        var client = factory.CreateClient();
        var response = await client.GetAsync("/api/v1/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Viewer_CannotCreateATrip_ButPlannerCan()
    {
        var (viewer, _) = await RegisterAsync("Viewer");
        var start = new DateOnly(2027, 3, 1);
        var denied = await viewer.PostAsJsonAsync("/api/v1/trips",
            new CreateTripRequest("Lisbon, Portugal", start, start.AddDays(2), 400m, 4), Json);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        var (planner, auth) = await RegisterAsync("Planner");
        var trip = await CreateTripAsync(planner);
        Assert.False(string.IsNullOrWhiteSpace(trip.InviteCode));
        Assert.Equal(auth.User.Id, trip.Participants.Single(p => p.IsLeader).UserId);
        Assert.Equal(TripStatus.Live, trip.Status);
    }

    [Fact]
    public async Task StalePositionVersion_ReturnsConflictWithCurrentVersion()
    {
        var (client, _) = await RegisterAsync();
        var trip = await CreateTripAsync(client);
        var venueId = (await DinnerVenuesAsync(client, 25m)).First();

        var pinned = await client.PostAsJsonAsync($"/api/v1/trips/{trip.TripId}/items",
            new PinItemRequest(venueId, 0, new TimeOnly(19, 0), new TimeOnly(20, 30)), Json);
        pinned.EnsureSuccessStatusCode();
        var item = (await pinned.Content.ReadFromJsonAsync<ItineraryItemResponse>(Json))!;

        var moved = await client.PatchAsJsonAsync($"/api/v1/trips/{trip.TripId}/items/{item.ItemId}",
            new MoveItemRequest(1, new TimeOnly(12, 0), new TimeOnly(13, 0), item.PositionVersion), Json);
        moved.EnsureSuccessStatusCode();
        var afterMove = (await moved.Content.ReadFromJsonAsync<ItineraryItemResponse>(Json))!;
        Assert.Equal(item.PositionVersion + 1, afterMove.PositionVersion);

        var stale = await client.PatchAsJsonAsync($"/api/v1/trips/{trip.TripId}/items/{item.ItemId}",
            new MoveItemRequest(2, new TimeOnly(15, 0), new TimeOnly(16, 0), item.PositionVersion), Json);

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var problem = await stale.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(afterMove.PositionVersion, problem.GetProperty("currentVersion").GetInt32());
    }

    [Fact]
    public async Task Concierge_ReturnsOnlyConstraintValidVenues_AndCitesThem()
    {
        var (client, _) = await RegisterAsync("Planner", 80m, "vegetarian");
        var trip = await CreateTripAsync(client);

        var response = await client.PostAsJsonAsync($"/api/v1/trips/{trip.TripId}/ai/ask",
            new AskConciergeRequest("Suggest a vegetarian dinner under 25 per person", null), Json);

        response.EnsureSuccessStatusCode();
        var answer = (await response.Content.ReadFromJsonAsync<AskConciergeResponse>(Json))!;

        Assert.False(string.IsNullOrWhiteSpace(answer.Answer));
        Assert.NotEmpty(answer.SourceEvents);
        Assert.NotNull(answer.SuggestedVenueId);
        Assert.All(answer.Candidates, candidate =>
        {
            Assert.True(candidate.PricePerPerson <= 25m);
            Assert.Contains("vegetarian", candidate.DietaryTags);
        });
        Assert.Equal(25m, answer.Constraints.BudgetCeiling);
    }

    [Fact]
    public async Task Concierge_DeclinesRatherThanInventing_WhenNothingFits()
    {
        var (client, _) = await RegisterAsync("Planner", 80m, "vegetarian");
        var trip = await CreateTripAsync(client);

        var response = await client.PostAsJsonAsync($"/api/v1/trips/{trip.TripId}/ai/ask",
            new AskConciergeRequest("Suggest a vegan dinner under 2 per person", null), Json);

        response.EnsureSuccessStatusCode();
        var answer = (await response.Content.ReadFromJsonAsync<AskConciergeResponse>(Json))!;

        Assert.Null(answer.SuggestedVenueId);
        Assert.Empty(answer.Candidates);
        Assert.Contains("not suggested", answer.Answer, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ContestedVote_LocksTheWinner_AndRemovesTheLoser()
    {
        var (client, _) = await RegisterAsync();
        var trip = await CreateTripAsync(client);
        var dinners = await DinnerVenuesAsync(client);
        Assert.True(dinners.Count >= 2);

        async Task<ItineraryItemResponse> Pin(Guid venueId, int startHour)
        {
            var response = await client.PostAsJsonAsync($"/api/v1/trips/{trip.TripId}/items",
                new PinItemRequest(venueId, 0, new TimeOnly(startHour, 0), new TimeOnly(startHour + 1, 0)), Json);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<ItineraryItemResponse>(Json))!;
        }

        var a = await Pin(dinners[0], 19);
        var b = await Pin(dinners[1], 20);

        var opened = await client.PostAsJsonAsync($"/api/v1/trips/{trip.TripId}/votes",
            new OpenVoteRequest(0, new TimeOnly(19, 0), [a.ItemId, b.ItemId], 120), Json);
        opened.EnsureSuccessStatusCode();
        var vote = (await opened.Content.ReadFromJsonAsync<VoteResponse>(Json))!;

        var ballot = await client.PostAsJsonAsync($"/api/v1/trips/{trip.TripId}/votes/{vote.VoteId}/ballot",
            new CastVoteRequest(a.ItemId), Json);
        ballot.EnsureSuccessStatusCode();

        var resolved = await client.PostAsJsonAsync($"/api/v1/trips/{trip.TripId}/votes/{vote.VoteId}/resolve", new { }, Json);
        resolved.EnsureSuccessStatusCode();
        var result = (await resolved.Content.ReadFromJsonAsync<VoteResponse>(Json))!;

        Assert.Equal(a.ItemId, result.WinningItemId);
        Assert.Equal(VoteStatus.Resolved, result.Status);

        var board = await client.GetFromJsonAsync<BoardSnapshotResponse>($"/api/v1/trips/{trip.TripId}/board", Json);
        var winner = Assert.Single(board!.Items);
        Assert.Equal(a.ItemId, winner.ItemId);
        Assert.Equal(LifecycleStage.Locked, winner.LifecycleStage);
    }
}
