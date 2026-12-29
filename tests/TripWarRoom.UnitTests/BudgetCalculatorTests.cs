using TripWarRoom.Domain.Exceptions;
using TripWarRoom.Domain.Services;
using Xunit;

namespace TripWarRoom.UnitTests;

public class BudgetCalculatorTests
{
    [Fact]
    public void EvenSplit_DistributesRemainderInCents_AndSumsExactly()
    {
        var people = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };

        var shares = BudgetCalculator.EvenSplit(100m, people);

        Assert.Equal(3, shares.Count);
        Assert.Equal(100m, shares.Sum(s => s.Amount));
        Assert.Equal(33.34m, shares[0].Amount);
        Assert.Equal(33.33m, shares[1].Amount);
        Assert.Equal(33.33m, shares[2].Amount);
    }

    [Theory]
    [InlineData("0.01", 3)]
    [InlineData("17.99", 4)]
    [InlineData("1200", 7)]
    [InlineData("33.33", 2)]
    [InlineData("999999.99", 11)]
    public void EvenSplit_NeverLosesOrInventsMoney(string totalText, int people)
    {
        var total = decimal.Parse(totalText, System.Globalization.CultureInfo.InvariantCulture);
        var ids = Enumerable.Range(0, people).Select(_ => Guid.NewGuid()).ToList();

        var shares = BudgetCalculator.EvenSplit(total, ids);

        Assert.Equal(total, shares.Sum(s => s.Amount));
        Assert.All(shares, s => Assert.True(s.Amount >= 0));
        Assert.Equal(people, shares.Select(s => s.UserId).Distinct().Count());
    }

    [Fact]
    public void WeightedSplit_AllocatesByWeight_AndSumsExactly()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();

        var shares = BudgetCalculator.WeightedSplit(100m, [
            new WeightedParticipant(a, 1m),
            new WeightedParticipant(b, 2m),
            new WeightedParticipant(c, 1m)
        ]);

        Assert.Equal(100m, shares.Sum(s => s.Amount));
        Assert.Equal(25m, shares.Single(s => s.UserId == a).Amount);
        Assert.Equal(50m, shares.Single(s => s.UserId == b).Amount);
        Assert.Equal(25m, shares.Single(s => s.UserId == c).Amount);
    }

    [Fact]
    public void WeightedSplit_WithAwkwardWeights_StaysExact()
    {
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToList();

        var shares = BudgetCalculator.WeightedSplit(10m, [
            new WeightedParticipant(ids[0], 1m),
            new WeightedParticipant(ids[1], 1m),
            new WeightedParticipant(ids[2], 1m)
        ]);

        Assert.Equal(10m, shares.Sum(s => s.Amount));
        Assert.Equal(3.34m, shares.Max(s => s.Amount));
        Assert.Equal(3.33m, shares.Min(s => s.Amount));
    }

    [Fact]
    public void RunningTotals_SpreadEachItemAcrossItsAttendees()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var items = new (Guid ItemId, decimal PricePerPerson, IReadOnlyCollection<Guid>? Attendees)[]
        {
            (Guid.NewGuid(), 30m, null),
            (Guid.NewGuid(), 10m, [a])
        };

        var totals = BudgetCalculator.RunningTotals(items, [a, b]);

        Assert.Equal(25m, totals[a]);
        Assert.Equal(15m, totals[b]);
    }

    [Fact]
    public void EvenSplit_RejectsEmptyGroup()
    {
        Assert.Throws<ValidationFailedException>(() => BudgetCalculator.EvenSplit(50m, []));
    }

    [Fact]
    public void WeightedSplit_RejectsNonPositiveWeight()
    {
        var id = Guid.NewGuid();
        Assert.Throws<ValidationFailedException>(() =>
            BudgetCalculator.WeightedSplit(50m, [new WeightedParticipant(id, 0m)]));
    }
}
