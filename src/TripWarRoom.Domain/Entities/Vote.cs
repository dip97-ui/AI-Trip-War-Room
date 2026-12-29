using TripWarRoom.Domain.Enums;
using TripWarRoom.Domain.Exceptions;

namespace TripWarRoom.Domain.Entities;

/// <summary>A timed vote on one contested itinerary slot (PRD 6.1 / 6.2 contested-slot voting).</summary>
public class Vote
{
    private Vote() { }

    public Vote(Guid id, Guid tripId, Guid openedByUserId, int dayIndex, TimeOnly slotStart, IReadOnlyCollection<Guid> candidateItemIds, DateTimeOffset closesAt)
    {
        if (candidateItemIds.Count < 2) throw new ValidationFailedException("A contested-slot vote needs at least two candidate items.");
        if (closesAt <= DateTimeOffset.UtcNow) throw new ValidationFailedException("A vote must close in the future.");

        Id = id;
        TripId = tripId;
        OpenedByUserId = openedByUserId;
        DayIndex = dayIndex;
        SlotStart = slotStart;
        CandidateItemIds = candidateItemIds.Distinct().ToList();
        OpenedAt = DateTimeOffset.UtcNow;
        ClosesAt = closesAt;
        Status = VoteStatus.Open;
    }

    public Guid Id { get; private set; }
    public Guid TripId { get; private set; }
    public Guid OpenedByUserId { get; private set; }
    public int DayIndex { get; private set; }
    public TimeOnly SlotStart { get; private set; }
    public List<Guid> CandidateItemIds { get; private set; } = [];
    public DateTimeOffset OpenedAt { get; private set; }
    public DateTimeOffset ClosesAt { get; private set; }
    public VoteStatus Status { get; private set; }
    public Guid? WinningItemId { get; private set; }
    public ICollection<VoteBallot> Ballots { get; private set; } = new List<VoteBallot>();

    public void Cast(Guid userId, Guid choiceItemId, DateTimeOffset now)
    {
        if (Status != VoteStatus.Open) throw new IllegalStageTransitionException("This vote is already closed.");
        if (now > ClosesAt) throw new IllegalStageTransitionException("This vote has passed its closing time.");
        if (!CandidateItemIds.Contains(choiceItemId)) throw new ValidationFailedException("The chosen item is not a candidate in this vote.");

        var existing = Ballots.FirstOrDefault(b => b.UserId == userId);
        if (existing is not null) Ballots.Remove(existing);
        Ballots.Add(new VoteBallot(Id, userId, choiceItemId, now));
    }

    /// <summary>
    /// Resolves the vote. Ties are broken deterministically by the earliest ballot cast for the tied
    /// options, then by the lower candidate id, so every client applies the same winner.
    /// </summary>
    public Guid Resolve()
    {
        if (Status != VoteStatus.Open) throw new IllegalStageTransitionException("This vote is already closed.");
        if (Ballots.Count == 0) throw new IllegalStageTransitionException("No ballots were cast, so there is nothing to apply.");

        var tallies = Ballots
            .GroupBy(b => b.ChoiceItemId)
            .Select(g => new
            {
                ItemId = g.Key,
                Votes = g.Count(),
                FirstCastAt = g.Min(b => b.CastAt)
            })
            .OrderByDescending(t => t.Votes)
            .ThenBy(t => t.FirstCastAt)
            .ThenBy(t => t.ItemId)
            .ToList();

        var winner = tallies[0].ItemId;
        WinningItemId = winner;
        Status = VoteStatus.Resolved;
        return winner;
    }
}
