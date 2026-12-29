namespace TripWarRoom.Application.Contracts;

public sealed record OpenVoteRequest(int DayIndex, TimeOnly SlotStart, IReadOnlyList<Guid> CandidateItemIds, int ClosesInSeconds);

public sealed record CastVoteRequest(Guid ChoiceItemId);
