// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class TableReductionTests
{
    [Fact]
    public void SymbolicCompilationStaysInModelingWithoutAFitterDependency()
    {
        var assembly = typeof(LogLinearSpec).Assembly;
        Assert.Same(typeof(DesignMatrixBuilder).Assembly, assembly);
        Assert.Same(assembly, typeof(TableDesign).Assembly);
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(),
            reference => reference.Name is "Axiotypic.Statistics.Regression" or "Axiotypic.Statistics.Categorical");
    }

    [Fact]
    public void AReductionKeepsTheExperimentAndAllProperSubsets()
    {
        var a = TableAxis.Create<int>("a", [1, 2]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var c = TableAxis.Create<string>("c", ["yes", "no"]);
        var table = CountTable.Create([a, b, c], [46, 9, 34, 29, 32, 19, 28, 37]);
        var terms = GeneratorSet.Maximal(Generator.Of(c, a, b));
        var offset = Offset.Fixed([0, 1, 2, 3, 4, 5, 6, 7]);
        var saturated = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(b, a), offset, 9, 10);
        var pairs = saturated.Reduce(Generator.Of(a, c, b));
        var reduced = pairs.Reduce(Generator.Of(c, b));
        Assert.Equal(8, saturated.CandidateColumnCount);
        Assert.Equal(7, pairs.CandidateColumnCount);
        Assert.Equal(6, reduced.CandidateColumnCount);
        Assert.Equal(3, reduced.Terms.Count(t => t.AxisIndices.Count == 1));
        Assert.Equal(4, reduced.Terms.Count(t => t.IsProtected));
        Assert.Same(saturated.Sample, reduced.Sample);
        Assert.Same(offset, reduced.Offset);
        Assert.Equal(9, reduced.MaxTerms);
        Assert.Equal(10, reduced.MaxColumns);
        var remaining = reduced.Reduce(Generator.Of(a, c)).Reduce(Generator.Of(c));
        Assert.Equal(4, remaining.Terms.Count);
        Assert.All(remaining.Terms, t => Assert.True(t.IsProtected));
        Assert.Equal(offset.Values.ToArray(), remaining.Compile().Offsets.ToArray());
        Assert.Equal(8, saturated.Compile().Columns.Count);
    }

    [Fact]
    public void CannotDropProtectedAbsentOrImpliedTerms()
    {
        var a = TableAxis.Create<int>("a", [1, 2]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var c = TableAxis.Create<string>("c", ["yes", "no"]);
        var table = CountTable.Create([a, b, c], new long[8]);
        var terms = GeneratorSet.Maximal(Generator.Of(a, c));
        var model = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(a, b));
        var unknown = TableAxis.Create<int>("x", [1, 2]);
        var wrongOrder = TableAxis.Create<int>("a", [2, 1]);
        var invalid = new[]
        {
            Generator.Of(b, a), Generator.Of(b), Generator.Of(c), Generator.Of(b, c),
            Generator.Of(unknown), Generator.Of(wrongOrder, c),
        };
        foreach (var term in invalid)
            Assert.Throws<ArgumentException>("term", () => model.Reduce(term));
        Assert.Throws<ArgumentNullException>("term", () => model.Reduce(null!));

        var simple = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a)), SamplingPlan.Poisson);
        var intercept = simple.Reduce(Generator.Of(a));
        Assert.True(Assert.Single(intercept.Terms).IsIntercept);
        Assert.Throws<ArgumentException>("term", () => intercept.Reduce(Generator.Of(a)));
    }

    [Fact]
    public void SingletonAxesCanExhaustTheTermBudgetBeforeTheColumnBudget()
    {
        var axes = Axes(64, [1]);
        var table = CountTable.Create(axes, [1]);
        var twelve = GeneratorSet.Maximal(Generator.Of(axes[..12]));
        var exact = LogLinearSpec.Create(table, twelve, SamplingPlan.Poisson);
        Assert.Equal(4096, exact.MaxTerms);
        Assert.Equal(4096, exact.Terms.Count);
        Assert.Single(exact.Compile().Columns);
        Assert.Throws<ArgumentOutOfRangeException>("maxTerms",
            () => LogLinearSpec.Create(table, twelve, SamplingPlan.Poisson, maxTerms: 4095));
        Assert.Throws<ArgumentOutOfRangeException>("maxTerms",
            () => LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.FixedBy(axes[..13])));
        Assert.Throws<ArgumentOutOfRangeException>("maxTerms",
            () => LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(axes)), SamplingPlan.Poisson));
        var wide = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(axes[0], axes[63])), SamplingPlan.Poisson);
        Assert.Equal([0, 63], wide.Terms[^1].AxisIndices);
    }

    [Fact]
    public void CandidateColumnsAreChargedBeforeMasksOrAliasingCanRemoveThem()
    {
        var axes = Axes(11, [0, 1]);
        var allowed = new bool[2048];
        allowed[0] = true;
        var table = CountTable.Create(axes, new long[2048], CellMask.Create(allowed));
        var ten = GeneratorSet.Maximal(Generator.Of(axes[..10]));
        var exact = LogLinearSpec.Create(table, ten, SamplingPlan.Poisson);
        Assert.Equal(1024, exact.MaxColumns);
        Assert.Equal(1024, exact.Compile().Columns.Count);
        Assert.Throws<ArgumentOutOfRangeException>("maxColumns",
            () => LogLinearSpec.Create(table, ten, SamplingPlan.Poisson, maxColumns: 1023));

        var all = GeneratorSet.Maximal(Generator.Of(axes));
        var error = Assert.Throws<ArgumentOutOfRangeException>("maxColumns",
            () => LogLinearSpec.Create(table, all, SamplingPlan.Poisson));
        Assert.Contains("2048", error.Message, StringComparison.Ordinal);
        Assert.Contains("1024", error.Message, StringComparison.Ordinal);
        var raised = LogLinearSpec.Create(table, all, SamplingPlan.Poisson, maxColumns: 2048).Compile();
        Assert.Equal(2048, raised.Columns.Count);
        Assert.Equal(1, raised.RowToCell.Length);
        Assert.Equal(1, raised.EvaluateCell(2047, 2047));
        Assert.Equal(0, raised.GetColumn(2047)[0]);
    }

    [Fact]
    public void JointLimitsCountTheProtectedTermsAndSharedSubsetsExactlyOnce()
    {
        var axes = Axes(3, [0, 1]);
        var table = CountTable.Create(axes, new long[8]);
        var requested = GeneratorSet.Maximal(Generator.Of(axes[1], axes[2]));
        var fixedBy = SamplingPlan.FixedBy(axes[0], axes[1]);
        var spec = LogLinearSpec.Create(table, requested, fixedBy, maxTerms: 6, maxColumns: 6);
        Assert.Equal(6, spec.Terms.Count);
        Assert.Equal(6, spec.CandidateColumnCount);
        Assert.Throws<ArgumentOutOfRangeException>("maxTerms",
            () => LogLinearSpec.Create(table, requested, fixedBy, maxTerms: 5));
        Assert.Throws<ArgumentOutOfRangeException>("maxColumns",
            () => LogLinearSpec.Create(table, requested, fixedBy, maxColumns: 5));
        Assert.Throws<ArgumentOutOfRangeException>("maxTerms",
            () => LogLinearSpec.Create(table, requested, fixedBy, maxTerms: 0));
        Assert.Throws<ArgumentOutOfRangeException>("maxColumns",
            () => LogLinearSpec.Create(table, requested, fixedBy, maxColumns: -1));
    }

    [Fact]
    public void C15RemovingResponseInteractionsPreservesAllFixedProfiles()
    {
        var r = TableAxis.Create<int>("R", [0, 1]);
        var s = TableAxis.Create<int>("S", [0, 1]);
        var o = TableAxis.Create<int>("O", [0, 1, 2]);
        var a = TableAxis.Create<int>("A", [0, 1, 2, 3, 4, 5]);
        var table = CountTable.Create([r, s, o, a], Enumerable.Repeat(1L, 72).ToArray());
        var terms = GeneratorSet.Maximal(Generator.Of(r, s, o), Generator.Of(o, a));
        var full = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(a, s, r));
        var pairs = full.Reduce(Generator.Of(o, s, r));
        var reduced = pairs.Reduce(Generator.Of(o, s)).Reduce(Generator.Of(o, r));

        // The 24 fixed profiles remain. Each removed interaction costs two outcome contrasts.
        Assert.Equal(42, full.Compile().Columns.Count);
        Assert.Equal(40, pairs.Compile().Columns.Count);
        Assert.Equal(36, reduced.Compile(CodingOptions.Sum).Columns.Count);
        Assert.Same(full.Sample, reduced.Sample);
        Assert.Equal(24, reduced.Terms.Where(t => t.IsProtected).Sum(t => t.ColumnCount));
        Assert.Throws<ArgumentException>("term", () => reduced.Reduce(Generator.Of(r, s, a)));
    }

    [Fact]
    public void OverlappingGeneratorsCanReachEitherSideOfTheDefaultTermLimit()
    {
        var axes = Axes(13, [1]);
        var table = CountTable.Create(axes, [1]);
        var all = axes[..12];
        var faces = all.Select(a => Generator.Of(all.Where(b => a != b).ToArray())).ToArray();
        var below = LogLinearSpec.Create(table, GeneratorSet.Maximal(faces), SamplingPlan.Poisson);
        Assert.Equal(4095, below.Terms.Count);
        var full = GeneratorSet.Maximal(Generator.Of(all));
        var exact = LogLinearSpec.Create(table, full, SamplingPlan.FixedBy(all[..11]));
        Assert.Equal(4096, exact.Terms.Count);
        Assert.Equal(2048, exact.Terms.Count(t => t.IsProtected));

        // The additional conditioning axis contributes only its main effect.
        var error = Assert.Throws<ArgumentOutOfRangeException>("maxTerms", () =>
            LogLinearSpec.Create(table, full, SamplingPlan.FixedBy(axes[12])));
        Assert.Contains("4097", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLastMainEffectCanExceedTheDefaultColumnLimitByOne()
    {
        var a = TableAxis.Create("a", Enumerable.Range(0, 1023).ToArray());
        var b = TableAxis.Create<int>("b", [0, 1]);
        var c = TableAxis.Create<int>("c", [0, 1]);
        var table = CountTable.Create([a, b, c], new long[4092]);
        var main = Generator.Of(a);
        var two = GeneratorSet.Maximal(main, Generator.Of(b));
        var three = GeneratorSet.Maximal(main, Generator.Of(b), Generator.Of(c));
        var one = GeneratorSet.Maximal(main);
        Assert.Equal(1023, LogLinearSpec.Create(table, one, SamplingPlan.Poisson).CandidateColumnCount);
        Assert.Equal(1024, LogLinearSpec.Create(table, two, SamplingPlan.Poisson).CandidateColumnCount);
        var error = Assert.Throws<ArgumentOutOfRangeException>("maxColumns", () =>
            LogLinearSpec.Create(table, three, SamplingPlan.Poisson));
        Assert.Contains("1025", error.Message, StringComparison.Ordinal);
    }

    private static TableAxis[] Axes(int count, int[] levels) =>
        Enumerable.Range(0, count).Select(i => TableAxis.Create($"x{i}", levels)).ToArray();
}
