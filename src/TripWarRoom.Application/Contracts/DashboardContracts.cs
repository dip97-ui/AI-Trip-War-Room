using TripWarRoom.Domain.Enums;

namespace TripWarRoom.Application.Contracts;

public sealed record TripSummaryResponse(Guid TripId, string Destination, DateOnly StartDate, DateOnly EndDate, TripStatus Status, int ItemCount, decimal PlannedTotal, bool IsLeader);

public sealed record RecommendationResponse(Guid VenueId, string Name, string Destination, string Category, decimal PricePerPerson, double Score, string Reason);

public sealed record SessionAnalyticsResponse(
    Guid TripId,
    string Destination,
    TimeSpan PlanningDuration,
    int PeakConcurrentPlanners,
    int ConciergeQuestions,
    int ConflictsFlagged,
    int ConflictsResolved,
    int ItemsPinned,
    int VotesResolved,
    IReadOnlyList<BudgetShareResponse> FinalPerPersonBudget);

public sealed record DashboardResponse(
    UserResponse Profile,
    IReadOnlyList<TripSummaryResponse> ActiveTrips,
    IReadOnlyList<SessionAnalyticsResponse> PastSessions,
    IReadOnlyList<RecommendationResponse> Recommendations);
