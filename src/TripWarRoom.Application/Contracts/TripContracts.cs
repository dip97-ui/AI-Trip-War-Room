using TripWarRoom.Domain.Enums;

namespace TripWarRoom.Application.Contracts;

public sealed record CreateTripRequest(string Destination, DateOnly StartDate, DateOnly EndDate, decimal TotalBudget, int? MaxParticipants);

public sealed record JoinTripRequest(string InviteCode, TripRole? Role);

public sealed record TripParticipantResponse(Guid UserId, string DisplayName, TripRole Role, bool IsLeader, decimal BudgetCeiling, IReadOnlyList<string> DietaryTags);

public sealed record TripResponse(
    Guid TripId,
    string Destination,
    DateOnly StartDate,
    DateOnly EndDate,
    int DayCount,
    decimal TotalBudget,
    int MaxParticipants,
    TripStatus Status,
    string InviteCode,
    Guid LeaderUserId,
    DateTimeOffset CreatedAt,
    IReadOnlyList<TripParticipantResponse> Participants);

public sealed record ChangeParticipantRoleRequest(TripRole Role);

public sealed record TransferLeadershipRequest(Guid NewLeaderUserId);
