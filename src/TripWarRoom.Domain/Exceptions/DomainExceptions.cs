namespace TripWarRoom.Domain.Exceptions;

/// <summary>Base class for rule violations that map to a 4xx response.</summary>
public abstract class DomainException(string message) : Exception(message);

public sealed class ValidationFailedException(string message) : DomainException(message);

/// <summary>The client acted on a stale view of an itinerary item (see PRD 7.2 optimistic concurrency).</summary>
public sealed class PositionVersionConflictException(Guid itemId, int expectedVersion, int currentVersion)
    : DomainException($"Itinerary item {itemId} is at position version {currentVersion}, but the request expected {expectedVersion}.")
{
    public Guid ItemId { get; } = itemId;
    public int ExpectedVersion { get; } = expectedVersion;
    public int CurrentVersion { get; } = currentVersion;
}

/// <summary>The caller's role does not permit the action on this trip.</summary>
public sealed class ForbiddenActionException(string message) : DomainException(message);

public sealed class NotFoundException(string message) : DomainException(message);

public sealed class IllegalStageTransitionException(string message) : DomainException(message);

/// <summary>Raised by the persistence layer when a concurrent write lost the optimistic-concurrency race.</summary>
public sealed class ConcurrentUpdateException(string message) : DomainException(message);
