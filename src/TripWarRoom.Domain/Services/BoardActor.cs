using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Enums;

namespace TripWarRoom.Domain.Services;

/// <summary>
/// Who is asking. Combines the account role with the role held inside this specific trip so the
/// board rules can be decided in one place instead of being scattered across controllers.
/// </summary>
public readonly record struct BoardActor(Guid UserId, UserRole AccountRole, TripRole TripRole, bool IsTripLeader)
{
    public static BoardActor For(Trip trip, User user)
    {
        var participant = trip.Participants.FirstOrDefault(p => p.UserId == user.Id);
        var tripRole = user.Id == trip.LeaderUserId
            ? TripRole.Planner
            : participant?.Role ?? TripRole.Viewer;

        return new BoardActor(user.Id, user.Role, tripRole, user.Id == trip.LeaderUserId);
    }

    public bool CanPin => IsTripLeader || TripRole == TripRole.Planner || AccountRole >= UserRole.Planner;

    public bool CanChat => true;

    /// <summary>Locking, unlocking and lock overrides are Leader-only, with Admin as the system-level escape hatch.</summary>
    public bool CanLock => IsTripLeader || AccountRole == UserRole.Admin;

    public bool CanModerate => IsTripLeader || AccountRole == UserRole.Admin;

    public bool CanUploadVenueData => AccountRole == UserRole.Admin;
}
