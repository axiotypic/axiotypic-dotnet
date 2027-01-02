// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;
using static Axiotypic.Statistics.Categorical.Tests.BoundaryFitTests;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;
using static Axiotypic.Statistics.Categorical.Tests.SupportAnalysisTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class SplitCategoriesTests
{
    private static readonly TableAxis Injury = TableAxis.Create("injury", ["none", "minor", "moderate", "severe"]);
    private static readonly TableAxis Injured = TableAxis.Create("injured", ["no", "yes"]);
    private static readonly TableAxis Severity = TableAxis.Create("severity", ["minor", "moderate", "severe"]);

    // Nobody is injured in the first pair, so its level of severity has no meaning.
    private static readonly (int Parent, int Child)[] Levels = [(0, 1), (1, 0), (1, 1), (1, 2)];

    private static readonly long[] Counts = [20, 15, 30, 10, 25, 12, 28, 15, 18, 20, 22, 5, 30, 9, 35, 16];

    private static readonly LogLinearOptions Extend = new() { BoundaryHandling = BoundaryHandling.Extend };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void C30SplittingCategoriesChangesNoFit()
    {
        var road = Axes(4)[0];
        var plain = CountTable.Create([road, Injury], Counts);
        var split = SplitCategories.Recode(plain, Injury, Injured, Severity, Levels);
        Assert.Equal([road, Injured, Severity], split.Axes);
        Assert.Equal(Counts, Merge(split.Counts));
        Assert.Equal(16, Enumerable.Range(0, 24).Count(cell => split.Support[cell]));
        // The design fixes the total of each road. The recoded table has the same totals for the same axis.
        var plan = SamplingPlan.FixedBy(road);
        Assert.Equal(plan.Apply(plain).FixedTotals, plan.Apply(split).FixedTotals);

        // With independence of the road and the injury, both tables have the same nine degrees of freedom.
        var total = Regular(LogLinear.Fit(Spec(plain, plan, [Injury]), new LogLinearOptions(), Token));
        var whole = Regular(LogLinear.Fit(Spec(split, plan, [Injured, Severity]), new LogLinearOptions(), Token));
        AllNear(total.FittedCounts, Merge(whole.FittedCounts));
        Assert.Equal((9, 9), (total.DegreesOfFreedom, whole.DegreesOfFreedom));
        Near(14.641828205841906, total.Deviance);
        Near(14.641828205841906, whole.Deviance);
        Near(14.616314301640389, whole.Pearson);
        Near(total.LogLikelihood, whole.LogLikelihood);

        // The nine split into three, for any injury, and six, for its severity.
        var pooled = Regular(LogLinear.Fit(Spec(split.Project(road, Injured), plan, [Injured]), new LogLinearOptions(), Token));
        var within = Regular(LogLinear.Fit(Spec(split, plan, [road, Injured], [Injured, Severity]), new LogLinearOptions(), Token));
        Assert.Equal((3, 6), (pooled.DegreesOfFreedom, within.DegreesOfFreedom));
        Near(1.0991340979879067, pooled.Deviance);
        Near(13.542694107853999, within.Deviance);
        CheckPartition(SplitCategories.Partition(whole, Severity), 1.0991340979879067, 13.542694107853999);
        // This model has the observed number of injuries on each road, so only the severity adds to its deviance.
        CheckPartition(SplitCategories.Partition(within, Severity), 0, 13.542694107853999);
        // The same split tests three of the nine as the difference between two models of the whole table.
        var comparison = TableComparison.Nested(whole, within, NestedStatistic.LikelihoodRatio);
        Assert.Equal(3, comparison.DegreesOfFreedom);
        Near(1.0991340979879067, comparison.Statistic);
    }

    [Fact]
    public void AForcedZeroAddsNothingToEitherPart()
    {
        // No road has a severe injury. Independence then forces all four of those cells to zero.
        var road = Axes(4)[0];
        var counts = Counts.ToArray();
        for (var cell = 3; cell < 16; cell += 4)
            counts[cell] = 0;
        var split = SplitCategories.Recode(CountTable.Create([road, Injury], counts), Injury, Injured, Severity, Levels);
        var fit = Extended(LogLinear.Fit(Spec(split, SamplingPlan.FixedBy(road), [Injured, Severity]), Extend, Token));
        Assert.Equal([5, 11, 17, 23], fit.Support.ForcedZeros.ToArray());
        Assert.Equal((9, 6), (fit.NominalDegreesOfFreedom, fit.FaceDegreesOfFreedom));

        // The other three categories have an ordinary fit of their own, and so have the injured alone.
        var rest = CountTable.Create([road, Axes(1, 3)[1]], [.. counts.Where((_, cell) => cell % 4 != 3)]);
        var known = Regular(LogLinear.Fit(Spec(rest, SamplingPlan.FixedBy(road), [rest.Axes[1]]), new LogLinearOptions(), Token));
        var hurt = CountTable.Create([road, Axes(1, 2)[1]], [.. counts.Where((_, cell) => cell % 4 is 1 or 2)]);
        var some = Regular(LogLinear.Fit(Spec(hurt, SamplingPlan.FixedBy(road), [hurt.Axes[1]]), new LogLinearOptions(), Token));
        Assert.Equal((6, 3), (known.DegreesOfFreedom, some.DegreesOfFreedom));
        Near(known.Deviance, fit.Deviance);
        CheckPartition(SplitCategories.Partition(fit, Severity), known.Deviance - some.Deviance, some.Deviance);

        // With nobody uninjured, a whole group has a fitted count of zero. All of the deviance is then within the other.
        for (var cell = 0; cell < 16; cell += 4)
            counts[cell] = 0;
        split = SplitCategories.Recode(CountTable.Create([road, Injury], counts), Injury, Injured, Severity, Levels);
        fit = Extended(LogLinear.Fit(Spec(split, SamplingPlan.FixedBy(road), [Injured, Severity]), Extend, Token));
        Assert.Equal(8, fit.Support.ForcedZeros.Length);
        CheckPartition(SplitCategories.Partition(fit, Severity), 0, some.Deviance);
        Near(some.Deviance, fit.Deviance);
    }

    [Fact]
    public void ThePartsAddUpForAnyFit()
    {
        // Observed zeros, an impossible cell and means far from the counts. No model has these pooled means.
        var axes = Axes(2, 3, 4);
        var support = CellMask.Create([.. Enumerable.Range(0, 24).Select(cell => cell != 5)]);
        long[] counts = [0, 1, 900, 0, 3, 0, 0, 7, 2, 40, 1, 0, 5, 0, 0, 0, 0, 0, 0, 0, 60, 1, 1, 3];
        var table = CountTable.Create(axes, counts, support);
        var fit = Regular(LogLinear.Fit(LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(axes[0]), Generator.Of(axes[2])),
            SamplingPlan.Poisson), new LogLinearOptions(), Token));
        foreach (var axis in axes)
        {
            var (pooled, within) = SplitCategories.Partition(fit, axis);
            Assert.True(pooled > 0);
            Assert.True(within > 0);
            Near(fit.Deviance, pooled + within);
        }

        // Adding over the only axis leaves the grand total, which the fit matches.
        var single = CountTable.Create([axes[2]], [4, 0, 9, 3]);
        fit = Regular(LogLinear.Fit(LogLinearSpec.Create(single, GeneratorSet.Maximal(), SamplingPlan.Poisson), new LogLinearOptions(), Token));
        CheckPartition(SplitCategories.Partition(fit, axes[2]), 0, fit.Deviance);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4999)]
    [InlineData(5000)]
    [InlineData(5001)]
    [InlineData(500_000)]
    [InlineData(49_999_999)]
    [InlineData(50_000_001)]
    [InlineData(200_000_000)]
    public void LargeCountsNearTheirMeansKeepTheirDeviance(int difference)
    {
        // Every mean is n = 500,000,000 and every count is n(1 + c) or n(1 - c). The rows add up to 2n, so the deviance is all
        // within them. It is 4n((1 + c) log(1 + c) + (1 - c) log(1 - c)), or 4n times the sum of c^2j / (j(2j - 1)).
        const int Mean = 500_000_000;
        var (more, less) = (Mean + difference, Mean - difference);
        var axes = Axes(2, 2);
        var table = CountTable.Create(axes, [more, less, less, more]);
        var fit = Regular(LogLinear.Fit(Model(table, "A B", SamplingPlan.Poisson), new LogLinearOptions(), Token));
        var square = Math.Pow((double)difference / Mean, 2);
        var expected = 4.0 * Mean * Enumerable.Range(1, 40).Sum(j => Math.Pow(square, j) / (j * ((2 * j) - 1)));
        CheckPartition(SplitCategories.Partition(fit, axes[1]), 0, expected);
        Near(expected, fit.Deviance);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void TheNewAxesTakeThePlaceOfTheOldOne(int position)
    {
        // Cell 7 is impossible in the original. Each count is the position of its cell, so none can move unseen.
        TableAxis[] others = [TableAxis.Create("first", ["a", "b"]), TableAxis.Create("last", ["x", "y", "z"])];
        List<TableAxis> axes = [.. others];
        axes.Insert(position, Injury);
        var table = CountTable.Create([.. axes], [.. Enumerable.Range(0, 24).Select(cell => cell == 7 ? 0L : cell)],
            CellMask.Create([.. Enumerable.Range(0, 24).Select(cell => cell != 7)]));
        (int Parent, int Child)[] levels = [(1, 2), (0, 0), (1, 0), (0, 1)];
        var split = SplitCategories.Recode(table, Injury, Injured, Severity, levels);
        axes.RemoveAt(position);
        axes.InsertRange(position, [Injured, Severity]);
        Assert.Equal(axes, split.Axes);
        Assert.Equal(36, split.Counts.Length);
        Assert.Equal(table.Total, split.Total);
        for (var cell = 0; cell < 36; cell++)
        {
            var place = split.GetCoordinates(cell).ToList();
            var level = Array.IndexOf(levels, (place[position], place[position + 1]));
            place.RemoveAt(position + 1);
            place[position] = level;
            var original = level < 0 ? -1 : table.GetIndex([.. place]);
            Assert.Equal(level >= 0 && original != 7, split.Support[cell]);
            Assert.Equal(level < 0 ? 0 : table.Counts[original], split.Counts[cell]);
        }
    }

    [Fact]
    public void ArgumentErrorsNameWhatIsWrong()
    {
        var road = Axes(4)[0];
        var table = CountTable.Create([road, Injury], Counts);
        CountTable Recode(TableAxis? category = null, TableAxis? parent = null, TableAxis? child = null,
            (int, int)[]? levels = null, int maxCells = 24) => SplitCategories.Recode(table, category ?? Injury, parent ?? Injured,
            child ?? Severity, levels ?? Levels, maxCells);

        Assert.Equal(24, Recode().Counts.Length);
        Assert.Throws<ArgumentException>("category", () => Recode(category: Injured));
        Assert.Throws<ArgumentException>("parent", () => Recode(parent: TableAxis.Create(road.Name, [1, 2])));
        Assert.Throws<ArgumentException>("child", () => Recode(child: TableAxis.Create(road.Name, [1, 2, 3])));
        Assert.Throws<ArgumentException>("child", () => Recode(child: TableAxis.Create(Injured.Name, [1, 2, 3])));
        // The old name is free again.
        Assert.Equal("injury", Recode(parent: TableAxis.Create("injury", ["no", "yes"])).Axes[1].Name);
        Assert.Throws<ArgumentException>("levels", () => Recode(levels: [(0, 0), (1, 0), (1, 1)]));
        Assert.Throws<ArgumentException>("levels", () => Recode(levels: [(0, 0), (1, 0), (1, 1), (1, 0)]));
        Assert.Throws<ArgumentException>("levels", () => Recode(levels: [(0, 0), (1, 0), (1, 1), (1, 3)]));
        Assert.Throws<ArgumentException>("levels", () => Recode(levels: [(0, 0), (1, 0), (1, 1), (-1, 2)]));
        Assert.Throws<ArgumentException>("levels", () => Recode(levels: [(0, 0), (1, 0), (1, 1), (2, 0)]));
        Assert.Throws<ArgumentOutOfRangeException>("maxCells", () => Recode(maxCells: 23));
        Assert.Throws<ArgumentOutOfRangeException>("maxCells", () => Recode(maxCells: 0));
        Assert.Throws<ArgumentNullException>("table", () => SplitCategories.Recode(null!, Injury, Injured, Severity, Levels));
        Assert.Throws<ArgumentNullException>("category", () => SplitCategories.Recode(table, null!, Injured, Severity, Levels));
        Assert.Throws<ArgumentNullException>("parent", () => SplitCategories.Recode(table, Injury, null!, Severity, Levels));
        Assert.Throws<ArgumentNullException>("child", () => SplitCategories.Recode(table, Injury, Injured, null!, Levels));

        var fit = Regular(LogLinear.Fit(Spec(table, SamplingPlan.Poisson, [Injury]), new LogLinearOptions(), Token));
        Assert.Throws<ArgumentException>("child", () => SplitCategories.Partition(fit, Severity));
        Assert.Throws<ArgumentNullException>("child", () => SplitCategories.Partition(fit, null!));
        Assert.Throws<ArgumentNullException>("fit", () => SplitCategories.Partition((TableFit)null!, Severity));
        Assert.Throws<ArgumentNullException>("fit", () => SplitCategories.Partition((ExtendedTableFit)null!, Severity));
    }

    private static LogLinearSpec Spec(CountTable table, SamplingPlan plan, params TableAxis[][] generators) =>
        LogLinearSpec.Create(table, GeneratorSet.Maximal([Generator.Of(table.Axes[0]), .. generators.Select(axes => Generator.Of(axes))]), plan);

    // Takes the possible cells of a table for a road and the two new axes, in the order of the original categories.
    private static T[] Merge<T>(ReadOnlySpan<T> values)
    {
        var merged = new List<T>();
        for (var row = 0; row < 4; row++)
        {
            foreach (var (first, second) in Levels)
                merged.Add(values[(((row * 2) + first) * 3) + second]);
        }

        return [.. merged];
    }

    private static void CheckPartition((double Pooled, double Within) actual, double pooled, double within)
    {
        Near(pooled, actual.Pooled);
        Near(within, actual.Within);
    }
}
