namespace TripWarRoom.Domain.Entities;

/// <summary>
/// One row per socket connect/disconnect. Persisted so session analytics can report a real
/// peak-concurrent-planners number instead of a guess (PRD 6.3 session analytics).
/// </summary>
public class RoomPresenceEvent
{
    private RoomPresenceEvent() { }

    public RoomPresenceEvent(Guid id, Guid tripId, Guid userId, bool joined, DateTimeOffset ts)
    {
        Id = id;
        TripId = tripId;
        UserId = userId;
        Joined = joined;
        Ts = ts;
    }

    public Guid Id { get; private set; }
    public Guid TripId { get; private set; }
    public Guid UserId { get; private set; }
    public bool Joined { get; private set; }
    public DateTimeOffset Ts { get; private set; }
}
