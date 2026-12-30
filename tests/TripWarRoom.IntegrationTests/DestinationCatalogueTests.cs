using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Domain.Enums;
using Xunit;

namespace TripWarRoom.IntegrationTests;

/// <summary>
/// The room form offers only destinations that have venues, so a visitor cannot open a room with an empty
/// catalogue by mistyping the city. That depends on this endpoint being right.
/// </summary>
public class DestinationCatalogueTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private async Task<HttpClient> RegisterAsync()
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(
            $"{Guid.NewGuid():N}@example.com", "Traveller", "boardroom1", UserRole.Planner, 0m, []), Json);

        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return client;
    }

    [Fact]
    public async Task Catalogue_lists_the_seeded_destination_with_its_venue_count()
    {
        var client = await RegisterAsync();

        var response = await client.GetAsync("/api/v1/destinations/catalogue");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var destinations = document.RootElement.GetProperty("destinations").EnumerateArray().ToList();

        var lisbon = Assert.Single(destinations);
        Assert.Equal("Lisbon, Portugal", lisbon.GetProperty("destination").GetString());
        Assert.True(lisbon.GetProperty("venueCount").GetInt32() >= 20);
    }

    [Fact]
    public async Task Catalogue_rejects_anonymous_callers()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/destinations/catalogue");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
