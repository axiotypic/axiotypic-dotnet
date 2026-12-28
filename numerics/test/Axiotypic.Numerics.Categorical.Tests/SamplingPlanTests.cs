// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling.Tables;

namespace Axiotypic.Numerics.Categorical.Tests;

public sealed class SamplingPlanTests
{
    [Fact]
    public void C09FixedTotalsUseTheTableOrderAndTheOriginalTypedKeys()
    {
        var a = TableAxis.Create<string>("rollover", ["no", "yes"]);
        var b = TableAxis.Create<string>("ejection", ["no", "yes"]);
        var c = TableAxis.Create<string>("severity", ["less severe", "severe"]);
        var table = CountTable.Create([a, b, c], [46, 9, 34, 29, 32, 19, 28, 37]);
        var renamed = TableAxis.Create<string>("rollover", ["no", "yes"], "Rolled over");
        TableAxis[] fixedAxes = [b, renamed];
        var plan = SamplingPlan.FixedBy(fixedAxes);
        fixedAxes[0] = c;
        var sample = plan.Apply(table);
        Assert.Same(b, plan.FixedAxes[0]);
        Assert.Same(table, sample.Table);
        Assert.Equal(SamplingKind.ProductMultinomial, sample.Kind);
        Assert.Equal([a, b], sample.FixedAxes);
        // The separately keyed synthetic reading gives four different trial counts.
        Assert.Equal([55L, 63L, 51L, 65L], sample.FixedTotals.ToArray());
        Assert.Equal([0, 0, 1, 1, 2, 2, 3, 3], sample.StratumByCell.ToArray());
        Assert.Equal(Enumerable.Range(0, 8), sample.ActiveCells.ToArray());
        Assert.Equal([80L, 38L, 60L, 56L], SamplingPlan.FixedBy(c, a).Apply(table).FixedTotals.ToArray());
        Assert.Equal([78L, 28L, 62L, 66L], SamplingPlan.FixedBy(b, c).Apply(table).FixedTotals.ToArray());
    }

    [Fact]
    public void AnImpossibleProfileAnEmptySampleAndAPossibleZeroAreDifferent()
    {
        var group = TableAxis.Create<int>("group", [1, 2, 3]);
        var outcome = TableAxis.Create<int>("outcome", [0, 1]);
        var mask = CellMask.Create([false, false, true, false, true, true]);
        var table = CountTable.Create([group, outcome], [0, 0, 0, 0, 0, 9], mask);
        var sample = SamplingPlan.FixedBy(group).Apply(table);
        Assert.Equal([0L, 0L, 9L], sample.FixedTotals.ToArray());
        Assert.False(sample.StratumSupport[0]);
        Assert.False(sample.IsEmptyStratum(0));
        Assert.True(sample.IsEmptyStratum(1));
        Assert.False(sample.IsEmptyStratum(2));
        Assert.Equal([-1, -1, 1, -1, 2, 2], sample.StratumByCell.ToArray());
        Assert.Equal([4, 5], sample.ActiveCells.ToArray());

        var single = SamplingPlan.FixedTotal.Apply(table);
        Assert.Equal(SamplingKind.Multinomial, single.Kind);
        Assert.Equal([9L], single.FixedTotals.ToArray());
        Assert.Equal([-1, -1, 0, -1, 0, 0], single.StratumByCell.ToArray());
        Assert.Equal([2, 4, 5], single.ActiveCells.ToArray());

        var independent = SamplingPlan.Poisson.Apply(table);
        Assert.Equal(SamplingKind.Poisson, independent.Kind);
        Assert.True(independent.FixedTotals.IsEmpty);
        Assert.Equal([2, 4, 5], independent.ActiveCells.ToArray());
        Assert.All(independent.StratumByCell.ToArray(), stratum => Assert.Equal(-1, stratum));
    }

    [Fact]
    public void C29TwoStructuralExclusionsLeaveFourteenLegalCellsIncludingAnObservedZero()
    {
        var axes = Enumerable.Range(0, 4).Select(i => TableAxis.Create<int>($"x{i}", [0, 1])).ToArray();
        var legal = Enumerable.Range(0, 16).Where(i => i != 3 && i != 11).ToArray();
        var mask = CellMask.Create(Enumerable.Range(0, 16).Select(i => i % 8 != 3).ToArray());
        var counts = Enumerable.Range(0, 16).Select(i => i % 8 == 3 ? 0L : i).ToArray();
        var table = CountTable.Create(axes, counts, mask);
        Assert.Equal(legal, SamplingPlan.Poisson.Apply(table).ActiveCells.ToArray());
        counts[11] = 1;
        Assert.Throws<ArgumentException>("counts", () => CountTable.Create(axes, counts, mask));
    }

    [Fact]
    public void AConditioningAxisMustMatchByNameTypeAndLevelOrder()
    {
        var a = TableAxis.Create<int>("a", [1, 2]);
        var table = CountTable.Create([a], [0, 0]);
        Assert.Throws<ArgumentException>("table", () => SamplingPlan.FixedTotal.Apply(table));
        Assert.Throws<ArgumentException>("axes", () => SamplingPlan.FixedBy(a, a));
        Assert.Throws<ArgumentOutOfRangeException>("axes", () => SamplingPlan.FixedBy());
        foreach (var other in new[]
        {
            TableAxis.Create<int>("A", [1, 2]),
            TableAxis.Create<int>("a", [2, 1]),
            TableAxis.Create<long>("a", [1, 2]),
        })
        {
            Assert.Throws<ArgumentException>("table", () => SamplingPlan.FixedBy(other).Apply(table));
        }
    }
}
