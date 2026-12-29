using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Models;
using TripWarRoom.Domain.Services;
using Xunit;

namespace TripWarRoom.UnitTests;

public class ConstraintMatcherTests
{
    private static Venue MakeVenue(string name, string category, decimal price, string[] tags, string open, string close, double lat, double lng, double rating = 4.2) =>
        new(Guid.NewGuid(), "Lisbon, Portugal", name, category, price, tags,
            TimeOnly.Parse(open), TimeOnly.Parse(close), lat, lng, "Description for " + name, rating);

    private static List<Venue> Catalogue() =>
    [
        MakeVenue("Cheap Vegan", "dinner", 15m, ["vegan", "vegetarian"], "12:00", "23:00", 38.7139, -9.1394, 4.5),
        MakeVenue("Pricey Bistro", "dinner", 60m, ["vegetarian"], "12:00", "23:00", 38.7140, -9.1395, 4.8),
        MakeVenue("Lunch Only", "dinner", 20m, ["vegetarian"], "12:00", "15:00", 38.7141, -9.1396, 4.1),
        MakeVenue("Far Away", "dinner", 18m, ["vegetarian"], "12:00", "23:00", 38.7500, -9.2000, 4.9),
        MakeVenue("No Diet Tags", "dinner", 12m, [], "12:00", "23:00", 38.7142, -9.1397, 4.0),
        MakeVenue("Museum", "activity", 12m, [], "10:00", "18:00", 38.7130, -9.1390, 4.3)
    ];

    [Fact]
    public void BudgetCeiling_RejectsAnythingAboveIt()
    {
        var result = ConstraintMatcher.Match(new SuggestionRequest(BudgetCeiling: 25m), Catalogue());

        Assert.DoesNotContain(result.Valid, v => v.Venue.Name == "Pricey Bistro");
        Assert.Contains(result.Rejected, r => r.Venue.Name == "Pricey Bistro" && r.Rejections.Any(m => m.Contains("over the")));
    }

    [Fact]
    public void DietaryConstraint_RequiresEveryRequestedTag()
    {
        var result = ConstraintMatcher.Match(new SuggestionRequest(RequiredDietaryTags: ["vegan"]), Catalogue());

        Assert.Single(result.Valid);
        Assert.Equal("Cheap Vegan", result.Valid[0].Venue.Name);
        Assert.Contains(result.Rejected, r => r.Venue.Name == "No Diet Tags");
    }

    [Fact]
    public void OperatingHours_MustContainSlotPlusTravelBuffer()
    {
        var result = ConstraintMatcher.Match(new SuggestionRequest(
            SlotStart: new TimeOnly(14, 0), SlotEnd: new TimeOnly(16, 0), TravelBufferMinutes: 30), Catalogue());

        Assert.DoesNotContain(result.Valid, v => v.Venue.Name == "Lunch Only");
        Assert.Contains(result.Rejected, r => r.Venue.Name == "Lunch Only" && r.Rejections.Any(m => m.Contains("closes at")));
    }

    [Fact]
    public void Proximity_RejectsVenuesOutsideTheRadius()
    {
        var result = ConstraintMatcher.Match(new SuggestionRequest(
            AnchorLat: 38.7139, AnchorLng: -9.1394, RadiusKm: 2), Catalogue());

        Assert.DoesNotContain(result.Valid, v => v.Venue.Name == "Far Away");
        Assert.Contains(result.Rejected, r => r.Venue.Name == "Far Away" && r.Rejections.Any(m => m.Contains("outside")));
    }

    [Fact]
    public void CategoryFilter_OnlyKeepsMatchingCategory()
    {
        var result = ConstraintMatcher.Match(new SuggestionRequest(Category: "activity"), Catalogue());

        Assert.Single(result.Valid);
        Assert.Equal("Museum", result.Valid[0].Venue.Name);
    }

    [Fact]
    public void Ranking_PrefersCloserBetterRatedVenuesWithHeadroom()
    {
        var result = ConstraintMatcher.Match(new SuggestionRequest(
            BudgetCeiling: 30m, AnchorLat: 38.7139, AnchorLng: -9.1394, RadiusKm: 2), Catalogue());

        Assert.True(result.Valid.Count >= 2);
        Assert.Equal(result.Valid.OrderByDescending(v => v.FinalScore).First().Venue.Id, result.Valid[0].Venue.Id);
        Assert.Equal(1.0, ConstraintMatcher.ProximityWeight + ConstraintMatcher.RatingWeight + ConstraintMatcher.BudgetHeadroomWeight, 5);
    }

    /// <summary>
    /// PRD 6.2 acceptance criterion: 100% constraint compliance across at least 20 simulated requests.
    /// Every returned venue is re-checked against every active rule, not just one example.
    /// </summary>
    [Fact]
    public void TwentyFourSimulatedRequests_ReturnOnlyFullyCompliantVenues()
    {
        var catalogue = Catalogue();
        var random = new Random(20270315);
        var categories = new[] { "dinner", "activity", null };
        var tagSets = new[] { Array.Empty<string>(), new[] { "vegetarian" }, new[] { "vegan" } };

        for (var i = 0; i < 24; i++)
        {
            var request = new SuggestionRequest(
                BudgetCeiling: random.Next(10, 70),
                RequiredDietaryTags: tagSets[i % tagSets.Length],
                SlotStart: new TimeOnly(12, 0),
                SlotEnd: new TimeOnly(14, 0),
                AnchorLat: 38.7139 + (random.NextDouble() - 0.5) * 0.02,
                AnchorLng: -9.1394 + (random.NextDouble() - 0.5) * 0.02,
                RadiusKm: 1 + random.NextDouble() * 3,
                TravelBufferMinutes: 30,
                Category: categories[i % categories.Length]);

            var result = ConstraintMatcher.Match(request, catalogue);

            Assert.All(result.Valid, evaluation =>
            {
                Assert.True(evaluation.Venue.PricePerPerson <= request.BudgetCeiling!.Value);
                Assert.All(request.RequiredDietaryTags!, tag => Assert.True(evaluation.Venue.ServesDiet(tag)));
                Assert.True(evaluation.Venue.HoursOpen <= request.SlotStart!.Value.AddMinutes(-30));
                Assert.True(evaluation.Venue.HoursClose >= request.SlotEnd!.Value.AddMinutes(30));
                Assert.True(evaluation.ProximityKm <= request.RadiusKm);
                if (request.Category is not null) Assert.Equal(request.Category, evaluation.Venue.Category);
                Assert.Empty(evaluation.Rejections);
            });

            Assert.All(result.Rejected, evaluation => Assert.NotEmpty(evaluation.Rejections));
        }
    }
}
