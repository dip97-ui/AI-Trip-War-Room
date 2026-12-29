using TripWarRoom.Domain.Exceptions;

namespace TripWarRoom.Domain.Services;

public sealed record MoneyShare(Guid UserId, decimal Amount);

public sealed record WeightedParticipant(Guid UserId, decimal Weight);

/// <summary>
/// Budget arithmetic. Everything is computed in integer cents and the remainder is handed out
/// deterministically, so the shares always sum back to the exact total (PRD 1.3: hard accuracy).
/// </summary>
public static class BudgetCalculator
{
    public static IReadOnlyList<MoneyShare> EvenSplit(decimal total, IReadOnlyCollection<Guid> participantIds)
    {
        if (participantIds.Count == 0) throw new ValidationFailedException("Cannot split a budget across zero participants.");

        var cents = ToCents(total);
        var baseShare = cents / participantIds.Count;
        var remainder = (int)(cents % participantIds.Count);

        var shares = new List<MoneyShare>(participantIds.Count);
        var index = 0;
        foreach (var id in participantIds)
        {
            var amount = baseShare + (index < remainder ? 1 : 0);
            shares.Add(new MoneyShare(id, FromCents(amount)));
            index++;
        }

        AssertSumsTo(shares.Sum(s => s.Amount), total);
        return shares;
    }

    public static IReadOnlyList<MoneyShare> WeightedSplit(decimal total, IReadOnlyCollection<WeightedParticipant> participants)
    {
        if (participants.Count == 0) throw new ValidationFailedException("Cannot split a budget across zero participants.");
        if (participants.Any(p => p.Weight <= 0)) throw new ValidationFailedException("Every participant needs a positive split weight.");

        var cents = ToCents(total);
        var totalWeight = participants.Sum(p => p.Weight);

        // Largest-remainder apportionment: floor every exact share, then hand the leftover cents to
        // the largest fractional remainders (ties broken by user id) so nothing is lost or invented.
        var exact = participants
            .Select(p => new { p.UserId, Exact = cents * p.Weight / totalWeight })
            .Select(x => new { x.UserId, Floor = (long)Math.Floor(x.Exact), Fraction = x.Exact - Math.Floor(x.Exact) })
            .ToList();

        var allocated = exact.Sum(x => x.Floor);
        var leftover = (int)(cents - allocated);

        var order = exact
            .OrderByDescending(x => x.Fraction)
            .ThenBy(x => x.UserId)
            .ToList();

        var shares = exact.ToDictionary(x => x.UserId, x => x.Floor);
        for (var i = 0; i < leftover; i++)
        {
            shares[order[i % order.Count].UserId] += 1;
        }

        var result = participants
            .Select(p => new MoneyShare(p.UserId, FromCents(shares[p.UserId])))
            .ToList();

        AssertSumsTo(result.Sum(s => s.Amount), total);
        return result;
    }

    /// <summary>
    /// Running per-person totals: each itinerary item's price is shared across the travellers attending
    /// that slot (the whole group when no attendee list is supplied).
    /// </summary>
    public static IReadOnlyDictionary<Guid, decimal> RunningTotals(
        IEnumerable<(Guid ItemId, decimal PricePerPerson, IReadOnlyCollection<Guid>? Attendees)> items,
        IReadOnlyCollection<Guid> tripParticipants)
    {
        var totals = tripParticipants.ToDictionary(id => id, _ => 0L);
        foreach (var item in items)
        {
            var attendees = item.Attendees is { Count: > 0 } ? item.Attendees : tripParticipants;
            var shares = EvenSplit(item.PricePerPerson, attendees);
            foreach (var share in shares)
            {
                totals[share.UserId] += ToCents(share.Amount);
            }
        }

        return totals.ToDictionary(kv => kv.Key, kv => FromCents(kv.Value));
    }

    public static long ToCents(decimal amount) => (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);

    public static decimal FromCents(long cents) => cents / 100m;

    private static void AssertSumsTo(decimal actual, decimal expected)
    {
        if (ToCents(actual) != ToCents(expected))
        {
            throw new InvalidOperationException($"Budget split lost money: shares sum to {actual} but the total is {expected}.");
        }
    }
}
