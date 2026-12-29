using TripWarRoom.Domain.Enums;

namespace TripWarRoom.Domain.Models;

public sealed record ItineraryConflict(ConflictType Type, IReadOnlyList<Guid> ItemIds, string Details);
