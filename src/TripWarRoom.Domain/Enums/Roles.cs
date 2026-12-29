namespace TripWarRoom.Domain.Enums;

/// <summary>Account-level role. Ordered so that a higher value implies the permissions of the lower ones.</summary>
public enum UserRole
{
    Viewer = 0,
    Planner = 1,
    Leader = 2,
    Admin = 3
}

/// <summary>Per-trip role assigned by the Trip Leader when a co-traveller joins.</summary>
public enum TripRole
{
    Viewer = 0,
    Planner = 1
}

public enum LifecycleStage
{
    Drafting = 0,
    Voting = 1,
    Locked = 2
}

public enum TripStatus
{
    Drafting = 0,
    Live = 1,
    Finalized = 2
}

public enum ChatMessageType
{
    Chat = 0,
    AiAnswer = 1,
    System = 2,
    Conflict = 3
}

public enum ConflictType
{
    Overlap = 0,
    BudgetBreach = 1
}

public enum VoteStatus
{
    Open = 0,
    Resolved = 1,
    Cancelled = 2
}
