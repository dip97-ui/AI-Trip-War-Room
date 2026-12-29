using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Enums;
using TripWarRoom.Domain.Models;

namespace TripWarRoom.Domain.Services;

/// <summary>
/// Re-evaluates a room's board and reports schedule overlaps and budget-ceiling breaches
/// (PRD 6.2 conflict detector). Pure and synchronous so it can run on every board mutation.
/// </summary>
public static class ConflictDetector
{
    public static IReadOnlyList<ItineraryConflict> Detect(
        IReadOnlyList<ItineraryItem> items,
        IReadOnlyDictionary<Guid, decimal> pricePerItem,
        decimal tripTotalBudget,
        IReadOnlyDictionary<Guid, decimal> participantCeilings)
    {
        var conflicts = new List<ItineraryConflict>();

        for (var i = 0; i < items.Count; i++)
        {
            for (var j = i + 1; j < items.Count; j++)
            {
                if (!items[i].OverlapsWith(items[j])) continue;

                conflicts.Add(new ItineraryConflict(
                    ConflictType.Overlap,
                    [items[i].Id, items[j].Id],
                    $"Day {items[i].DayIndex + 1}: {items[i].StartTime:HH\\:mm}-{items[i].EndTime:HH\\:mm} overlaps {items[j].StartTime:HH\\:mm}-{items[j].EndTime:HH\\:mm}."));
            }
        }

        var total = items.Sum(item => pricePerItem.TryGetValue(item.Id, out var price) ? price : 0m);
        if (tripTotalBudget > 0 && total > tripTotalBudget)
        {
            conflicts.Add(new ItineraryConflict(
                ConflictType.BudgetBreach,
                items.Select(i => i.Id).ToArray(),
                $"The pinned plan costs {total:0.00} per person in total, over the trip budget of {tripTotalBudget:0.00}."));
        }

        foreach (var (userId, ceiling) in participantCeilings)
        {
            if (ceiling <= 0 || total <= ceiling) continue;

            conflicts.Add(new ItineraryConflict(
                ConflictType.BudgetBreach,
                items.Select(i => i.Id).ToArray(),
                $"Traveller {userId} is at {total:0.00} against a declared ceiling of {ceiling:0.00}."));
        }

        return conflicts;
    }
}
