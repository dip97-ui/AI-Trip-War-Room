using TripWarRoom.Domain.Entities;

namespace TripWarRoom.Application.Abstractions;

public interface IPresenceRepository
{
    Task AddAsync(RoomPresenceEvent presenceEvent, CancellationToken ct = default);
    Task<IReadOnlyList<RoomPresenceEvent>> ListByTripAsync(Guid tripId, CancellationToken ct = default);
}
