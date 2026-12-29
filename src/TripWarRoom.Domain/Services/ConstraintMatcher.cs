using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Models;

namespace TripWarRoom.Domain.Services;

/// <summary>
/// Hard-constraint filter plus weighted ranking for concierge suggestions (PRD 6.2).
/// A venue that fails any active constraint is rejected outright, with the reason kept so the
/// answer can explain itself and the tests can assert on the exact rule that fired.
/// </summary>
public static class ConstraintMatcher
{
    public const double ProximityWeight = 0.40;
    public const double RatingWeight = 0.30;
    public const double BudgetHeadroomWeight = 0.30;

    public static ConstraintMatchResult Match(SuggestionRequest request, IEnumerable<Venue> venues)
    {
        var requiredTags = (request.RequiredDietaryTags ?? [])
            .Select(t => t.Trim().ToLowerInvariant())
            .Where(t => t.Length > 0)
            .Distinct()
            .ToArray();

        var valid = new List<VenueEvaluation>();
        var rejected = new List<VenueEvaluation>();

        foreach (var venue in venues)
        {
            var rejections = new List<string>();

            if (!string.IsNullOrWhiteSpace(request.Category) &&
                !string.Equals(venue.Category, request.Category.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                rejections.Add($"category is '{venue.Category}', not '{request.Category}'");
            }

            if (request.BudgetCeiling is { } ceiling && venue.PricePerPerson > ceiling)
            {
                rejections.Add($"costs {venue.PricePerPerson:0.##} per person, over the {ceiling:0.##} ceiling");
            }

            var missingTags = requiredTags.Where(tag => !venue.ServesDiet(tag)).ToArray();
            if (missingTags.Length > 0)
            {
                rejections.Add($"does not carry the required dietary tag(s): {string.Join(", ", missingTags)}");
            }

            if (request.SlotStart is { } slotStart && request.SlotEnd is { } slotEnd)
            {
                var buffer = TimeSpan.FromMinutes(Math.Max(0, request.TravelBufferMinutes));
                var requiredOpenBy = slotStart.ToTimeSpan() - buffer;
                var requiredCloseBy = slotEnd.ToTimeSpan() + buffer;

                if (venue.HoursOpen.ToTimeSpan() > requiredOpenBy)
                {
                    rejections.Add($"opens at {venue.HoursOpen:HH\\:mm}, after the required {TimeOnly.FromTimeSpan(requiredOpenBy):HH\\:mm}");
                }

                if (venue.HoursClose.ToTimeSpan() < requiredCloseBy)
                {
                    rejections.Add($"closes at {venue.HoursClose:HH\\:mm}, before the required {TimeOnly.FromTimeSpan(requiredCloseBy):HH\\:mm}");
                }
            }

            var distanceKm = 0d;
            var proximityScore = 1d;
            if (request.AnchorLat is { } anchorLat && request.AnchorLng is { } anchorLng)
            {
                distanceKm = venue.DistanceKmTo(anchorLat, anchorLng);
                if (distanceKm > request.RadiusKm)
                {
                    rejections.Add($"is {distanceKm:0.00} km from the anchor, outside the {request.RadiusKm:0.##} km radius");
                }

                proximityScore = request.RadiusKm <= 0
                    ? 0
                    : Math.Clamp(1 - (distanceKm / request.RadiusKm), 0, 1);
            }

            var ratingScore = Math.Clamp(venue.Rating / 5d, 0, 1);
            var headroomScore = request.BudgetCeiling is { } budget && budget > 0
                ? Math.Clamp((double)((budget - venue.PricePerPerson) / budget), 0, 1)
                : 1d;

            var finalScore = rejections.Count > 0
                ? 0
                : (ProximityWeight * proximityScore) + (RatingWeight * ratingScore) + (BudgetHeadroomWeight * headroomScore);

            var evaluation = new VenueEvaluation(
                venue,
                rejections.Count == 0,
                rejections,
                distanceKm,
                proximityScore,
                ratingScore,
                headroomScore,
                Math.Round(finalScore, 4));

            if (evaluation.IsValid) valid.Add(evaluation);
            else rejected.Add(evaluation);
        }

        var ranked = valid
            .OrderByDescending(v => v.FinalScore)
            .ThenByDescending(v => v.Venue.Rating)
            .ThenBy(v => v.Venue.Id)
            .ToList();

        return new ConstraintMatchResult(ranked, rejected);
    }
}
