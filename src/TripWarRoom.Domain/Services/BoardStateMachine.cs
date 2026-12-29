using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Enums;
using TripWarRoom.Domain.Exceptions;

namespace TripWarRoom.Domain.Services;

/// <summary>
/// The itinerary item lifecycle from PRD 6.1: Drafting -> Voting -> Locked, plus the optimistic
/// concurrency rule that decides what happens when two planners move the same card at once.
/// </summary>
public static class BoardStateMachine
{
    public static void EnsureCanPin(BoardActor actor)
    {
        if (!actor.CanPin) throw new ForbiddenActionException("Only Planners and the Trip Leader can pin items to the board.");
    }

    public static void EnsureCanLock(BoardActor actor)
    {
        if (!actor.CanLock) throw new ForbiddenActionException("Only the Trip Leader can lock or unlock itinerary items.");
    }

    public static void EnsureCanModerate(BoardActor actor)
    {
        if (!actor.CanModerate) throw new ForbiddenActionException("Only the Trip Leader can moderate this room.");
    }

    public static void Move(ItineraryItem item, int dayIndex, TimeOnly startTime, TimeOnly endTime, int expectedPositionVersion, BoardActor actor)
    {
        EnsureCanPin(actor);

        if (item.LifecycleStage == LifecycleStage.Voting)
        {
            throw new IllegalStageTransitionException("This item is locked into a contested-slot vote and cannot be moved until the vote resolves.");
        }

        if (item.LifecycleStage == LifecycleStage.Locked && !actor.CanLock)
        {
            throw new IllegalStageTransitionException("This item is locked. Only the Trip Leader can override a lock.");
        }

        // Optimistic concurrency: the losing writer is told the current version instead of silently
        // overwriting the winner (PRD 7.2 design guidance, 9.4).
        if (item.PositionVersion != expectedPositionVersion)
        {
            throw new PositionVersionConflictException(item.Id, expectedPositionVersion, item.PositionVersion);
        }

        item.ApplyMove(dayIndex, startTime, endTime);
    }

    public static void OpenVote(ItineraryItem item, BoardActor actor)
    {
        if (!actor.CanPin && !actor.CanLock)
        {
            throw new ForbiddenActionException("Only Planners or the Trip Leader can open a vote.");
        }

        if (item.LifecycleStage != LifecycleStage.Drafting)
        {
            throw new IllegalStageTransitionException($"Only a Drafting item can enter a vote (this one is {item.LifecycleStage}).");
        }

        item.SetStage(LifecycleStage.Voting);
    }

    public static void Lock(ItineraryItem item, BoardActor actor)
    {
        EnsureCanLock(actor);
        if (item.LifecycleStage == LifecycleStage.Locked)
        {
            throw new IllegalStageTransitionException("This item is already locked.");
        }

        item.MarkLocked(actor.UserId);
    }

    public static void Unlock(ItineraryItem item, BoardActor actor)
    {
        EnsureCanLock(actor);
        if (item.LifecycleStage != LifecycleStage.Locked)
        {
            throw new IllegalStageTransitionException("Only a locked item can be unlocked.");
        }

        item.MarkUnlocked();
    }

    public static void Remove(ItineraryItem item, BoardActor actor)
    {
        EnsureCanPin(actor);
        if (item.LifecycleStage == LifecycleStage.Locked && !actor.CanLock)
        {
            throw new IllegalStageTransitionException("This item is locked. Only the Trip Leader can remove it.");
        }

        if (item.LifecycleStage == LifecycleStage.Voting)
        {
            throw new IllegalStageTransitionException("This item is in a contested-slot vote and cannot be removed.");
        }
    }
}
