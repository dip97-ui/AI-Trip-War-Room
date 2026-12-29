using TripWarRoom.Domain.Enums;
using TripWarRoom.Domain.Exceptions;

namespace TripWarRoom.Domain.Entities;

/// <summary>A pinned activity or lodging card on a trip's day-by-day canvas.</summary>
public class ItineraryItem
{
    private ItineraryItem() { }

    public ItineraryItem(Guid id, Guid tripId, Guid venueId, int dayIndex, TimeOnly startTime, TimeOnly endTime, Guid pinnedByUserId)
    {
        if (dayIndex < 0) throw new ValidationFailedException("Day index cannot be negative.");
        if (endTime <= startTime) throw new ValidationFailedException("An itinerary item must end after it starts.");

        Id = id;
        TripId = tripId;
        VenueId = venueId;
        DayIndex = dayIndex;
        StartTime = startTime;
        EndTime = endTime;
        PinnedByUserId = pinnedByUserId;
        LifecycleStage = LifecycleStage.Drafting;
        PositionVersion = 1;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }
    public Guid TripId { get; private set; }
    public Guid VenueId { get; private set; }
    public int DayIndex { get; private set; }
    public TimeOnly StartTime { get; private set; }
    public TimeOnly EndTime { get; private set; }
    public LifecycleStage LifecycleStage { get; private set; }
    public Guid PinnedByUserId { get; private set; }
    public Guid? LockedByUserId { get; private set; }

    /// <summary>Incremented on every accepted move. Clients must send the version they last saw (PRD 7.2).</summary>
    public int PositionVersion { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public bool OverlapsWith(ItineraryItem other) =>
        other.DayIndex == DayIndex && StartTime < other.EndTime && other.StartTime < EndTime;

    internal void ApplyMove(int dayIndex, TimeOnly startTime, TimeOnly endTime)
    {
        if (dayIndex < 0) throw new ValidationFailedException("Day index cannot be negative.");
        if (endTime <= startTime) throw new ValidationFailedException("An itinerary item must end after it starts.");
        DayIndex = dayIndex;
        StartTime = startTime;
        EndTime = endTime;
        PositionVersion++;
    }

    internal void SetStage(LifecycleStage stage) => LifecycleStage = stage;

    internal void MarkLocked(Guid lockedByUserId)
    {
        LifecycleStage = LifecycleStage.Locked;
        LockedByUserId = lockedByUserId;
    }

    internal void MarkUnlocked()
    {
        LifecycleStage = LifecycleStage.Drafting;
        LockedByUserId = null;
        PositionVersion++;
    }
}
