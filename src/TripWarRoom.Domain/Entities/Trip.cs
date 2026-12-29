using TripWarRoom.Domain.Enums;
using TripWarRoom.Domain.Exceptions;

namespace TripWarRoom.Domain.Entities;

public class Trip
{
    private Trip() { }

    public Trip(Guid id, Guid leaderUserId, string destination, DateOnly startDate, DateOnly endDate, decimal totalBudget, int maxParticipants, string inviteCode)
    {
        if (string.IsNullOrWhiteSpace(destination)) throw new ValidationFailedException("Destination is required.");
        if (endDate < startDate) throw new ValidationFailedException("Trip end date cannot be before the start date.");
        if (totalBudget <= 0) throw new ValidationFailedException("Total budget must be greater than zero.");
        if (maxParticipants is < 2 or > 50) throw new ValidationFailedException("A trip room holds between 2 and 50 planners.");

        Id = id;
        LeaderUserId = leaderUserId;
        Destination = destination.Trim();
        StartDate = startDate;
        EndDate = endDate;
        TotalBudget = decimal.Round(totalBudget, 2, MidpointRounding.AwayFromZero);
        MaxParticipants = maxParticipants;
        InviteCode = inviteCode;
        Status = TripStatus.Drafting;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }
    public Guid LeaderUserId { get; private set; }
    public string Destination { get; private set; } = string.Empty;
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public decimal TotalBudget { get; private set; }
    public int MaxParticipants { get; private set; }
    public string InviteCode { get; private set; } = string.Empty;
    public TripStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public ICollection<TripParticipant> Participants { get; private set; } = new List<TripParticipant>();

    public int DayCount => EndDate.DayNumber - StartDate.DayNumber + 1;

    public TripParticipant AddParticipant(Guid userId, TripRole role)
    {
        var existing = Participants.FirstOrDefault(p => p.UserId == userId);
        if (existing is not null) return existing;
        if (Participants.Count >= MaxParticipants)
        {
            throw new ValidationFailedException($"Trip room is full ({MaxParticipants} planners).");
        }

        var participant = new TripParticipant(Id, userId, role, DateTimeOffset.UtcNow);
        Participants.Add(participant);
        if (Status == TripStatus.Drafting) Status = TripStatus.Live;
        return participant;
    }

    public void ChangeParticipantRole(Guid userId, TripRole role)
    {
        if (userId == LeaderUserId) throw new ForbiddenActionException("The Trip Leader's role cannot be downgraded.");
        var participant = Participants.FirstOrDefault(p => p.UserId == userId)
            ?? throw new NotFoundException("That user is not a participant of this trip.");
        participant.ChangeRole(role);
    }

    public void RemoveParticipant(Guid userId)
    {
        if (userId == LeaderUserId) throw new ForbiddenActionException("The Trip Leader cannot be removed from their own room.");
        var participant = Participants.FirstOrDefault(p => p.UserId == userId)
            ?? throw new NotFoundException("That user is not a participant of this trip.");
        Participants.Remove(participant);
    }

    public void TransferLeadership(Guid newLeaderUserId)
    {
        if (Participants.All(p => p.UserId != newLeaderUserId))
        {
            throw new NotFoundException("Leadership can only be transferred to a current participant.");
        }
        LeaderUserId = newLeaderUserId;
    }

    public void Finalize() => Status = TripStatus.Finalized;

    public void Reopen() => Status = TripStatus.Live;

    public bool IsParticipant(Guid userId) => userId == LeaderUserId || Participants.Any(p => p.UserId == userId);
}
