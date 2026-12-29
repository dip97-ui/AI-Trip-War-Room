namespace TripWarRoom.Application.Contracts;

public sealed record AskConciergeRequest(string Question, Guid? AnchorItemId);

public sealed record AppliedConstraints(
    decimal? BudgetCeiling,
    IReadOnlyList<string> RequiredDietaryTags,
    string? Category,
    TimeOnly? SlotStart,
    TimeOnly? SlotEnd,
    double? RadiusKm,
    string? AnchorDescription);

public sealed record SuggestedVenue(Guid VenueId, string Name, string Category, decimal PricePerPerson, IReadOnlyList<string> DietaryTags, string Hours, double Rating, double DistanceKm, double Score, string Description);

public sealed record RejectedVenue(Guid VenueId, string Name, IReadOnlyList<string> Reasons);

public sealed record AskConciergeResponse(
    string Answer,
    Guid? SuggestedVenueId,
    IReadOnlyList<string> SourceEvents,
    AppliedConstraints Constraints,
    IReadOnlyList<SuggestedVenue> Candidates,
    IReadOnlyList<RejectedVenue> Rejected,
    string Generator,
    DateTimeOffset GeneratedAt);
