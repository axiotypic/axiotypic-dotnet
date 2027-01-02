// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;
using static Axiotypic.Statistics.Categorical.Tests.SupportAnalysisTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class BoundaryFitTests
{
    private const string Pairs = "AB AC BC";

    private static readonly LogLinearOptions Extend = new() { Boundary = BoundaryPolicy.Extend };
    private static readonly IpfOptions ExtendMargins = new() { Boundary = BoundaryPolicy.Extend };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void C32OppositeCornersLeaveNoDegreesOfFreedom()
    {
        long[] counts = [0, 9, 14, 6, 11, 8, 5, 0];
        var table = CountTable.Create(Axes(2, 2, 2), counts);
        foreach (var plan in new[] { SamplingPlan.Poisson, SamplingPlan.FixedTotal })
        {
            foreach (var coding in new[] { CodingOptions.Treatment, CodingOptions.Sum })
            {
                var result = LogLinear.Fit(Model(table, Pairs, plan), Extend with { Coding = coding }, Token);
                Assert.Contains("boundary", Assert.Throws<InvalidOperationException>(result.GetRegularFitOrThrow).Message,
                    StringComparison.OrdinalIgnoreCase);
                var fit = Extended(result);
                Assert.Equal([0, 7], fit.Support.ForcedZeros.ToArray());
                Assert.Equal((7, 6), (fit.NominalBasis.ColumnRank.Rank, fit.FaceBasis.ColumnRank.Rank));
                Assert.Equal((1, 0), (fit.NominalDegreesOfFreedom, fit.FaceDegreesOfFreedom));

                // Six parameters for six cells give each cell its own count.
                AllNear([.. counts.Select(count => (double)count)], fit.FittedCounts);
                Near(0, fit.Deviance);
                Near(0, fit.Pearson);
                var likelihood = counts.Where(count => count > 0).Sum(count => count * Math.Log(count) - count - LogFactorial(count));
                if (plan.Kind == SamplingKind.Multinomial)
                    likelihood -= 53 * Math.Log(53) - 53 - LogFactorial(53);
                Near(likelihood, fit.LogLikelihood);
            }
        }

        // One count in a corner makes the other corner an ordinary zero, and the fit regular.
        counts[7] = 1;
        var regular = Regular(LogLinear.Fit(Model(CountTable.Create(Axes(2, 2, 2), counts), Pairs, SamplingPlan.Poisson), Extend, Token));
        Assert.Equal(1, regular.DegreesOfFreedom);
        Assert.InRange(regular.FittedCounts[0], 0.01, 1);
    }

    [Fact]
    public void C31TheFaceHasItsOwnRankAndDegreesOfFreedom()
    {
        var table = Melanoma();
        // Without a closed form, the values come from 50-digit decimals. See the README.
        var fit = Check(table, "ABC AD CD", null, cells: 63, nominalRank: 36, rank: 33);
        Assert.Equal((36, 30), (fit.NominalDegreesOfFreedom, fit.FaceDegreesOfFreedom));
        Near(97.441371113589613, fit.Deviance);
        Near(88.077743911919126, fit.Pearson);
        AllNear([3.53369204293348922, 2.58436002460753463, 4.07447957963904230, 6.61758977903903050],
            [fit.FittedCounts[0], fit.FittedCounts[2], fit.FittedCounts[57], fit.FittedCounts[71]]);

        var offset = Offset.LogExposure([.. Enumerable.Range(0, 72).Select(cell => 1.0 + (cell % 5))]);
        fit = Check(table, "ABC AD CD", offset, cells: 63, nominalRank: 36, rank: 33);
        Near(140.60058530833396, fit.Deviance);
        AllNear([3.51271436915010914, 3.39084700797586666, 1.31511866469395150, 6.31707427831455882],
            [fit.FittedCounts[0], fit.FittedCounts[2], fit.FittedCounts[57], fit.FittedCounts[71]]);

        // B and D are independent given A and C, so each mean is a product of two totals over a third.
        fit = Check(table, "ABC ACD", null, cells: 61, nominalRank: 48, rank: 43);
        Assert.Equal((24, 18), (fit.NominalDegreesOfFreedom, fit.FaceDegreesOfFreedom));
        AllNear(ConditionalIndependence(table), fit.FittedCounts);
        Near(59.729700079352361, fit.Deviance);
        Near(55.376029216089623, fit.Pearson);
    }

    [Fact]
    public void C31AllTriplesLeaveAsManyParametersAsCells()
    {
        int[] zeros = [2, 7, 9, 10, 12, 15, 18, 22, 29, 30, 31, 32];
        var counts = Enumerable.Range(0, 36).Select(cell => zeros.Contains(cell) ? 0 : 1L + (5 * cell % 7)).ToArray();
        var table = CountTable.Create(Axes(3, 2, 3, 2), counts);
        var fit = Check(table, "ABC ABD ACD BCD", null, cells: 24, nominalRank: 32, rank: 24);
        Assert.Equal((4, 0), (fit.NominalDegreesOfFreedom, fit.FaceDegreesOfFreedom));
        AllNear([.. counts.Select(count => (double)count)], fit.FittedCounts);
        Near(0, fit.Deviance);
    }

    [Fact]
    public void C31TheFaceOfASparseBinaryTableIsALogisticRegression()
    {
        // The 53 separated cases of SupportAnalysisTests. An outcome of one never occurs if A + B < C + D, and an outcome of
        // zero never occurs if A + B > C + D. Only the profiles with A + B = C + D leave a choice.
        long[] low = [3, 0, 0, 0, 3, 0, 1, 1, 0, 0, 0, 0, 2, 1, 1, 2, 0, 0, 1, 0, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 2, 4];
        long[] high = [0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 1, 0, 2, 1, 0, 0, 3, 1, 1, 0, 3, 1, 0, 0, 1, 0, 0, 2, 2, 3, 4, 1];
        var axes = Axes(2, 2, 2, 2, 2, 2);
        var table = CountTable.Create(axes, [.. low.Zip(high, (zero, one) => new[] { zero, one }).SelectMany(pair => pair)]);
        var spec = Model(table, "ABCDE AF BF CF DF EF", SamplingPlan.FixedBy([.. axes.Take(5)]));
        var fit = Extended(LogLinear.Fit(spec, Extend, Token));

        int[] open = [.. Enumerable.Range(0, 32).Where(profile => low[profile] + high[profile] > 0 && Score(profile) == 0)];
        // The fourth predictor is A + B - C on these profiles, so the regression leaves it out.
        var builder = new DesignMatrixBuilder().Intercept();
        foreach (var axis in new[] { 0, 1, 2, 4 })
            builder.Continuous<int>(axes[axis].Name, [.. open.Select(profile => profile >> (4 - axis) & 1)]);
        var response = Response.Binomial([.. open.Select(profile => (int)high[profile])],
            [.. open.Select(profile => (int)(low[profile] + high[profile]))]);
        var logistic = Assert.IsType<BinomialFit>(GeneralizedLinearModel.FitBinomial(
            new RegressionSpec(builder.Build(), response, Link.Logit), Token).Value);

        Near(logistic.Deviance, fit.Deviance);
        Near(logistic.LogLikelihood, fit.LogLikelihood);
        Assert.Equal(logistic.DegreesOfFreedom, fit.FaceDegreesOfFreedom);
        var probability = fit.ConditionalProbabilities(axes[5], 1);
        for (var profile = 0; profile < 32; profile++)
        {
            var position = Array.IndexOf(open, profile);
            if (position >= 0)
                Near(logistic.FittedValues[position], probability[profile]);
            else
                Assert.Equal(low[profile] + high[profile] == 0 ? double.NaN : Score(profile) > 0 ? 1 : 0, probability[profile]);
        }

        static int Score(int profile) =>
            (profile >> 4 & 1) + (profile >> 3 & 1) - (profile >> 2 & 1) - (profile >> 1 & 1);
    }

    [Fact]
    public void C29AnObservedZeroWithAPositiveMeanStaysRegular()
    {
        var original = TableBasisTests.StructuralTable();
        var axes = original.Table.Axes.ToArray();
        var counts = original.Table.Counts.ToArray();
        foreach (var i in new[] { 0, 1, 4, 5, 8, 9, 12, 13 })
            counts[i] += int.IsEvenInteger(int.PopCount(i)) ? -5 : 5;
        var table = CountTable.Create(axes, counts, original.Table.Support);
        Assert.Equal(4, table.Counts.Count(0) - 2);
        foreach (var (model, df) in new[] { (Pairs, 2), ("AB C", 7) })
        {
            var spec = Model(table, model, SamplingPlan.Poisson);
            var fit = Regular(LogLinear.Fit(spec, Extend, Token));
            Assert.Equal(df, fit.DegreesOfFreedom);
            for (var cell = 0; cell < 16; cell++)
                Near(cell is 3 or 7 ? 0 : 5, fit.FittedCounts[cell]);
            Assert.Equal(Regular(LogLinear.Fit(spec, new LogLinearOptions(), Token)).FittedCounts.ToArray(), fit.FittedCounts.ToArray());

            var margins = MarginProblem.Create(axes, Margins(table, model), table.Support);
            var counted = Assert.IsType<MarginFitResult.Regular>(Ipf.Fit(margins, ExtendMargins, Token)).Fit;
            Assert.Equal(df, counted.DegreesOfFreedom);
            AllNear(fit.FittedCounts, counted.FittedCounts);
        }
    }

    [Fact]
    public void C29StructuralSamplingAndForcedZerosStayDistinct()
    {
        // Cells 0 to 2 are impossible. The total for A = 0, B = 2 and C = 1 is zero, and so is that for A = 1, C = 0 and D = 2.
        // Cell 10 is a zero whose totals are both positive.
        var axes = Axes(2, 3, 2, 3);
        var support = CellMask.Create([.. Enumerable.Range(0, 36).Select(cell => cell > 2)]);
        var counts = Enumerable.Range(0, 36).Select(cell => cell > 2 ? 2L + (5 * cell % 9) : 0).ToArray();
        int[] forced = [15, 16, 17, 20, 26, 32];
        foreach (var cell in forced)
            counts[cell] = 0;
        counts[10] = 0;
        var table = CountTable.Create(axes, counts, support);
        var fit = Check(table, "ABC ACD", null, cells: 27, nominalRank: 19, rank: 17);
        Assert.Equal((14, 10), (fit.NominalDegreesOfFreedom, fit.FaceDegreesOfFreedom));
        Assert.Equal(forced, fit.Support.ForcedZeros.ToArray());
        AllNear(ConditionalIndependence(table), fit.FittedCounts);
        for (var cell = 0; cell < 36; cell++)
        {
            var expected = cell < 3 ? CellSupport.Inactive : forced.Contains(cell) ? CellSupport.ForcedZero : CellSupport.Supported;
            Assert.Equal(expected, fit.Support.Cells[cell]);
            Assert.Equal(cell > 2, fit.Spec.Table.Support[cell]);
            Assert.Equal(expected == CellSupport.Supported, fit.FaceBasis.Design.Spec.Table.Support[cell]);
            Assert.Equal(expected == CellSupport.Supported, fit.FittedCounts[cell] > 0);
            Assert.Equal(expected != CellSupport.Supported, double.IsNaN(fit.PearsonResiduals[cell]));
            Assert.Equal(expected != CellSupport.Supported, double.IsNaN(fit.DevianceResiduals[cell]));
        }

        // By hand, the totals for cell 10 are 5 and 4, out of 26.
        Near(20.0 / 26, fit.FittedCounts[10]);
        Near(-Math.Sqrt(fit.FittedCounts[10]), fit.PearsonResiduals[10]);

        // Copy the two sets of cells to two arrays. Each one restores its own part of the fit.
        bool[] mask = [.. Enumerable.Range(0, 36).Select(cell => fit.Spec.Table.Support[cell])];
        int[] zeros = fit.Support.ForcedZeros.ToArray();
        var again = Extended(LogLinear.Fit(Model(CountTable.Create(axes, counts, CellMask.Create(mask)), "ABC ACD", SamplingPlan.Poisson),
            Extend, Token));
        Assert.Equal(zeros, again.Support.ForcedZeros.ToArray());
        Assert.Equal(fit.FittedCounts.ToArray(), again.FittedCounts.ToArray());
        foreach (var cell in zeros)
            mask[cell] = false;
        var face = Regular(LogLinear.Fit(Model(CountTable.Create(axes, counts, CellMask.Create(mask)), "ABC ACD", SamplingPlan.Poisson),
            Extend, Token));
        Assert.Equal(fit.FittedCounts.ToArray(), face.FittedCounts.ToArray());
        Assert.Equal((fit.FaceDegreesOfFreedom, fit.Deviance, fit.LogLikelihood), (face.DegreesOfFreedom, face.Deviance, face.LogLikelihood));
        Assert.Equal(face.FittedCounts.ToArray(), Regular(LogLinear.Fit(fit.FaceBasis.Design.Spec, Extend, Token)).FittedCounts.ToArray());
    }

    [Theory]
    [InlineData("AB AC BC")]
    [InlineData("AB BC")]
    [InlineData("AB C")]
    [InlineData("A B C")]
    public void BothSolversAgreeForEveryPatternOfZeros(string model)
    {
        var axes = Axes(2, 2, 2);
        var (interiors, faces) = (0, 0);
        for (var pattern = 1; pattern < 256; pattern++)
        {
            var counts = Enumerable.Range(0, 8).Select(cell => (pattern >> cell & 1) * (cell + 3L)).ToArray();
            var table = CountTable.Create(axes, counts);
            var result = LogLinear.Fit(Model(table, model, SamplingPlan.Poisson), Extend, Token);
            var margins = Ipf.Fit(MarginProblem.Create(axes, Margins(table, model)), ExtendMargins, Token);
            if (result is TableFitResult.Regular { Fit: var regular })
            {
                interiors++;
                var counted = Assert.IsType<MarginFitResult.Regular>(margins).Fit;
                Assert.Equal((regular.Rank, regular.DegreesOfFreedom), (counted.Rank, counted.DegreesOfFreedom));
                AllNear(regular.FittedCounts, counted.FittedCounts);
                continue;
            }

            faces++;
            var fit = Extended(result);
            CheckMargins(fit, Assert.IsType<MarginFitResult.Extended>(margins).Fit);
            // The log of a fitted count is finite exactly for a cell with a positive one.
            for (var cell = 0; cell < 8; cell++)
            {
                var log = Assert.Single(fit.Estimate(fit.NominalBasis.Contrast([cell], [1])));
                if (fit.Support.Cells[cell] == CellSupport.Supported)
                    CheckFinite(Math.Log(fit.FittedCounts[cell]), log);
                else
                    Assert.Equal((BoundaryEstimateStatus.Divergent, null), (log.Status, log.Value));
            }
        }

        Assert.InRange(interiors, 20, 235);
        Assert.Equal(255, interiors + faces);
    }

    [Fact]
    public void OnlyFunctionsOfThePositiveMeansAreFinite()
    {
        long[] counts = [0, 9, 14, 6, 11, 8, 5, 0];
        var axes = Axes(2, 2, 2);
        var fit = Extended(LogLinear.Fit(Model(CountTable.Create(axes, counts), Pairs, SamplingPlan.Poisson), Extend, Token));
        // The log mean of one cell, the odds ratio of A and B where C is one, and a comparison of the two corners. The model
        // has no interaction of all three factors, so the products of the means over the two halves of the cube are equal.
        // That fixes the ratio of the corners, although each corner is zero.
        double[] weights =
        [
            0, 1, 0, 0, 0, 0, 0, 0,
            0, 1, 0, -1, 0, -1, 0, 1,
            1, 0, 0, 0, 0, 0, 0, -1,
        ];
        var contrast = fit.NominalBasis.Contrast([0, 1, 2, 3, 4, 5, 6, 7], weights);
        var estimates = fit.Estimate(contrast);
        Assert.Equal(3, estimates.Count);
        CheckFinite(Math.Log(9), estimates[0]);
        Assert.Equal((BoundaryEstimateStatus.Divergent, null), (estimates[1].Status, estimates[1].Value));
        CheckFinite(Math.Log(9.0 * 14 * 11 / (6 * 8 * 5)), estimates[2]);

        // Put one observation in each corner, and make the other counts larger and larger. The finite values settle, and the
        // odds ratio moves by the log of ten each time.
        double[]? last = null;
        for (var scale = 1_000L; scale <= 1_000_000; scale *= 10)
        {
            var scaled = CountTable.Create(axes, [.. counts.Select(count => count == 0 ? 1 : scale * count)]);
            var near = Regular(LogLinear.Fit(Model(scaled, Pairs, SamplingPlan.Poisson), Extend, Token));
            var values = SamplingInference.From(near, Token).Contrast([0, 1, 2, 3, 4, 5, 6, 7], weights).Values.ToArray();
            Assert.Equal(estimates[0].Value!.Value + Math.Log(scale), values[0], 1.0 / scale);
            Assert.Equal(estimates[2].Value!.Value, values[2], 1.0 / scale);
            if (last is not null)
                Assert.Equal(-Math.Log(10), values[1] - last[1], 10.0 / scale);
            last = values;
        }
    }

    [Fact]
    public void AnEstimateSeparatesAForcedZeroFromARepeatedColumn()
    {
        // Cell 0 is impossible. With treatment coding the intercept is its log mean, which no data can determine. The model has
        // every interaction, so the zero in cell 7 is its own total.
        var axes = Axes(2, 2, 2);
        var table = CountTable.Create(axes, [0, 3, 5, 2, 4, 6, 7, 0], CellMask.Create([false, .. Enumerable.Repeat(true, 7)]));
        var offset = Offset.LogExposure([1, 2, 1, 4, 1, 1, 1, 1]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(axes)), SamplingPlan.FixedBy(axes[0]), offset);
        var fit = Extended(LogLinear.Fit(spec, Extend, Token));
        Assert.Equal([7], fit.Support.ForcedZeros.ToArray());
        Assert.Equal((7, 6), (fit.NominalBasis.ColumnRank.Rank, fit.FaceBasis.ColumnRank.Rank));

        var schema = fit.NominalBasis.ColumnRank.Schema;
        Contrast[] rows =
        [
            Contrast.ForColumn(schema.Columns[0]),
            fit.NominalBasis.Contrast([7], [1]),
            fit.NominalBasis.Contrast([1, 3], [1, -1]),
        ];
        var estimates = fit.Estimate(Contrast.Stack(rows));
        Assert.Equal([BoundaryEstimateStatus.NotEstimable, BoundaryEstimateStatus.Divergent, BoundaryEstimateStatus.Finite],
            estimates.Select(estimate => estimate.Status));
        Assert.Null(estimates[0].Value);
        // The means equal the counts, and a contrast leaves out the offsets.
        CheckFinite(Math.Log(3.0 / 2) - Math.Log(2.0 / 4), estimates[2]);

        // The columns of the two designs match, so a contrast from either one asks the same question.
        CheckFinite(estimates[2].Value!.Value, Assert.Single(fit.Estimate(fit.FaceBasis.Contrast([1, 3], [1, -1]))));
        Assert.Throws<ArgumentException>("cells", () => fit.FaceBasis.Contrast([7], [1]));
        Assert.Throws<ArgumentException>("cells", () => fit.NominalBasis.Contrast([0], [1]));
        var other = Extended(LogLinear.Fit(spec, Extend, Token));
        Assert.Throws<ArgumentException>("contrast", () => fit.Estimate(other.NominalBasis.Contrast([1], [1])));
        Assert.Throws<ArgumentNullException>("contrast", () => fit.Estimate(null!));
    }

    [Fact]
    public void AnEmptyFixedProfileIsNotAForcedZero()
    {
        // The first profile of A has a fixed total of zero. Under Poisson sampling the same zeros are forced.
        var axes = Axes(3, 3);
        var table = CountTable.Create(axes, [0, 0, 0, 4, 0, 5, 2, 0, 7]);
        var spec = Model(table, "A B", SamplingPlan.FixedBy(axes[0]));
        var fit = Extended(LogLinear.Fit(spec, Extend, Token));
        Assert.Equal([4, 7], fit.Support.ForcedZeros.ToArray());
        Assert.Equal((2, 1), (fit.NominalDegreesOfFreedom, fit.FaceDegreesOfFreedom));
        AllNear([0, 0, 0, 3, 0, 6, 3, 0, 6], fit.FittedCounts);
        Assert.All(fit.ConditionalProbabilities(axes[1])[..3], value => Assert.True(double.IsNaN(value)));

        fit = Extended(LogLinear.Fit(Model(table, "A B", SamplingPlan.Poisson), Extend, Token));
        Assert.Equal([0, 1, 2, 4, 7], fit.Support.ForcedZeros.ToArray());
        Assert.Equal((4, 1), (fit.NominalDegreesOfFreedom, fit.FaceDegreesOfFreedom));
        AllNear([0, 0, 0, 3, 0, 6, 3, 0, 6], fit.FittedCounts);
        AllNear([1.0 / 3, 0, 2.0 / 3], fit.ConditionalProbabilities(axes[1]).AsSpan(3, 3));
    }

    [Fact]
    public void AnEmptyColumnDoesNotChangeTheMarginFit()
    {
        // The last column has no observations. The smallest mean is 1 × 1 / 200,000, small enough for a loose check to reject it.
        var axes = Axes(2, 120);
        long[] rows = [1, 199_999];
        long[] columns = [1, 199_882, .. Enumerable.Repeat(1L, 117), 0];
        var problem = MarginProblem.Create(axes, [CountTable.Create([axes[0]], rows), CountTable.Create([axes[1]], columns)]);
        var fit = Assert.IsType<MarginFitResult.Extended>(Ipf.Fit(problem, ExtendMargins, Token)).Fit;
        Assert.Equal((121, 120), (fit.NominalRank, fit.FaceRank));
        Assert.Equal((119, 118), (fit.NominalDegreesOfFreedom, fit.FaceDegreesOfFreedom));
        AllNear([.. rows.SelectMany(row => columns.Select(column => row * column / 200_000.0))], fit.FittedCounts);

        var shorter = TableAxis.Create<int>("B", [.. Enumerable.Range(0, 119)]);
        var without = MarginProblem.Create([axes[0], shorter],
            [CountTable.Create([axes[0]], rows), CountTable.Create([shorter], columns[..^1])]);
        var smaller = Assert.IsType<MarginFitResult.Regular>(Ipf.Fit(without, ExtendMargins, Token)).Fit;
        Assert.Equal((smaller.Rank, smaller.DegreesOfFreedom), (fit.FaceRank, fit.FaceDegreesOfFreedom));
        Assert.Equal((smaller.Diagnostics.Sweeps, smaller.Diagnostics.LargestCorrection),
            (fit.Diagnostics.Sweeps, fit.Diagnostics.LargestCorrection));
    }

    [Fact]
    public void ABoundaryFitGivesNoOrdinaryFit()
    {
        // SamplingInference, TableComparison and ModelCriteria all start from a TableFit.
        Type[] ordinary = [typeof(TableFit), typeof(PoissonFit), typeof(TableFitResult.Regular), typeof(FitResult<PoissonFit>)];
        var members = typeof(ExtendedTableFit).GetProperties().Select(property => property.PropertyType)
            .Concat(typeof(ExtendedTableFit).GetMethods().Select(method => method.ReturnType));
        Assert.Empty(members.Intersect(ordinary));

        var users = typeof(ExtendedTableFit).Assembly.GetExportedTypes().SelectMany(type => type.GetMethods())
            .Where(method => method.GetParameters().Any(parameter => parameter.ParameterType == typeof(ExtendedTableFit)));
        Assert.Equal([nameof(TableDiagnostics.FromExtended), nameof(SplitCategories.Partition)], users.Select(method => method.Name).Order());

        // The diagnostics have residuals, but no standard error and no measure of influence for any cell.
        var table = CountTable.Create(Axes(2, 2, 2), [0, 9, 14, 6, 11, 8, 5, 0]);
        var diagnostics = TableDiagnostics.FromExtended(Extended(LogLinear.Fit(Model(table, Pairs, SamplingPlan.Poisson), Extend, Token)), Token);
        foreach (var cell in diagnostics.Series)
        {
            Assert.Equal((double.NaN, double.NaN, double.NaN), (cell.StandardError, cell.AdjustedResidual, cell.CookDistance));
            Assert.NotNull(diagnostics.OneStep(cell.Cell).Ineligibility);
            Assert.NotNull(diagnostics.DeleteCell(cell.Cell, Token).Ineligibility);
            Assert.NotNull(diagnostics.CellOutlier(cell.Cell, Token).Ineligibility);
        }
    }

    [Theory]
    [InlineData(10, 3, true)]
    [InlineData(10, 3, false)]
    [InlineData(1_000_010, 1_000_003, false)]
    public void ScoresKeepTheirOwnCoefficients(int x, int y, bool center)
    {
        // The first row is empty. The model has as many parameters as the other four cells, so their means are their counts.
        var table = CountTable.Create(Axes(3, 2), [0, 0, 5, 15, 10, 10]);
        var association = ScoreTerms.LinearByLinear(table.Axes[0], [x, x + 1, x + 2], table.Axes[1], [y, y + 1], center);
        var fit = Extended(LogLinear.FitScored(Model(table, "A B", SamplingPlan.FixedTotal), [association], Extend, Token));
        Assert.Equal([0, 1], fit.Support.ForcedZeros.ToArray());
        Assert.Equal((5, 4), (fit.NominalBasis.ColumnRank.Rank, fit.FaceBasis.ColumnRank.Rank));

        // The log odds of the second column are log(3) in the second row and 0 in the third, so they fall by log(3) for each
        // step in the scores. The line continues to 2 log(3) in the first row, where both means are zero.
        foreach (var basis in new[] { fit.NominalBasis, fit.FaceBasis })
        {
            var columns = basis.ColumnRank.Schema.ColumnCount;
            var coefficients = new double[2 * columns];
            coefficients[columns - 1] = 1;
            coefficients[columns + columns - 2] = 1;
            var values = fit.Estimate(Contrast.Linear(basis.ColumnRank.Schema, coefficients.AsSpan(0, columns)));
            Near(-Math.Log(3), Assert.Single(values).Value!.Value);
            values = fit.Estimate(Contrast.Linear(basis.ColumnRank.Schema, coefficients.AsSpan(columns)));
            Near(Math.Log(3) * (1 + (center ? 1 : x + 1)), Assert.Single(values).Value!.Value);
        }

        var cells = fit.Estimate(fit.NominalBasis.Contrast([0, 1, 3], [-1, 1, 0, 1, 0, 0, 0, 0, 1]));
        Assert.Equal([BoundaryEstimateStatus.Finite, BoundaryEstimateStatus.Divergent, BoundaryEstimateStatus.Finite],
            cells.Select(cell => cell.Status));
        Near(2 * Math.Log(3), cells[0].Value!.Value);
        Near(Math.Log(15), cells[2].Value!.Value);
    }

    // Fits the table with both solvers and checks what does not depend on the data.
    private static ExtendedTableFit Check(CountTable table, string model, Offset? offset, int cells, int nominalRank, int rank)
    {
        var plain = Model(table, model, SamplingPlan.Poisson);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal([.. plain.Terms.Where(term => !term.IsIntercept)
            .Select(term => Generator.Of([.. term.Axes]))]), SamplingPlan.Poisson, offset);
        var fit = Extended(LogLinear.Fit(spec, Extend, Token));
        Assert.Same(spec, fit.Spec);
        Assert.Same(Extend, fit.Options);
        Assert.Equal(cells, fit.FaceBasis.Matrix.RowCount);
        Assert.Equal(cells + fit.Support.ForcedZeros.Length, fit.NominalBasis.Matrix.RowCount);
        Assert.Equal((nominalRank, rank), (fit.NominalBasis.ColumnRank.Rank, fit.FaceBasis.ColumnRank.Rank));
        SupportProof.Check(fit.Support, [.. table.Axes], spec.Sample.ActiveCells.ToArray(), Margins(table, model));
        var problem = MarginProblem.Create([.. table.Axes], Margins(table, model), table.Support, offset);
        CheckMargins(fit, Assert.IsType<MarginFitResult.Extended>(Ipf.Fit(problem, ExtendMargins, Token)).Fit);
        return fit;
    }

    private static void CheckMargins(ExtendedTableFit fit, ExtendedMarginFit margins)
    {
        Assert.InRange(margins.Diagnostics.MaximumScaledMarginError, 0, 1e-9);
        Assert.Equal(fit.Support.Cells.ToArray(), margins.Support.Cells.ToArray());
        Assert.Equal((fit.NominalBasis.ColumnRank.Rank, fit.FaceBasis.ColumnRank.Rank), (margins.NominalRank, margins.FaceRank));
        Assert.Equal((fit.NominalDegreesOfFreedom, fit.FaceDegreesOfFreedom),
            (margins.NominalDegreesOfFreedom, margins.FaceDegreesOfFreedom));
        AllNear(fit.FittedCounts, margins.FittedCounts);
        foreach (var cell in margins.Support.ForcedZeros)
            Assert.Equal(0, margins.FittedCounts[cell]);
    }

    internal static CountTable Melanoma()
    {
        var counts = Enumerable.Range(0, 72).Select(cell => 1L + (7 * cell % 11)).ToArray();
        foreach (var cell in new[] { 2, 9, 10, 11, 42, 43, 44, 57, 66, 67, 68 })
            counts[cell] = 0;
        return CountTable.Create(Axes(4, 2, 3, 3), counts);
    }

    // For axes A, B, C and D, the total over D times the total over B, divided by the total for A and C.
    private static double[] ConditionalIndependence(CountTable table)
    {
        var (a, b, c, d) = (table.Axes[0], table.Axes[1], table.Axes[2], table.Axes[3]);
        var (first, second, both) = (table.Margin(a, b, c), table.Margin(a, c, d), table.Margin(a, c));
        return [.. Enumerable.Range(0, table.Counts.Length).Select(cell =>
        {
            var levels = table.GetCoordinates(cell);
            var profile = (levels[0] * c.LevelCount) + levels[2];
            var left = first[(((levels[0] * b.LevelCount) + levels[1]) * c.LevelCount) + levels[2]];
            return left * second[(profile * d.LevelCount) + levels[3]] / (double)both[profile];
        })];
    }

    private static void CheckFinite(double expected, BoundaryEstimate actual)
    {
        Assert.Equal(BoundaryEstimateStatus.Finite, actual.Status);
        Near(expected, Assert.NotNull(actual.Value));
    }

    internal static ExtendedTableFit Extended(TableFitResult result)
    {
        var fit = Assert.IsType<TableFitResult.Extended>(result).Fit;
        Assert.InRange(fit.MaximumScaledMarginError, 0, 1e-9);
        Assert.Equal(FitStatus.Success, fit.Record.Status);
        Assert.False(fit.Support.ForcedZeros.IsEmpty);
        foreach (var cell in fit.Support.ForcedZeros)
            Assert.Equal(0, fit.FittedCounts[cell]);
        return fit;
    }

    internal static void AllNear(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
            Near(expected[i], actual[i]);
    }
}
