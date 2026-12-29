using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Enums;
using TripWarRoom.Domain.Services;
using Xunit;

namespace TripWarRoom.UnitTests;

public class ConflictDetectorTests
{
    private static readonly Guid TripId = Guid.NewGuid();
    private static readonly Guid UserA = Guid.NewGuid();
    private static readonly Guid UserB = Guid.NewGuid();

    private static ItineraryItem Item(int day, int startHour, int endHour)
    {
        return new ItineraryItem(Guid.NewGuid(), TripId, Guid.NewGuid(), day,
            new TimeOnly(startHour, 0), new TimeOnly(endHour, 0), UserA);
    }

    [Fact]
    public void OverlappingItemsOnTheSameDay_AreFlagged()
    {
        var first = Item(0, 14, 16);
        var second = Item(0, 15, 17);

        var conflicts = ConflictDetector.Detect([first, second], Prices(first, second), 500m, Ceilings());

        Assert.Contains(conflicts, c => c.Type == ConflictType.Overlap);
        Assert.Contains(first.Id, conflicts.First(c => c.Type == ConflictType.Overlap).ItemIds);
    }

    [Fact]
    public void BackToBackItems_AreNotConflicts()
    {
        var first = Item(0, 14, 16);
        var second = Item(0, 16, 18);

        var conflicts = ConflictDetector.Detect([first, second], Prices(first, second), 500m, Ceilings());

        Assert.DoesNotContain(conflicts, c => c.Type == ConflictType.Overlap);
    }

    [Fact]
    public void SameTimesOnDifferentDays_AreNotConflicts()
    {
        var first = Item(0, 14, 16);
        var second = Item(1, 14, 16);

        var conflicts = ConflictDetector.Detect([first, second], Prices(first, second), 500m, Ceilings());

        Assert.DoesNotContain(conflicts, c => c.Type == ConflictType.Overlap);
    }

    [Fact]
    public void ExceedingTheTripBudget_IsFlagged()
    {
        var first = Item(0, 9, 10);
        var second = Item(1, 9, 10);

        var conflicts = ConflictDetector.Detect([first, second], Prices(first, second, 300m), 500m, Ceilings());

        Assert.Contains(conflicts, c => c.Type == ConflictType.BudgetBreach && c.Details.Contains("over the trip budget"));
    }

    [Fact]
    public void ExceedingOneTravellersCeiling_IsFlaggedOnlyForThem()
    {
        var first = Item(0, 9, 10);
        var second = Item(1, 9, 10);

        var conflicts = ConflictDetector.Detect([first, second], Prices(first, second, 60m), 1000m,
            new Dictionary<Guid, decimal> { [UserA] = 100m, [UserB] = 0m });

        Assert.Contains(conflicts, c => c.Type == ConflictType.BudgetBreach && c.Details.Contains(UserA.ToString()));
        Assert.DoesNotContain(conflicts, c => c.Type == ConflictType.BudgetBreach && c.Details.Contains(UserB.ToString()));
    }

    [Fact]
    public void EmptyBoard_HasNoConflicts()
    {
        Assert.Empty(ConflictDetector.Detect([], new Dictionary<Guid, decimal>(), 500m, Ceilings()));
    }

    private static Dictionary<Guid, decimal> Prices(ItineraryItem a, ItineraryItem b, decimal price = 0m) =>
        new() { [a.Id] = price, [b.Id] = price };

    private static Dictionary<Guid, decimal> Ceilings() => new() { [UserA] = 0m, [UserB] = 0m };
}
