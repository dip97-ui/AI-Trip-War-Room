using TripWarRoom.Domain.Entities;

namespace TripWarRoom.Domain.Models;

/// <summary>
/// A concierge suggestion request after the traveller's question has been resolved into concrete
/// constraints (PRD 6.2). Any rule whose value is null is simply not applied.
/// </summary>
public sealed record SuggestionRequest(
    decimal? BudgetCeiling = null,
    IReadOnlyCollection<string>? RequiredDietaryTags = null,
    TimeOnly? SlotStart = null,
    TimeOnly? SlotEnd = null,
    double? AnchorLat = null,
    double? AnchorLng = null,
    double RadiusKm = 2.0,
    int TravelBufferMinutes = 30,
    string? Category = null);

public sealed record VenueEvaluation(
    Venue Venue,
    bool IsValid,
    IReadOnlyList<string> Rejections,
    double ProximityKm,
    double ProximityScore,
    double RatingScore,
    double BudgetHeadroomScore,
    double FinalScore);

public sealed record ConstraintMatchResult(
    IReadOnlyList<VenueEvaluation> Valid,
    IReadOnlyList<VenueEvaluation> Rejected)
{
    public int ConsideredCount => Valid.Count + Rejected.Count;
}
