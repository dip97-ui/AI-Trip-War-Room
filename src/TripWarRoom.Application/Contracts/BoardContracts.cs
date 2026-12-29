using TripWarRoom.Domain.Enums;

namespace TripWarRoom.Application.Contracts;

public sealed record PinItemRequest(Guid VenueId, int DayIndex, TimeOnly StartTime, TimeOnly EndTime);

public sealed record MoveItemRequest(int DayIndex, TimeOnly StartTime, TimeOnly EndTime, int PositionVersion);

public sealed record ItineraryItemResponse(
    Guid ItemId,
    Guid VenueId,
    string VenueName,
    string Category,
    decimal PricePerPerson,
    int DayIndex,
    TimeOnly StartTime,
    TimeOnly EndTime,
    LifecycleStage LifecycleStage,
    int PositionVersion,
    Guid PinnedByUserId,
    Guid? LockedByUserId);

public sealed record BudgetShareResponse(Guid UserId, string DisplayName, decimal Total, decimal Ceiling, bool OverCeiling);

public sealed record BudgetSummaryResponse(decimal TotalBudget, decimal PlannedTotal, decimal Remaining, IReadOnlyList<BudgetShareResponse> PerPerson, bool OverBudget);

public sealed record ConflictResponse(ConflictType Type, IReadOnlyList<Guid> ItemIds, string Details);

public sealed record VoteResponse(Guid VoteId, Guid TripId, int DayIndex, TimeOnly SlotStart, IReadOnlyList<Guid> CandidateItemIds, DateTimeOffset ClosesAt, VoteStatus Status, Guid? WinningItemId, IReadOnlyDictionary<Guid, int> Tally);

public sealed record BoardSnapshotResponse(
    Guid TripId,
    string Destination,
    IReadOnlyList<ItineraryItemResponse> Items,
    BudgetSummaryResponse Budget,
    IReadOnlyList<ConflictResponse> Conflicts,
    IReadOnlyList<VoteResponse> Votes,
    IReadOnlyList<Guid> ConnectedParticipants,
    DateTimeOffset ServerTime);

public sealed record ChatMessageResponse(Guid MessageId, Guid? UserId, ChatMessageType Type, string Body, DateTimeOffset Ts);
