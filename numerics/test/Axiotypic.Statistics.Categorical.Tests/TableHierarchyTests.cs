// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class TableHierarchyTests
{
    [Fact]
    public void AxisIdentityDoesNotDependOnDelimitersOrAWordSize()
    {
        var axes = Enumerable.Range(0, 65).Select(i => TableAxis.Create<int>($"a{i}", [0])).ToArray();
        axes[1] = TableAxis.Create<int>("a0:a64", [0]);
        var table = CountTable.Create(axes, [1]);
        var terms = GeneratorSet.Maximal(Generator.Of(axes[1]), Generator.Of(axes[64], axes[0]));
        var spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal);
        Assert.Equal(5, spec.Terms.Count);
        Assert.Equal([1], spec.Terms[2].AxisIndices);
        Assert.Equal([0, 64], spec.Terms[4].AxisIndices);
        Assert.Equal([axes[0], axes[64]], spec.Terms[4].Axes);
        Assert.Equal(1, spec.CandidateColumnCount);
    }

    [Fact]
    public void ContainmentNeedsOneSupersetThatIncludesEveryAxis()
    {
        var axes = "abcdef".Select(c => TableAxis.Create<int>(c.ToString(), [0])).ToArray();
        Generator Set(params int[] positions) => Generator.Of(positions.Select(i => axes[i]).ToArray());
        var abc = Set(0, 1, 2);
        var ade = Set(0, 3, 4);
        var bd = Set(1, 3);
        var f = Set(5);
        var model = GeneratorSet.Maximal(bd, Set(0, 4), abc, Set(0, 1), ade, Set(3), f);
        Assert.Equal([abc, ade, bd, f], model.Generators);
    }

    [Theory]
    [InlineData("RSO ROA SOA", 62)]
    [InlineData("RSO ROA", 52)]
    [InlineData("RSO SOA", 52)]
    [InlineData("ROA SOA", 60)]
    [InlineData("RSO OA", 42)]
    [InlineData("ROA SO", 50)]
    [InlineData("SOA RO", 50)]
    [InlineData("RO SO OA", 40)]
    [InlineData("RO SO", 30)]
    [InlineData("RO OA", 38)]
    [InlineData("SO OA", 38)]
    [InlineData("RO", 28)]
    [InlineData("SO", 28)]
    [InlineData("OA", 36)]
    [InlineData("O", 26)]
    public void C15EachModelIncludesTheFullJointConditioningSpace(string additions, int width)
    {
        ArgumentNullException.ThrowIfNull(additions);
        var r = TableAxis.Create<int>("R", [0, 1]);
        var s = TableAxis.Create<int>("S", [0, 1]);
        var o = TableAxis.Create<int>("O", [0, 1, 2]);
        var a = TableAxis.Create<int>("A", [0, 1, 2, 3, 4, 5]);
        var table = CountTable.Create([r, s, o, a], Enumerable.Repeat(1L, 72).ToArray());
        var keys = table.Axes.ToDictionary(axis => axis.Name[0]);
        var generators = additions.Split(' ').Select(word => Generator.Of(word.Select(key => keys[key]).ToArray()));
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(generators.ToArray()), SamplingPlan.FixedBy(r, s, a));
        Assert.Equal(width, spec.CandidateColumnCount);
        Assert.Equal(24, spec.Terms.Where(t => t.IsProtected).Sum(t => t.ColumnCount));
    }

    [Fact]
    public void C09ConditioningCompletesThePairsAndProtectsTheWholeMargin()
    {
        var a = TableAxis.Create<string>("rollover", ["no", "yes"]);
        var b = TableAxis.Create<string>("ejection", ["no", "yes"]);
        var c = TableAxis.Create<string>("severity", ["less severe", "severe"]);
        var table = CountTable.Create([a, b, c], [46, 9, 34, 29, 32, 19, 28, 37]);
        var model = GeneratorSet.Maximal(Generator.Of(c, a), Generator.Of(c, b));
        var spec = LogLinearSpec.Create(table, model, SamplingPlan.FixedBy(b, a));
        Assert.Same(table, spec.Table);
        Assert.Equal([55L, 63L, 51L, 65L], spec.Sample.FixedTotals.ToArray());
        Assert.Equal(7, spec.CandidateColumnCount);
        Assert.Equal(7, spec.Terms.Count);
        Assert.True(spec.Terms[0].IsIntercept);
        int[][] expected = [[], [0], [1], [2], [0, 1], [0, 2], [1, 2]];
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], spec.Terms[i].AxisIndices);
            Assert.Equal(i is 0 or 1 or 2 or 4, spec.Terms[i].IsProtected);
        }

        var supplied = GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(a, c), Generator.Of(b, c));
        var explicitMargin = LogLinearSpec.Create(table, supplied, SamplingPlan.FixedBy(a, b));
        Assert.Equal(4, explicitMargin.Terms.Count(term => term.IsProtected));
        Assert.Equal(7, explicitMargin.CandidateColumnCount);
    }

    [Fact]
    public void SetsIgnoreRepeatedKeysOrderAndLabelsAndKeepOnlyMaximalGenerators()
    {
        var a = TableAxis.Create<int>("z", [1, 2], "same");
        var b = TableAxis.Create<int>("a", [1, 2], "same");
        var renamed = TableAxis.Create<int>("z", [1, 2], "other");
        TableAxis[] axes = [renamed, b, a];
        var pair = Generator.Of(axes);
        axes[0] = b;
        Generator[] requests = [Generator.Of(a), pair, Generator.Of(b, a)];
        var terms = GeneratorSet.Maximal(requests);
        requests[1] = Generator.Of(b);
        Assert.Equal([b, renamed], Assert.Single(terms.Generators).Axes);
        var spec = LogLinearSpec.Create(CountTable.Create([a, b], [1, 0, 3, 1]), terms, SamplingPlan.Poisson);
        Assert.Equal([a, b], spec.Terms[3].Axes);
        Assert.Same(a, spec.Terms[3].Axes[0]);
        Assert.True(Assert.Single(spec.Terms, term => term.IsProtected).IsIntercept);
    }

    [Fact]
    public void C15AsymmetricLevelsIncludeTwentyFourFixedColumns()
    {
        var r = TableAxis.Create<int>("r", [0, 1]);
        var s = TableAxis.Create<int>("s", [0, 1]);
        var o = TableAxis.Create<int>("o", [0, 1, 2]);
        var a = TableAxis.Create<int>("a", [0, 1, 2, 3, 4, 5]);
        var table = CountTable.Create([r, s, o, a], Enumerable.Repeat(1L, 72).ToArray());
        var terms = GeneratorSet.Maximal(Generator.Of(s, o, r), Generator.Of(o, a));
        var spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(a, s, r));
        Assert.Equal(42, spec.CandidateColumnCount);
        Assert.Equal(24, spec.Terms.Where(term => term.IsProtected).Sum(term => term.ColumnCount));
        Assert.Equal(24, spec.Sample.FixedTotals.Length);
        Assert.All(spec.Sample.FixedTotals.ToArray(), n => Assert.Equal(3, n));
        Assert.Equal(2, spec.Terms.Count(term => term.Axes.Count == 3));
    }

    [Fact]
    public void UnknownAxesAndInconsistentKeysCannotDisappearDuringNormalization()
    {
        var a = TableAxis.Create<int>("a", [1, 2]);
        var b = TableAxis.Create<int>("b", [1, 2]);
        var reversed = TableAxis.Create<int>("a", [2, 1]);
        var table = CountTable.Create([a], [1, 2]);
        Assert.Throws<ArgumentOutOfRangeException>(() => Generator.Of());
        Assert.Throws<ArgumentNullException>(() => Generator.Of(a, null!));
        Assert.Throws<ArgumentNullException>(() => GeneratorSet.Maximal(null!));
        Assert.Throws<ArgumentException>(() => Generator.Of(a, reversed));
        Assert.Throws<ArgumentException>(() => GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(reversed)));
        foreach (var invalid in new[] { b, reversed, TableAxis.Create<long>("a", [1, 2]) })
        {
            var terms = GeneratorSet.Maximal(Generator.Of(invalid));
            Assert.Throws<ArgumentException>("terms", () => LogLinearSpec.Create(table, terms, SamplingPlan.Poisson));
        }
    }

    [Fact]
    public void AnOffsetCoversEvenExcludedCellsAndMustBeFinite()
    {
        var a = TableAxis.Create<int>("a", [1, 2]);
        var table = CountTable.Create([a], [5, 0], CellMask.Create([true, false]));
        var terms = GeneratorSet.Maximal();
        var offset = Offset.Fixed([0, Math.Log(2)]);
        var spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal, offset);
        Assert.Same(offset, spec.Offset);
        Assert.True(Assert.Single(spec.Terms).IsIntercept);
        Assert.Throws<ArgumentOutOfRangeException>("offset",
            () => LogLinearSpec.Create(table, terms, SamplingPlan.Poisson, Offset.Fixed([0])));
        Assert.Throws<ArgumentException>("offset",
            () => LogLinearSpec.Create(table, terms, SamplingPlan.Poisson, Offset.Fixed([0, double.NaN])));
    }

    [Fact]
    public void LimitsIncludeTheInterceptAndCountOverlapsOnlyOnce()
    {
        var a = TableAxis.Create<int>("a", [1, 2]);
        var b = TableAxis.Create<int>("b", [1, 2, 3]);
        var table = CountTable.Create([a, b], new long[6]);
        var terms = GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b));
        var spec = LogLinearSpec.Create(table, terms, SamplingPlan.Poisson, maxTerms: 3, maxColumns: 4);
        Assert.Equal(4, spec.CandidateColumnCount);
        Assert.Equal(3, spec.Terms.Count);
        Assert.Throws<ArgumentOutOfRangeException>("maxTerms",
            () => LogLinearSpec.Create(table, terms, SamplingPlan.Poisson, maxTerms: 2));
        Assert.Throws<ArgumentOutOfRangeException>("maxColumns",
            () => LogLinearSpec.Create(table, terms, SamplingPlan.Poisson, maxColumns: 3));
    }
}
