using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Enums;
using TripWarRoom.Domain.Exceptions;
using TripWarRoom.Domain.Services;
using Xunit;

namespace TripWarRoom.UnitTests;

public class BoardStateMachineTests
{
    private static readonly Guid TripId = Guid.NewGuid();
    private static readonly Guid VenueId = Guid.NewGuid();
    private static readonly Guid LeaderId = Guid.NewGuid();
    private static readonly Guid PlannerId = Guid.NewGuid();
    private static readonly Guid ViewerId = Guid.NewGuid();

    private static readonly BoardActor Leader = new(LeaderId, UserRole.Planner, TripRole.Planner, true);
    private static readonly BoardActor Planner = new(PlannerId, UserRole.Planner, TripRole.Planner, false);
    private static readonly BoardActor Viewer = new(ViewerId, UserRole.Viewer, TripRole.Viewer, false);

    private static ItineraryItem NewItem() =>
        new(Guid.NewGuid(), TripId, VenueId, 0, new TimeOnly(14, 0), new TimeOnly(15, 30), PlannerId);

    [Fact]
    public void NewItem_StartsDrafting_AtVersionOne()
    {
        var item = NewItem();

        Assert.Equal(LifecycleStage.Drafting, item.LifecycleStage);
        Assert.Equal(1, item.PositionVersion);
    }

    [Fact]
    public void Move_ByPlanner_IncrementsPositionVersion()
    {
        var item = NewItem();

        BoardStateMachine.Move(item, 1, new TimeOnly(9, 0), new TimeOnly(10, 0), 1, Planner);

        Assert.Equal(1, item.DayIndex);
        Assert.Equal(new TimeOnly(9, 0), item.StartTime);
        Assert.Equal(2, item.PositionVersion);
    }

    [Fact]
    public void Move_WithStaleVersion_ReportsCurrentVersion()
    {
        var item = NewItem();
        BoardStateMachine.Move(item, 1, new TimeOnly(9, 0), new TimeOnly(10, 0), 1, Planner);

        var conflict = Assert.Throws<PositionVersionConflictException>(() =>
            BoardStateMachine.Move(item, 2, new TimeOnly(11, 0), new TimeOnly(12, 0), 1, Leader));

        Assert.Equal(1, conflict.ExpectedVersion);
        Assert.Equal(2, conflict.CurrentVersion);
        Assert.Equal(1, item.DayIndex);
    }

    [Fact]
    public void Move_ByViewer_IsForbidden()
    {
        var item = NewItem();
        Assert.Throws<ForbiddenActionException>(() =>
            BoardStateMachine.Move(item, 1, new TimeOnly(9, 0), new TimeOnly(10, 0), 1, Viewer));
    }

    [Fact]
    public void LockedItem_CannotBeMovedByPlanner_ButLeaderCanOverride()
    {
        var item = NewItem();
        BoardStateMachine.Lock(item, Leader);

        Assert.Throws<IllegalStageTransitionException>(() =>
            BoardStateMachine.Move(item, 1, new TimeOnly(9, 0), new TimeOnly(10, 0), item.PositionVersion, Planner));

        BoardStateMachine.Move(item, 1, new TimeOnly(9, 0), new TimeOnly(10, 0), item.PositionVersion, Leader);
        Assert.Equal(1, item.DayIndex);
    }

    [Fact]
    public void VotingItem_CannotBeMovedByAnyone()
    {
        var item = NewItem();
        BoardStateMachine.OpenVote(item, Leader);

        Assert.Throws<IllegalStageTransitionException>(() =>
            BoardStateMachine.Move(item, 1, new TimeOnly(9, 0), new TimeOnly(10, 0), item.PositionVersion, Leader));
    }

    [Fact]
    public void Lock_IsLeaderOnly_AndUnlockRestoresDrafting()
    {
        var item = NewItem();

        Assert.Throws<ForbiddenActionException>(() => BoardStateMachine.Lock(item, Planner));

        BoardStateMachine.Lock(item, Leader);
        Assert.Equal(LifecycleStage.Locked, item.LifecycleStage);
        Assert.Equal(LeaderId, item.LockedByUserId);

        var versionWhileLocked = item.PositionVersion;
        BoardStateMachine.Unlock(item, Leader);
        Assert.Equal(LifecycleStage.Drafting, item.LifecycleStage);
        Assert.Equal(versionWhileLocked + 1, item.PositionVersion);
    }

    [Fact]
    public void VotingItem_CannotBeRemoved_AndLockedItemNeedsLeader()
    {
        var voting = NewItem();
        BoardStateMachine.OpenVote(voting, Leader);
        Assert.Throws<IllegalStageTransitionException>(() => BoardStateMachine.Remove(voting, Leader));

        var locked = NewItem();
        BoardStateMachine.Lock(locked, Leader);
        Assert.Throws<IllegalStageTransitionException>(() => BoardStateMachine.Remove(locked, Planner));
        BoardStateMachine.Remove(locked, Leader);
    }

    [Fact]
    public void Actor_IsDerivedFromTripMembership_NotFromRequestPayload()
    {
        var trip = new Trip(Guid.NewGuid(), LeaderId, "Lisbon, Portugal", new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 4), 600m, 6, "AB-7Q2K");
        trip.AddParticipant(LeaderId, TripRole.Planner);
        trip.AddParticipant(ViewerId, TripRole.Viewer);

        var leader = new User(LeaderId, "leader@example.com", "Leader", "hash", UserRole.Planner, 100m);
        var viewer = new User(ViewerId, "viewer@example.com", "Viewer", "hash", UserRole.Viewer, 100m);

        Assert.True(BoardActor.For(trip, leader).CanPin);
        Assert.False(BoardActor.For(trip, viewer).CanPin);
        Assert.True(BoardActor.For(trip, leader).CanLock);
    }
}
