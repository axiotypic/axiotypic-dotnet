// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using static Axiotypic.Statistics.Categorical.Tests.IpfTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class MarginProblemTests
{
    [Fact]
    public void ARequestKeepsItsOwnCopyOfTheArrays()
    {
        var (axes, margins) = Injury();
        var (first, last) = (axes[0], margins[2]);
        var offset = Offset.Fixed(new double[8]);
        var problem = MarginProblem.Create(axes, margins, offset: offset);
        axes[0] = Axis("other", 2);
        margins[2] = margins[0];
        Assert.Same(first, problem.Axes[0]);
        Assert.Same(last, problem.Margins[2]);
        Assert.Same(offset, problem.Offset);
        Assert.Equal(8, problem.Support.Length);
        Assert.True(problem.Support[7]);
    }

    [Fact]
    public void ACellNeedsTheSupportOfTheTableAndOfEveryMargin()
    {
        TableAxis[] axes = [Axis("a", 2), Axis("b", 3)];
        var b = CountTable.Create([axes[1]], [2, 0, 5], CellMask.Create([true, false, true]));
        var a = CountTable.Create([axes[0]], [3, 4]);
        var support = CellMask.Create([true, true, true, true, true, false]);
        var problem = MarginProblem.Create(axes, [a, b], support);
        bool[] expected = [true, false, true, true, false, false];
        Assert.Equal(expected, Enumerable.Range(0, 6).Select(cell => problem.Support[cell]));
    }

    [Fact]
    public void AMarginLocatesCellsInItsOwnOrder()
    {
        TableAxis[] axes = [Axis("a", 2), Axis("one", 1), Axis("b", 3), Axis("c", 4)];
        var margin = CountTable.Create([axes[3], axes[1], axes[0]], new long[8]);
        var problem = MarginProblem.Create(axes, [margin]);
        for (var cell = 0; cell < 24; cell++)
            Assert.Equal(margin.GetIndex(cell % 4, 0, cell / 12), problem.Locate(0, cell));
    }

    [Fact]
    public void AMalformedRequestNamesTheArgument()
    {
        TableAxis[] axes = [Axis("a", 2), Axis("b", 3)];
        CountTable[] margins = [CountTable.Create([axes[0]], [3, 4])];
        Assert.Throws<ArgumentNullException>("axes", () => MarginProblem.Create(null!, margins));
        Assert.Throws<ArgumentNullException>("margins", () => MarginProblem.Create(axes, null!));
        Assert.Throws<ArgumentOutOfRangeException>("axes", () => MarginProblem.Create([], margins));
        Assert.Throws<ArgumentOutOfRangeException>("margins", () => MarginProblem.Create(axes, []));
        Assert.Throws<ArgumentException>("axes", () => MarginProblem.Create([axes[0], null!], margins));
        Assert.Throws<ArgumentException>("axes", () => MarginProblem.Create([axes[0], Axis("a", 3)], margins));
        Assert.Throws<ArgumentException>("margins", () => MarginProblem.Create(axes, [margins[0], null!]));
        Assert.Throws<ArgumentException>("margins", () => MarginProblem.Create([axes[1]], margins));
        // The same name with other levels, in another order or of another type.
        Assert.Throws<ArgumentException>("margins", () => MarginProblem.Create([Axis("a", 3)], margins));
        Assert.Throws<ArgumentException>("margins", () => MarginProblem.Create([TableAxis.Create<int>("a", [1, 0])], margins));
        Assert.Throws<ArgumentException>("margins", () => MarginProblem.Create([TableAxis.Create<long>("a", [0, 1])], margins));
        Assert.Throws<ArgumentOutOfRangeException>("support", () =>
            MarginProblem.Create(axes, margins, CellMask.Create(new bool[5])));
        Assert.Throws<ArgumentOutOfRangeException>("offset", () =>
            MarginProblem.Create(axes, margins, offset: Offset.Fixed(new double[7])));
        Assert.Throws<ArgumentException>("offset", () =>
            MarginProblem.Create(axes, margins, offset: Offset.Fixed([0, 0, double.NaN, 0, 0, 0])));
    }

    [Fact]
    public void TheCellLimitAppliesBeforeAnyCellIsStored()
    {
        TableAxis[] axes = [Axis("a", 2), Axis("b", 3)];
        CountTable[] margins = [CountTable.Create([axes[0]], [3, 4])];
        Assert.Equal(6, MarginProblem.Create(axes, margins, maxCells: 6).Support.Length);
        Assert.Throws<ArgumentOutOfRangeException>("maxCells", () => MarginProblem.Create(axes, margins, maxCells: 5));
        Assert.Throws<ArgumentOutOfRangeException>("maxCells", () => MarginProblem.Create(axes, margins, maxCells: 0));
        TableAxis[] huge = [axes[0], .. Enumerable.Range(0, 7).Select(i => Axis($"x{i}", 1000))];
        Assert.Throws<OverflowException>(() => MarginProblem.Create(huge, margins, maxCells: int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>("maxCells", () =>
            MarginProblem.Create(huge[..5], margins, maxCells: int.MaxValue));
        // The product is 2,147,483,646. An Int32 can hold it, but the longest array has 2,147,483,591 elements.
        int[] levels = [3, 3, 7, 11, 31, 151, 331];
        TableAxis[] edge = [axes[0], .. levels.Select((count, i) => Axis($"x{i}", count))];
        Assert.Throws<ArgumentOutOfRangeException>("maxCells", () =>
            MarginProblem.Create(edge, margins, maxCells: int.MaxValue));
    }
}
