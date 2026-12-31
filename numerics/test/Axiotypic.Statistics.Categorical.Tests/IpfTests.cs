// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class IpfTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void C09ThreePairMarginsAloneGiveEveryFittedCount()
    {
        var (axes, margins) = Injury();
        double[] expected = [44, 11, 36, 27, 34, 17, 26, 39];
        double[] severe = [1.0 / 5, 3.0 / 7, 1.0 / 3, 3.0 / 5];
        // The same totals with the axes of each margin the other way around, and with the margins in another order.
        var turned = margins.Reverse().Select(margin => margin.Reorder(margin.Axes[1], margin.Axes[0])).ToArray();
        foreach (var given in new[] { margins, turned })
        {
            var problem = MarginProblem.Create(axes, given);
            var fit = Regular(Ipf.Fit(problem));
            Assert.Same(problem, fit.Problem);
            Assert.Equal(7, fit.Rank);
            Assert.Equal(1, fit.DegreesOfFreedom);
            AllNear(expected, fit.FittedCounts);
            AllNear(severe, fit.ConditionalProbabilities(axes[2], "severe"));
            var both = fit.ConditionalProbabilities(axes[2]);
            for (var i = 0; i < 8; i++)
                Near(i % 2 == 1 ? severe[i / 2] : 1 - severe[i / 2], both[i]);
        }
    }

    [Fact]
    public void C09TheFirstSweepMatchesTheCalculationByHand()
    {
        // Start at one. Adjust to the totals of rollover and ejection, then of rollover and severity, then of ejection and
        // severity, in exact fractions.
        var (axes, margins) = Injury();
        double[] expected = [995280.0 / 21787, 848540.0 / 72431, 302064.0 / 8707, 327294.0 / 12629, 704106.0 / 21787,
            1179528.0 / 72431, 237770.0 / 8707, 506220.0 / 12629];
        var problem = MarginProblem.Create(axes, margins);
        var slices = Enumerable.Range(0, 3).Select(m => Enumerable.Range(0, 8).Select(i => problem.Locate(m, i)).ToArray());
        var cycle = new MarginCycle(problem, [.. Enumerable.Range(0, 8)], [.. slices]);
        cycle.Sweep(Token);
        cycle.Check(Token);
        AllNear(expected, cycle.Means);

        // A limit of one sweep keeps the errors and gives no counts. The worst total is the one for a rollover without ejection.
        var failure = Failure(Ipf.Fit(problem, new IpfOptions { MaxSweeps = 1 }, Token), MarginFitError.NotConverged);
        var diagnostics = failure.Diagnostics!;
        Assert.Equal(1, diagnostics.Sweeps);
        Near(3783285825.0 / 1578054197, diagnostics.MaximumMarginError);
        Near(3783285825.0 / 1578054197 / 51, diagnostics.MaximumScaledMarginError);
        Assert.Equal(0, diagnostics.WorstMargin);
        Assert.Equal(2, diagnostics.WorstCell);
        Near(848540.0 / 72431, diagnostics.SmallestFittedCount);
        // One constant, three single and three pair terms give 1 + 3 × 2 + 3 × 4 = 19 signed averages of 4 of the 8 cells.
        Near(9.5 * diagnostics.MaximumMarginError, diagnostics.LargestCorrection);
    }

    [Fact]
    public void C10TheDifferenceBetweenTwoDeviancesNeedsOnlyTheMargins()
    {
        var (axes, margins) = Injury();
        var full = Regular(Ipf.Fit(MarginProblem.Create(axes, margins)));
        var reduced = Regular(Ipf.Fit(MarginProblem.Create(axes, margins[..2])));
        Assert.Equal(1, full.Rank - reduced.Rank);
        double ratio = 0, pearson = 0;
        for (var i = 0; i < 8; i++)
        {
            var (large, small) = (full.FittedCounts[i], reduced.FittedCounts[i]);
            ratio += 2 * large * Math.Log(large / small);
            pearson += (large - small) * (large - small) / small;
        }

        Near(15.4662995358, ratio);
        Near(453818.0 / 29925, pearson);
    }

    [Theory]
    [InlineData(1, 11, 39.37595909310634)]
    [InlineData(2, 5, 10.935312790352018)]
    [InlineData(3, 1, 9.034742600436356)]
    public void C11AllMarginsOfOneOrderMatchTheRegularFit(int order, int df, double deviance)
    {
        var table = TableFitReferenceTests.Tension();
        var margins = Enumerable.Range(1, 15).Where(mask => BitOperations.PopCount((uint)mask) == order)
            .Select(mask => table.Axes.Where((_, i) => (mask & (8 >> i)) != 0).ToArray()).ToArray();
        CheckAgainstCells(table, margins, df, deviance);
    }

    [Theory]
    [InlineData("RSO ROA SOA", 10, 130.74791744125434)]
    [InlineData("RSO ROA", 20, 167.92759940601038)]
    [InlineData("RSO SOA", 20, 268.85200394768013)]
    [InlineData("ROA SOA", 12, 139.01012264581934)]
    [InlineData("RSO OA", 30, 306.40584921903525)]
    [InlineData("ROA SO", 22, 176.83310733975593)]
    [InlineData("SOA RO", 22, 273.37361294075912)]
    [InlineData("RO SO OA", 32, 311.92904319533091)]
    [InlineData("RO SO", 42, 397.11007440766845)]
    [InlineData("RO OA", 34, 348.74236248203063)]
    [InlineData("SO OA", 34, 331.12546313227016)]
    [InlineData("RO", 44, 432.05351281711852)]
    [InlineData("SO", 44, 417.98586209538699)]
    [InlineData("OA", 36, 367.60373187783847)]
    [InlineData("O", 46, 452.77266338024312)]
    public void C15TheFifteenModelsMatchTheRegularFitAndSixtyDigitArithmetic(string model, int df, double deviance)
    {
        ArgumentNullException.ThrowIfNull(model);
        var table = Opinion();
        Assert.Equal(2259, table.Total);
        var margins = model.Split(' ').Prepend("RSA")
            .Select(term => table.Axes.Where(axis => term.Contains(axis.Name, StringComparison.Ordinal)).ToArray()).ToArray();
        var fit = CheckAgainstCells(table, margins, df, deviance);
        ResponseFitTests.CheckOpinion(table, model, df, deviance, fit.FittedCounts);
    }

    internal static CountTable Opinion()
    {
        TableAxis[] axes = [Axis("R", 2), Axis("S", 2), Axis("O", 3), Axis("A", 6)];
        return CountTable.Create(axes,
        [
            8, 18, 32, 27, 4, 39, 34, 22, 16, 47, 53, 58, 10, 54, 23, 36, 32, 32, 22, 37, 18, 36, 7, 46,
            44, 40, 57, 37, 58, 25, 18, 25, 13, 33, 40, 31, 21, 48, 7, 5, 15, 52, 5, 23, 41, 20, 17, 50,
            32, 37, 6, 31, 57, 53, 53, 16, 44, 8, 58, 40, 28, 51, 27, 32, 40, 55, 27, 42, 9, 45, 15, 17
        ]);
    }

    [Fact]
    public void C12TablesWithTheSameMarginsHaveOneFitButDifferentDeviances()
    {
        var (axes, margins, expected, completions) = Completions();
        var fit = Regular(Ipf.Fit(MarginProblem.Create(axes, margins)));
        Assert.Equal(14, fit.Rank);
        AllNear(expected, fit.FittedCounts);

        var pairs = margins.Select(margin => margin.Axes.ToArray()).ToArray();
        foreach (var (counts, deviance) in completions)
        {
            var table = CountTable.Create(axes, counts);
            for (var i = 0; i < 3; i++)
                Assert.Equal(margins[i].Counts.ToArray(), table.Margin(pairs[i]));
            CheckAgainstCells(table, pairs, 4, deviance);
        }
    }

    internal static (TableAxis[] Axes, CountTable[] Margins, double[] Expected, (long[] Counts, double Deviance)[] Tables)
        Completions()
    {
        TableAxis[] axes = [Axis("a", 3), Axis("b", 2), Axis("c", 3)];
        TableAxis[][] pairs = [[axes[0], axes[1]], [axes[0], axes[2]], [axes[1], axes[2]]];
        long[] totals = [44, 53, 57, 34, 43, 53];
        CountTable[] margins =
        [
            CountTable.Create(pairs[0], totals),
            CountTable.Create(pairs[1], [33, 30, 34, 25, 30, 36, 39, 32, 25]),
            CountTable.Create(pairs[2], [55, 43, 46, 42, 49, 49])
        ];
        double[] expected =
        [
            17.41303712688475, 12.364920944779854, 14.222041928335396, 15.58696287311525, 17.635079055220146,
            19.777958071664604, 17.515419564798313, 17.848203033591971, 21.636377401609716, 7.4845804352016872,
            12.151796966408029, 14.363622598390284, 20.071543308316937, 12.786876021628175, 10.14158067005489,
            18.928456691683063, 19.213123978371825, 14.858419329945112
        ];
        (long[] Counts, double Deviance)[] completions =
        [
            ([21, 14, 9, 12, 16, 25, 8, 19, 30, 17, 11, 6, 26, 10, 7, 13, 22, 18], 36.553259963068382),
            ([25, 10, 9, 8, 20, 25, 4, 18, 35, 21, 12, 1, 26, 15, 2, 13, 17, 23], 89.457501914107714)
        ];
        return (axes, margins, expected, completions);
    }

    [Fact]
    public void C05AnObservedZeroInsideAPositiveTableIsNoObstacle()
    {
        TableAxis[] axes = [Axis("row", 3), Axis("column", 3)];
        var table = CountTable.Create(axes, [12, 0, 8, 4, 10, 6, 5, 8, 7]);
        var fit = Regular(Ipf.Fit(MarginProblem.Create(axes, [table.Project(axes[0]), table.Project(axes[1])])));
        AllNear([7, 6, 7, 7, 6, 7, 7, 6, 7], fit.FittedCounts);
        // Independence reaches its result in one sweep.
        Assert.Equal(1, fit.Diagnostics.Sweeps);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(5, 0, 0)]
    [InlineData(-2000, 5000, 0)]
    [InlineData(1e6, -3000, 4000)]
    public void AnOffsetInsideTheModelDoesNotChangeTheFit(double shift, double row, double column)
    {
        // Exposures make this additive model depend on more than the totals. Adding an effect that the model has anyway
        // changes only its parameters, even when the exponential of the offset is outside the range of a double.
        TableAxis[] axes = [Axis("a", 2), Axis("b", 3)];
        CountTable[] margins = [CountTable.Create([axes[0]], [49, 51]), CountTable.Create([axes[1]], [25, 21, 54])];
        double[] exposure = [10, 25, 40, 50, 15, 60];
        double[] expected = [6.0185330866868271, 15.234388334487245, 27.747078578825928, 18.981466913313173,
            5.7656116655127548, 26.252921421174072];
        var logs = exposure.Select((e, i) => Math.Log(e) + shift + row * (i / 3) + column * (i % 3)).ToArray();
        var fit = Regular(Ipf.Fit(MarginProblem.Create(axes, margins, offset: Offset.Fixed(logs))));
        Assert.Equal(4, fit.Rank);
        AllNear(expected, fit.FittedCounts);
        // The odds ratios of the counts are those of the exposures.
        var ratio = fit.FittedCounts[0] * fit.FittedCounts[4] / (fit.FittedCounts[1] * fit.FittedCounts[3]);
        Near(10.0 * 15 / (25 * 50), ratio);
    }

    [Fact]
    public void AColumnOffsetCannotEraseAnAssociation()
    {
        // Adding the same amount to the two log means of the last column leaves the odds ratio at 1/4.
        TableAxis[] axes = [Axis("a", 2), Axis("b", 2)];
        CountTable[] margins = [CountTable.Create([axes[0]], [2, 2]), CountTable.Create([axes[1]], [2, 2])];
        var offset = Offset.Fixed([0, 1e20, Math.Log(4), 1e20]);
        var fit = Regular(Ipf.Fit(MarginProblem.Create(axes, margins, offset: offset)));
        AllNear([2.0 / 3, 4.0 / 3, 4.0 / 3, 2.0 / 3], fit.FittedCounts);
    }

    [Fact]
    public void AShiftOnExcludedCellsNeedsNoExtraWorkspace()
    {
        var a = Axis("a", 2);
        var b = Axis("b", 2);
        CountTable[] margins = [CountTable.Create([a], [2, 0]), CountTable.Create([b], [1, 1])];
        var support = CellMask.Create([true, true, false, false]);
        var plain = Regular(Ipf.Fit(MarginProblem.Create([a, b], margins, support)));
        var shifted = MarginProblem.Create([a, b], margins, support, Offset.Fixed([0, 0, 1e36, -1e36]));
        var fit = Regular(Ipf.Fit(shifted, new IpfOptions { MaxWorkspaceBytes = plain.EstimatedWorkspaceBytes }, Token));
        AllNear([1, 1, 0, 0], fit.FittedCounts);
    }

    [Fact]
    public void RemovingTwoLargeOffsetsKeepsTheInteractionInEitherOrder()
    {
        var a = Axis("a", 2);
        var b = Axis("b", 2);
        var c = Axis("c", 2);
        var ab = CountTable.Create([a, b], [2, 2, 2, 2]);
        var ac = CountTable.Create([a, c], [2, 2, 2, 2]);
        var bc = CountTable.Create([b, c], [2, 2, 2, 2]);
        // The shifts depend only on b and c. The product of the four high counts divided by that of
        // the other four is 4, and each high count and low count sum to 2.
        var offset = Offset.Fixed([1e36, 1e18, 0, Math.Log(4), 1e36, 1e18, 0, 0]);
        var low = 2 / (1 + Math.Sqrt(2));
        var high = 2 - low;
        foreach (var margins in new CountTable[][] { [ab, ac, bc], [bc, ac, ab] })
        {
            var fit = Regular(Ipf.Fit(MarginProblem.Create([a, b, c], margins, offset: offset)));
            AllNear([high, low, low, high, low, high, high, low], fit.FittedCounts);
        }
    }

    [Fact]
    public void AColumnShiftCancelsWhenRowsStartAtDifferentColumns()
    {
        TableAxis[] axes = [Axis("a", 2), Axis("b", 3)];
        CountTable[] margins = [CountTable.Create([axes[0]], [4, 2]), CountTable.Create([axes[1]], [2, 2, 2])];
        var support = CellMask.Create([true, true, true, false, true, true]);
        var offset = Offset.Fixed([0, 1e20, 0, 0, 1e20, 0]);
        var fit = Regular(Ipf.Fit(MarginProblem.Create(axes, margins, support, offset)));

        // The first column is fixed. The other two have the same odds and split evenly.
        AllNear([2, 1, 1, 0, 1, 1], fit.FittedCounts);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(33)]
    public void ContiguousRowsMatchTheSameTotalsInAnotherOrder(int width)
    {
        // The 21 rows include a partial batch. Reordering just the first margin forces indexed updates
        // without changing the order of the counts within a total.
        var a = Axis("a", 3);
        var b = Axis("b", 7);
        var c = Axis("c", width);
        var cells = Enumerable.Range(0, 21 * width).ToArray();
        var table = CountTable.Create([a, b, c], [.. cells.Select(i => 1L + i % 11)]);
        var offset = Offset.Fixed([.. cells.Select(i => (i * 13 % 19) / 8.0)]);
        var columns = table.Project(c);
        var rows = table.Project(a, b);
        var indexed = Fit(rows.Reorder(b, a));
        var contiguous = Fit(rows);
        Assert.True(contiguous.FittedCounts.SequenceEqual(indexed.FittedCounts));
        Assert.True(contiguous.Diagnostics.ScaledErrors.SequenceEqual(indexed.Diagnostics.ScaledErrors));
        Assert.Equal(indexed.Diagnostics.LargestCorrection, contiguous.Diagnostics.LargestCorrection);

        MarginFit Fit(CountTable margin) =>
            Regular(Ipf.Fit(MarginProblem.Create([a, b, c], [margin, columns], offset: offset)));
    }

    [Fact]
    public void ALongMarginPreservesAnAlreadySolvedTotal()
    {
        // The largest exposure is ten. Dividing by it leaves a sum of 1 + 100,000 × 0.1.
        TableAxis[] axes = [Axis("a", 1), Axis("b", 100_001)];
        var margin = CountTable.Create([axes[0]], [100_010]);
        var exposures = Enumerable.Repeat(1.0, 100_001).ToArray();
        exposures[0] = 10;
        var problem = MarginProblem.Create(axes, [margin], offset: Offset.LogExposure(exposures));
        var fit = Regular(Ipf.Fit(problem, new IpfOptions { MaxSweeps = 1 }, Token));
        Assert.InRange(Math.Abs(fit.FittedCounts[0] - 10), 0, 1e-12);
        Assert.InRange(Math.Abs(fit.FittedCounts[^1] - 1), 0, 1e-13);
    }

    [Fact]
    public void ImpossibleCellsStayAtZeroAndReduceTheRank()
    {
        TableAxis[] axes = [Axis("from", 4), Axis("to", 4)];
        var table = CountTable.Create(axes, [0, 15, 6, 11, 9, 0, 14, 20, 5, 8, 0, 17, 12, 7, 10, 0],
            CellMask.Create([.. Enumerable.Range(0, 16).Select(i => i % 5 != 0)]));
        double[] expected =
        [
            0, 9.621884709777524, 8.3378476975658293, 14.040267592656647, 10.564076190714928, 0, 12.085280156270904,
            20.350643653014168, 7.064516137092381, 9.3263951085784332, 0, 13.609088754329186, 8.371407672192691,
            11.051720181644043, 9.5768721461632662, 0
        ];
        var margins = axes.Select(axis => table.Project(axis)).ToArray();
        var fit = Regular(Ipf.Fit(MarginProblem.Create(axes, margins, table.Support)));
        Assert.Equal(7, fit.Rank);
        Assert.Equal(5, fit.DegreesOfFreedom);
        AllNear(expected, fit.FittedCounts);
    }

    [Theory]
    [InlineData("AB AC BC", 2, 3, 2, 10)]
    [InlineData("AB C", 3, 2, 2, 7)]
    [InlineData("AB AC BC", 1, 4, 3, 12)]
    [InlineData("A BC", 3, 1, 1, 3)]
    [InlineData("AB AC BC", 1, 1, 1, 1)]
    public void ImpossibleLevelsLeaveASmallerCompleteTable(string model, int first, int second, int third, int rank)
    {
        // The possible cells are every combination of the last levels of each axis. The rank is that of a table without the
        // other levels, by hand.
        var axes = SupportAnalysisTests.Axes(3, 4, 3);
        var empty = CountTable.Create(axes, new long[36]);
        var possible = Enumerable.Range(0, 36).Select(cell => empty.GetCoordinates(cell) is var place
            && place[0] >= 3 - first && place[1] >= 4 - second && place[2] >= 3 - third).ToArray();
        var table = CountTable.Create(axes, [.. possible.Select((isPossible, cell) => isPossible ? 1L + (7 * cell % 11) : 0)],
            CellMask.Create(possible));
        var problem = MarginProblem.Create(axes, SupportAnalysisTests.Margins(table, model), table.Support);
        var fit = Regular(Ipf.Fit(problem, new IpfOptions(), TestContext.Current.CancellationToken));
        var regular = LogLinearTests.Regular(LogLinear.Fit(SupportAnalysisTests.Model(table, model, SamplingPlan.Poisson),
            new LogLinearOptions(), TestContext.Current.CancellationToken));
        Assert.Equal((rank, (first * second * third) - rank), (fit.Rank, fit.DegreesOfFreedom));
        Assert.Equal((regular.Rank, regular.DegreesOfFreedom), (fit.Rank, fit.DegreesOfFreedom));
        AllNear(regular.FittedCounts, fit.FittedCounts);
    }

    [Fact]
    public void OffsetsBelongToCellsOfTheFullTable()
    {
        // The exposures of the possible cells matter, and the values in the impossible cells of the diagonal do not.
        TableAxis[] axes = [Axis("from", 4), Axis("to", 4)];
        CountTable[] margins = [CountTable.Create([axes[0]], [32, 43, 30, 29]), CountTable.Create([axes[1]], [26, 30, 30, 48])];
        double[] exposure = [1e300, 3, 1, 2, 5, 1e-300, 4, 1, 2, 6, 1e200, 3, 1, 2, 7, 1e-200];
        double[] expected =
        [
            0, 10.458991631543402, 2.0482012582383393, 19.492807110218259, 19.346946663055358, 0, 10.802307887349443,
            12.850745449595199, 3.1427951501211436, 11.200757409692315, 0, 15.656447440186542, 3.5102581868234988,
            8.3402509587642837, 17.149490854412217, 0
        ];
        var support = CellMask.Create([.. Enumerable.Range(0, 16).Select(i => i % 5 != 0)]);
        var offset = Offset.Fixed([.. exposure.Select(e => Math.Log(e))]);
        var fit = Regular(Ipf.Fit(MarginProblem.Create(axes, margins, support, offset)));
        Assert.Equal(7, fit.Rank);
        AllNear(expected, fit.FittedCounts);
    }

    [Fact]
    public void C29ADependentColumnDoesNotCountAsAParameter()
    {
        var table = TableBasisTests.StructuralTable().Table;
        var axes = table.Axes.ToArray();
        TableAxis[][] pairs = [[axes[0], axes[1]], [axes[0], axes[2]], [axes[1], axes[2]]];
        CheckAgainstCells(table, pairs, 2, null);
        // Two of these margins exclude the impossible cells, because every cell of the totals is impossible.
        var fit = Regular(Ipf.Fit(MarginProblem.Create(axes, [.. pairs.Select(pair => table.Project(pair))])));
        Assert.Equal(12, fit.Rank);
        for (var cell = 0; cell < 16; cell++)
            Assert.Equal(table.Support[cell], fit.Problem.Support[cell]);
    }

    [Fact]
    public void AFixedTotalOfZeroCanBeExcluded()
    {
        TableAxis[] axes = [Axis("a", 3), Axis("b", 2), Axis("c", 2)];
        var table = CountTable.Create(axes, [9, 4, 3, 8, 0, 0, 7, 5, 6, 6, 2, 10]);
        TableAxis[][] pairs = [[axes[0], axes[1]], [axes[0], axes[2]], [axes[1], axes[2]]];
        var margins = pairs.Select(pair => table.Project(pair)).ToArray();
        var failure = Failure(Ipf.Fit(MarginProblem.Create(axes, margins)), MarginFitError.EmptySlice);
        Assert.Equal(0, failure.Margin);
        Assert.Equal(2, failure.Cell);
        Assert.Null(failure.Diagnostics);

        var support = CellMask.Create([.. Enumerable.Range(0, 12).Select(cell => cell is not (4 or 5))]);
        var fit = Regular(Ipf.Fit(MarginProblem.Create(axes, margins, support)));
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(
            [.. pairs.Select(pair => Generator.Of(pair))]), SamplingPlan.FixedBy(axes[0], axes[1]));
        var regular = LogLinearTests.Regular(LogLinear.Fit(spec));
        Assert.Equal(regular.Rank, fit.Rank);
        Assert.Equal(regular.DegreesOfFreedom, fit.DegreesOfFreedom);
        AllNear(regular.FittedCounts, fit.FittedCounts);
        Assert.True(double.IsNaN(fit.ConditionalProbabilities(axes[2], 1)[2]));
    }

    [Fact]
    public void TotalsCanBeNearTheLargestInt64()
    {
        TableAxis[] axes = [Axis("a", 2), Axis("b", 2)];
        CountTable[] margins =
        [
            CountTable.Create([axes[0]], [3_000_000_000_000_000_000, 1_000_000_000_000_000_000]),
            CountTable.Create([axes[1]], [2_000_000_000_000_000_000, 2_000_000_000_000_000_000])
        ];
        var fit = Regular(Ipf.Fit(MarginProblem.Create(axes, margins)));
        AllNear([1.5e18, 1.5e18, 5e17, 5e17], fit.FittedCounts);
    }

    [Fact]
    public void AnAxisInNoMarginHasNoEffect()
    {
        TableAxis[] axes = [Axis("a", 2), Axis("one", 1), Axis("b", 3)];
        var fit = Regular(Ipf.Fit(MarginProblem.Create(axes, [CountTable.Create([axes[1], axes[0]], [6, 21])])));
        Assert.Equal(2, fit.Rank);
        AllNear([2, 2, 2, 7, 7, 7], fit.FittedCounts);
    }

    private static MarginFit CheckAgainstCells(CountTable table, TableAxis[][] margins, int df, double? deviance)
    {
        var axes = table.Axes.ToArray();
        var problem = MarginProblem.Create(axes, [.. margins.Select(margin => table.Project(margin))], table.Support);
        var fit = Regular(Ipf.Fit(problem, new IpfOptions(), Token));
        Assert.Equal(df, fit.DegreesOfFreedom);
        if (deviance is { } expected)
        {
            var sum = 0.0;
            for (var i = 0; i < table.Counts.Length; i++)
                sum += 2 * table.Counts[i] * Math.Log(table.Counts[i] / fit.FittedCounts[i]);
            Near(expected, sum);
        }

        var generators = GeneratorSet.Maximal([.. margins.Select(margin => Generator.Of(margin))]);
        var regular = LogLinearTests.Regular(LogLinear.Fit(LogLinearSpec.Create(table, generators, SamplingPlan.Poisson)));
        Assert.Equal(regular.Rank, fit.Rank);
        AllNear(regular.FittedCounts, fit.FittedCounts);
        return fit;
    }

    internal static TableAxis Axis(string name, int levels) => TableAxis.Create<int>(name, [.. Enumerable.Range(0, levels)]);

    // The margins of the synthetic injury table, typed in. No test here gives the library its cells.
    internal static (TableAxis[] Axes, CountTable[] Margins) Injury()
    {
        var a = TableAxis.Create<int>("rollover", [0, 1]);
        var b = TableAxis.Create<int>("ejection", [0, 1]);
        var c = TableAxis.Create<string>("severity", ["other", "severe"]);
        return ([a, b, c],
        [
            CountTable.Create([a, b], [55, 63, 51, 65]),
            CountTable.Create([a, c], [80, 38, 60, 56]),
            CountTable.Create([b, c], [78, 28, 62, 66])
        ]);
    }

    internal static MarginFit Regular(MarginFitResult result)
    {
        var fit = Assert.IsType<MarginFitResult.Regular>(result).Fit;
        var diagnostics = fit.Diagnostics;
        Assert.InRange(diagnostics.MaximumScaledMarginError, 0, 1e-9);
        Assert.Equal(diagnostics.MaximumScaledMarginError, diagnostics.ScaledErrors[^1]);
        Assert.True(diagnostics.SmallestFittedCount > diagnostics.LargestCorrection);
        return fit;
    }

    internal static MarginFitResult.Failure Failure(MarginFitResult result, MarginFitError error)
    {
        var failure = Assert.IsType<MarginFitResult.Failure>(result);
        Assert.Equal(error, failure.Error);
        return failure;
    }

    private static void AllNear(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
            LogLinearTests.Near(expected[i], actual[i]);
    }
}
