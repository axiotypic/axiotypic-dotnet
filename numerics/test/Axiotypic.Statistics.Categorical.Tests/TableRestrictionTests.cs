// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Categorical.Tests.TableComparisonTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class TableRestrictionTests
{
    private static readonly long[] Three = [62, 14, 7, 23, 41, 18, 5, 29, 36];

    private static readonly double[] QuasiSymmetric =
    [
        62, 16.432712369706437, 4.567287630293562, 20.567287630293563, 41, 20.432712369706437, 7.432712369706438,
        26.567287630293563, 36
    ];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<bool, bool> PlansAndCodings => new() { { false, false }, { false, true }, { true, false }, { true, true } };

    [Theory]
    [MemberData(nameof(PlansAndCodings))]
    public void C06SymmetryHasClosedForms(bool poisson, bool sum)
    {
        var full = Square(Three, 3, poisson, sum);
        var hypothesis = Symmetry(full, 3);
        var reduced = Restrict(full, hypothesis);
        Near([62, 18.5, 6, 18.5, 41, 23.5, 6, 23.5, 36], reduced.FittedCounts);
        Assert.Same(hypothesis, reduced.Restriction);
        Assert.Null(full.Restriction);
        Assert.Equal((6, 3, poisson ? 6 : 5), (reduced.Rank, reduced.DegreesOfFreedom, reduced.ParameterCount));

        // Pearson and the score are Bowker's statistic, the sum of (a − b)² / (a + b) over the pairs.
        Check(reduced, full, 3, (5.144700772740316, 0.16150295059272443), (26591.0 / 5217, 0.16483123323432886),
            (26591.0 / 5217, 0.16483123323432886));
        Check(Infer(full).WaldTest(hypothesis), 3, 5.001203461812278, 0.17170904211810756);
    }

    [Theory]
    [MemberData(nameof(PlansAndCodings))]
    public void C06QuasiSymmetryInAThreeByThreeTableSolvesACubic(bool poisson, bool sum)
    {
        var full = Square(Three, 3, poisson, sum);
        var hypothesis = QuasiSymmetry(full, 3);
        var quasi = Restrict(full, hypothesis);
        Near(QuasiSymmetric, quasi.FittedCounts);
        Check(quasi, full, 1, (3.1878468108373825, 0.0741876689156485), (3.2522579300200922, 0.07132514046142019),
            (3.2522579300200922, 0.07132514046142019));
        Check(Infer(full).WaldTest(hypothesis), 1, 3.131901841600701, 0.07677412782678293);

        // Symmetry entails quasi-symmetry. The test between them asks for equal margins if quasi-symmetry holds.
        var symmetric = Restrict(full, Symmetry(full, 3));
        Check(symmetric, quasi, 2, (1.9568539619029328, 0.37590193493539636), (1.946943254782668, 0.37776928479518157), null);
        var fixedValue = Infer(symmetric).Estimate(hypothesis.Contrast)[0];
        Near(0, fixedValue.Estimate);
        Assert.Equal(0, fixedValue.StandardError);
        Refuse("hypothesis", "The sampling plan or the restriction", () => Infer(symmetric).WaldTest(hypothesis));
    }

    [Fact]
    public void ARepeatedEquationAddsNoDegreeOfFreedom()
    {
        // The four triples of levels give four equations. Each one follows from the other three.
        var full = Square([40, 12, 9, 4, 7, 33, 15, 11, 13, 8, 28, 17, 6, 10, 21, 35], 4, poisson: false, sum: false);
        foreach (var left in new int?[] { null, 0, 1, 2, 3 })
        {
            var hypothesis = QuasiSymmetry(full, 4, left);
            Assert.Equal(left is null ? 4 : 3, hypothesis.Contrast.RowCount);
            var quasi = Restrict(full, hypothesis);
            Near([40, 8.950734008153521, 11.40008509252634, 4.64918089932014, 10.049265991846479, 33, 12.580898693305528,
                10.369835314847993, 10.59991490747366, 10.419101306694472, 28, 16.980983785831867, 5.35081910067986,
                10.630164685152007, 21.019016214168133, 35], quasi.FittedCounts);
            Check(quasi, full, 3, (4.3209793175322, 0.22882523376477013), (4.284695686673774, 0.232317857910984),
                (4.284695686673774, 0.232317857910984));
            Check(Infer(full).WaldTest(hypothesis), 3, 4.1810842096905585, 0.24256255100403004);
        }
    }

    [Theory]
    [InlineData(SamplingKind.Poisson)]
    [InlineData(SamplingKind.Multinomial)]
    [InlineData(SamplingKind.ProductMultinomial)]
    public void ATargetCanDifferFromZero(SamplingKind kind)
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var table = CountTable.Create([a, b], [48, 27, 31, 54]);
        var plan = kind switch
        {
            SamplingKind.Poisson => SamplingPlan.Poisson,
            SamplingKind.Multinomial => SamplingPlan.FixedTotal,
            _ => SamplingPlan.FixedBy(a)
        };
        var full = Fit(table, plan, [Generator.Of(a, b)]);
        var hypothesis = full.Basis.CreateContrast([0, 1, 2, 3], [1, -1, -1, 1]).EqualTo([Math.Log(2)]);
        var reduced = Restrict(full, hypothesis);
        Near([43.86733451385493, 31.132665486145072, 35.13266548614507, 49.86733451385493], reduced.FittedCounts);
        Check(reduced, full, 1, (1.7920559246714882, 0.1806758695523691), (1.7665304186046766, 0.18381205056960115),
            (1.7665304186046766, 0.18381205056960115));
        Check(Infer(full).WaldTest(hypothesis), 1, 1.759422667049554, 0.18469654327229887);
        var estimate = Infer(reduced).Estimate(hypothesis.Contrast)[0];
        Near(Math.Log(2), estimate.Estimate);
        Assert.Equal(0, estimate.StandardError);

        // The model of independence with log 2 added to one cell is the same model, by another route.
        var offset = Fit(table, plan, [Generator.Of(a), Generator.Of(b)], offset: Offset.Fixed([Math.Log(2), 0, 0, 0]));
        Near(offset.FittedCounts, reduced.FittedCounts);
        Near(offset.LogLikelihood, reduced.LogLikelihood);
        Assert.Equal(offset.ParameterCount, reduced.ParameterCount);

        // If the table has an offset, the equation is about the counts for each unit of exposure.
        double[] logs = [Math.Log(2), Math.Log(0.5), 0, Math.Log(3)];
        var exposed = Fit(table, plan, [Generator.Of(a, b)], offset: Offset.Fixed(logs));
        reduced = Restrict(exposed, exposed.Basis.CreateContrast([0, 1, 2, 3], [1, -1, -1, 1]).EqualTo([Math.Log(2)]));
        offset = Fit(table, plan, [Generator.Of(a), Generator.Of(b)], offset: Offset.Fixed([Math.Log(4), logs[1], logs[2], logs[3]]));
        Near(offset.FittedCounts, reduced.FittedCounts);
        Near(offset.LogLikelihood, reduced.LogLikelihood);
        var means = reduced.FittedCounts;
        Near(2, (means[0] / 2) * (means[3] / 3) / ((means[1] / 0.5) * means[2]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GivenProbabilitiesAreAHypothesisForEveryCell(bool sum)
    {
        // With sum-to-zero coding, the three equations are not at right angles.
        var a = TableAxis.Create<int>("a", [0, 1, 2, 3]);
        var full = Fit(CountTable.Create([a], [93, 41, 27, 19]), SamplingPlan.FixedTotal, [Generator.Of(a)],
            sum ? CodingOptions.Sum : CodingOptions.Treatment);
        var hypothesis = full.Basis.CreateContrast([0, 1, 2, 3], [-1, 1, 0, 0, -1, 0, 1, 0, -1, 0, 0, 1])
            .EqualTo([Math.Log(0.5), Math.Log(0.25), Math.Log(0.25)]);
        var reduced = Restrict(full, hypothesis);
        Near([90, 45, 22.5, 22.5], reduced.FittedCounts);
        Assert.Equal((1, 0), (reduced.Rank, reduced.ParameterCount));
        Check(reduced, full, 3, (1.88595587886738, 0.5964109068212186), (1.9, 0.5934191783624161), (1.9, 0.5934191783624161));
        Check(Infer(full).WaldTest(hypothesis), 3, 1.8910102553419332, 0.5953330643966609);
    }

    [Fact]
    public void C22TermsOfASaturatedTableHaveClosedForms()
    {
        var axes = Enumerable.Range(0, 4).Select(i => TableAxis.Create<int>($"x{i}", [1, -1])).ToArray();
        var table = CountTable.Create(axes, [21, 14, 33, 9, 17, 25, 12, 38, 28, 11, 19, 16, 31, 24, 13, 22]);
        var fit = Fit(table, SamplingPlan.FixedTotal, [Generator.Of(axes)], CodingOptions.Sum);
        var design = fit.Basis.Matrix;
        for (var i = 0; i < 16; i++)
        {
            for (var j = 0; j < 16; j++)
                Assert.Equal(i == j ? 16 : 0, Enumerable.Range(0, 16).Sum(row => design[row, i] * design[row, j]));
        }

        // The variance of each coefficient is the sum of 1/n over the 16 cells, divided by 256.
        var inference = Infer(fit);
        var last = inference.Estimate(Terms(fit, [0, 1, 2]).Contrast)[0];
        Near(0.06270177572323986, last.Estimate);
        Near(0.059522570620958365, last.StandardError);
        Check(inference.WaldTest(Terms(fit, [0, 1, 2])), 1, 1.109676330644502, 0.2921523178829225);
        Check(inference.WaldTest(Terms(fit, [0, 1, 2], [0, 1, 3], [0, 2, 3], [1, 2, 3], [0, 1, 2, 3])), 5, 12.563006039239065,
            0.0278367990507269);
        Check(inference.WaldTest(Terms(fit, [1, 2], [0, 1, 2], [1, 2, 3], [0, 1, 2, 3])), 4, 7.944800596497376,
            0.09362127565400644);
    }

    [Fact]
    public void C35SettingTheColumnsOfATermToZeroRemovesTheTerm()
    {
        var (table, a, b, c) = Injuries();
        var offset = Offset.LogExposure([1, 2, 0.5, 3, 1, 4, 2, 0.25]);
        foreach (var coding in new[] { CodingOptions.Treatment, CodingOptions.Sum })
        {
            var full = Fit(table, SamplingPlan.FixedBy(a, b), [Generator.Of(a, c), Generator.Of(b, c)], coding, offset);
            var hypothesis = Terms(full, [1, 2]);
            var expected = Fit(table, SamplingPlan.FixedBy(a, b), [Generator.Of(a, c)], coding, offset);
            var reduced = Restrict(full, hypothesis);
            Near(expected.FittedCounts, reduced.FittedCounts);
            Near(expected.Deviance, reduced.Deviance);
            Near(expected.LogLikelihood, reduced.LogLikelihood);
            Assert.Equal((expected.Rank, expected.ParameterCount), (reduced.Rank, reduced.ParameterCount));
            Assert.InRange(reduced.MaximumScaledMarginError, 0, 1e-9);
            foreach (var kind in Enum.GetValues<NestedStatistic>())
            {
                Near(TableComparison.Nested(expected, full, kind).Statistic, TableComparison.Nested(reduced, full, kind).Statistic);
            }

            // A test of one coefficient is the square of its marginal test.
            var inference = Infer(full);
            var marginal = inference.Estimate(hypothesis.Contrast)[0];
            Check(inference.WaldTest(hypothesis), 1, marginal.Statistic * marginal.Statistic, marginal.PValue);

            // The two fits give the same covariance, although their columns differ.
            var one = Infer(expected).ExpectedCovariance([0, 1, 5]);
            var other = Infer(reduced).ExpectedCovariance([0, 1, 5]);
            for (var i = 0; i < 3; i++)
            {
                for (var j = 0; j < 3; j++)
                    Near(one[i, j], other[i, j]);
            }
        }
    }

    [Fact]
    public void ARestrictedFitHasTheCovarianceOfItsOwnModel()
    {
        // Under symmetry only the total s of each pair matters. A cell of the pair has a mean of s/2, so its variance is
        // s (1 − s/N) / 4. A diagonal cell keeps the ordinary multinomial variance.
        var full = Square(Three, 3, poisson: false, sum: false);
        var inference = Infer(Restrict(full, Symmetry(full, 3)));
        double total = Three.Sum();
        var covariance = inference.ExpectedCovariance([0, 1, 3, 2]);
        Near(62 * (1 - (62 / total)), covariance[0, 0]);
        Near(37 * (1 - (37 / total)) / 4, covariance[1, 1]);
        Near(37 * (1 - (37 / total)) / 4, covariance[1, 2]);
        Near(-37 * 12 / total / 4, covariance[1, 3]);
        Near(-37 * 62 / total / 2, covariance[0, 1]);

        // Column 1 is the first treatment effect, log m10 − log m00.
        var schema = inference.Fit.Basis.ColumnRank.Schema;
        var effect = inference.Estimate(Contrast.ForColumn(schema.Columns[1]))[0];
        Near(Math.Log(18.5 / 62), effect.Estimate);
        Near(Math.Sqrt((1 / 37.0) + (1 / 62.0)), effect.StandardError);
    }

    [Fact]
    public void AnImpossibleCellAndAnAliasedColumnKeepTheirMeaning()
    {
        var source = TableBasisTests.StructuralTable();
        var axes = source.Table.Axes.ToArray();
        var table = CountTable.Create(axes, [4, 7, 2, 0, 9, 3, 5, 0, 6, 8, 3, 5, 2, 7, 4, 6], source.Table.Support);
        var full = Fit(table, SamplingPlan.FixedTotal,
            [Generator.Of(axes[0], axes[1]), Generator.Of(axes[0], axes[2]), Generator.Of(axes[1], axes[2])]);
        Assert.NotEmpty(full.Basis.ColumnRank.AliasedColumns);
        var candidate = full.Basis.ColumnRank.AliasedColumns[0];
        Refuse("hypothesis", "The table cannot determine row 0", () => Restrict(full, Contrast.ForColumn(candidate).EqualTo()));

        // Every two by two pattern of possible cells for S and A, S and H, and A and H. The last two follow from the others.
        var main = Fit(table, SamplingPlan.FixedTotal, [.. axes.Select(axis => Generator.Of(axis))]);
        var hypothesis = Equations(full, OddsRatio(0, 4, 8, 12), OddsRatio(0, 1, 8, 9), OddsRatio(0, 2, 8, 10), OddsRatio(8, 9, 12, 13),
            OddsRatio(8, 10, 12, 14), OddsRatio(8, 11, 12, 15), OddsRatio(0, 1, 4, 5), OddsRatio(1, 2, 9, 10));
        var reduced = Restrict(full, hypothesis);
        Near(main.FittedCounts, reduced.FittedCounts);
        Assert.Equal(6, TableComparison.Nested(reduced, full, NestedStatistic.Score).DegreesOfFreedom);
        Assert.Equal(6, Infer(full).WaldTest(hypothesis).NumeratorDegreesOfFreedom);
        Assert.Equal(0, reduced.FittedCounts[3]);
        Assert.True(double.IsNaN(reduced.PearsonResiduals[3]));
        Refuse("cells", "Cell 3 has a fitted count of zero", () => full.Basis.CreateContrast([2, 3], [1, -1]));
    }

    [Fact]
    public void RescalingAnEquationLeavesItsTargetAndWaldTestUnchanged()
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var table = CountTable.Create([a], [8, 30]);
        var fit = Fit(table, SamplingPlan.Poisson, [Generator.Of(a)]);
        var inference = Infer(fit);
        foreach (var scale in new[] { double.MaxValue, 1e-200 })
        {
            // With treatment coding the intercept plus the slope is the log mean of the second cell.
            // The hypothesis sets this to 1. Its unrestricted estimate has variance 1/30.
            var equation = Contrast.Linear(fit.Basis.ColumnRank.Schema, [scale, scale]).EqualTo([scale]);
            Near([8, Math.E], Restrict(fit, equation).FittedCounts);
            Near(30 * Math.Pow(Math.Log(30) - 1, 2), inference.WaldTest(equation).Statistic);
        }
    }

    [Fact]
    public void AnExtremeTargetGivesNoFit()
    {
        // An odds ratio of exp(10000) needs a mean that a double cannot hold.
        var full = Square(Three, 3, poisson: false, sum: false);
        var contrast = Equations(full, OddsRatio(0, 1, 3, 4)).Contrast;
        var failure = Assert.IsType<TableFitResult.Failure>(LogLinear.FitRestricted(full, contrast.EqualTo([1e4]), Token));
        Assert.Equal(TableFitError.NotConverged, failure.Error);
        Assert.True(double.IsFinite(Infer(full).WaldTest(contrast.EqualTo([1e4])).Statistic));
        Assert.Throws<OverflowException>(() => Infer(full).WaldTest(contrast.EqualTo([1e300])));
    }

    [Fact]
    public void CountsOfVeryDifferentSizesKeepTheirPrecision()
    {
        // Symmetry has closed forms for any counts. These run from 1 to 2e9.
        var full = Square([5, 1, 40_000_000, 3, 1_999_999_999, 900, 40_010_000, 950, 7], 3, false, false);
        var hypothesis = Symmetry(full, 3);
        var reduced = Restrict(full, hypothesis);
        Near([5, 2, 40_005_000, 2, 1_999_999_999, 925, 40_005_000, 925, 7], reduced.FittedCounts);
        var bowker = (4 / 4.0) + (1e8 / 80_010_000) + (2500 / 1850.0);
        Near(bowker, TableComparison.Nested(reduced, full, NestedStatistic.Pearson).Statistic);
        Near(bowker, TableComparison.Nested(reduced, full, NestedStatistic.Score).Statistic);
        var wald = 0.0;
        foreach (var (one, other) in new[] { (1.0, 3.0), (4e7, 40_010_000.0), (900.0, 950.0) })
            wald += Math.Pow(Math.Log(one / other), 2) * one * other / (one + other);
        Near(wald, Infer(full).WaldTest(hypothesis).Statistic);
    }

    [Fact]
    public void AHypothesisIsRefusedIfItCannotBeFitted()
    {
        var full = Square(Three, 3, poisson: false, sum: false);
        var basis = full.Basis;
        var inference = Infer(full);
        var pair = basis.CreateContrast([1, 3], [1, -1]);
        var twice = basis.CreateContrast([1, 3], [1, -1, -2, 2]);
        Both("The rows of the hypothesis contradict each other.", twice.EqualTo([1, 1]));
        Both("The rows of the hypothesis contradict each other.", basis.CreateContrast([1, 3], [1, -1, 0, 0]).EqualTo([0, 1]));
        Both("The hypothesis does not restrict any coefficient.", basis.CreateContrast([1, 1], [1, -1]).EqualTo());
        Both("Use the schema of Basis.ColumnRank.", Symmetry(Square(Three, 3, false, false), 3));
        Assert.Equal(1, inference.WaldTest(twice.EqualTo([1, -2])).NumeratorDegreesOfFreedom);

        var reduced = Restrict(full, pair.EqualTo());
        Refuse("fit", "Restrict the original fit", () => Restrict(reduced, twice.EqualTo()));
        Assert.Throws<ArgumentNullException>("fit", () => LogLinear.FitRestricted(null!, pair.EqualTo(), Token));
        Assert.Throws<ArgumentNullException>("hypothesis", () => LogLinear.FitRestricted(full, null!, Token));
        Assert.Throws<ArgumentNullException>("hypothesis", () => inference.WaldTest(null!));
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        Assert.Equal(stopped.Token, Assert.Throws<OperationCanceledException>(
            () => LogLinear.FitRestricted(full, pair.EqualTo(), stopped.Token)).CancellationToken);

        void Both(string message, LinearHypothesis hypothesis)
        {
            Refuse("hypothesis", message, () => Restrict(full, hypothesis));
            Refuse("hypothesis", message, () => inference.WaldTest(hypothesis));
        }
    }

    [Fact]
    public void AFixedTotalLimitsWhatAHypothesisCanSay()
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var table = CountTable.Create([a, b], [48, 27, 31, 54]);
        var free = Fit(table, SamplingPlan.Poisson, [Generator.Of(a, b)]);
        var total = Fit(table, SamplingPlan.FixedTotal, [Generator.Of(a, b)]);
        var rows = Fit(table, SamplingPlan.FixedBy(a), [Generator.Of(a, b)]);

        // One mean is 40. With a random total this is an ordinary hypothesis. The other cells keep their counts.
        double[] one = [1, 0, 0, 0];
        Near([40, 27, 31, 54], Restrict(free, Cells(free, one).EqualTo([Math.Log(40)])).FittedCounts);
        const string Fixed = "The hypothesis depends on a total that the sampling plan fixes.";
        Refuse("hypothesis", Fixed, () => Restrict(total, Cells(total, one).EqualTo([Math.Log(40)])));

        // The count of one cell is binomial, so the log of its share of 160 has variance 1/n − 1/160. A Wald test can use that.
        Check(Infer(total).WaldTest(Cells(total, one).EqualTo([Math.Log(40)])), 1,
            Math.Pow(Math.Log(48 / 40.0), 2) / ((1 / 48.0) - (1 / 160.0)), null);

        // Two cells in different rows compare counts that the plan fixed separately. In one total, they compare probabilities.
        double[] column = [1, 0, -1, 0];
        Near([39.5, 27, 39.5, 54], Restrict(total, Cells(total, column).EqualTo()).FittedCounts);
        Refuse("hypothesis", Fixed, () => Restrict(rows, Cells(rows, column).EqualTo()));

        // The only log mean of the smallest model is fixed by the total, so it has no variance.
        var smallest = Fit(table, SamplingPlan.FixedTotal, []);
        Refuse("hypothesis", "The sampling plan or the restriction",
            () => Infer(smallest).WaldTest(Cells(smallest, one).EqualTo([Math.Log(30)])));

        // Each of these two sums can vary. Together they weight every log mean by its count, and the fixed total then leaves
        // no variance to first order.
        double[] sums = [48, 27, 0, 0, 0, 0, 31, 54];
        Refuse("hypothesis", "The sampling plan or the restriction",
            () => Infer(total).WaldTest(Cells(total, sums).EqualTo([290, 320])));
        Assert.Equal(2, Infer(free).WaldTest(Cells(free, sums).EqualTo([290, 320])).NumeratorDegreesOfFreedom);

        var level = Fit(table, SamplingPlan.Poisson, []);
        Refuse("hypothesis", "The hypothesis leaves no parameter to fit.",
            () => Restrict(level, Cells(level, one).EqualTo([Math.Log(30)])));

        static Contrast Cells(TableFit fit, double[] weights) => fit.Basis.CreateContrast([0, 1, 2, 3], weights);
    }

    [Fact]
    public void TwoRestrictedFitsAreNestedOnlyIfOneHypothesisContainsTheOther()
    {
        var full = Square(Three, 3, poisson: false, sum: true);
        var first = OddsRatio(0, 1, 3, 4);
        var second = OddsRatio(4, 5, 7, 8);
        var both = Restrict(full, Equations(full, first, second).Contrast.EqualTo([1.5, 1]));
        var same = Restrict(full, Equations(full, first).Contrast.EqualTo([1.5]));
        var other = Restrict(full, Equations(full, first).Contrast.EqualTo([1.4]));
        foreach (var kind in Enum.GetValues<NestedStatistic>())
            Assert.Equal(1, TableComparison.Nested(both, same, kind).DegreesOfFreedom);
        Refuse("reduced", "The second model does not contain the first.",
            () => TableComparison.Nested(both, other, NestedStatistic.Score));
        Refuse("reduced", "The second model does not contain the first.", () => TableComparison.Nested(
            Restrict(full, Symmetry(full, 3)), same, NestedStatistic.Score));

        // The deviances add up along the chain.
        Near(TableComparison.Nested(both, full, NestedStatistic.LikelihoodRatio).Statistic,
            TableComparison.Nested(both, same, NestedStatistic.LikelihoodRatio).Statistic
            + TableComparison.Nested(same, full, NestedStatistic.LikelihoodRatio).Statistic);
    }

    [Fact]
    public void AContrastOfCellsLeavesOutTheOffset()
    {
        var (table, a, b, c) = Injuries();
        double[] offset = [0, 0.5, 0, 0, -1, 0, 0, 2];
        var fit = Fit(table, SamplingPlan.FixedBy(a, b), [Generator.Of(a, c), Generator.Of(b, c)], CodingOptions.Sum, Offset.Fixed(offset));
        var contrast = fit.Basis.CreateContrast([1, 4, 7], [2, -1, 0, 0, 0, 0.5]);
        Assert.Equal(["Sum 0", "Sum 1"], contrast.Labels);
        var values = Infer(fit).Estimate(contrast).Values;
        Near((2 * (Math.Log(fit.FittedCounts[1]) - 0.5)) - Math.Log(fit.FittedCounts[4]) - 1, values[0]);
        Near(0.5 * (Math.Log(fit.FittedCounts[7]) - 2), values[1]);

        Refuse("cells", "Expected at least one position.", () => fit.Basis.CreateContrast([], [1]));
        Refuse("weights", "Expected 2 weights for each sum.", () => fit.Basis.CreateContrast([0, 1], [1, 2, 3]));
        Refuse("weights", "Expected 2 weights for each sum.", () => fit.Basis.CreateContrast([0, 1], []));
        Refuse("weights", "Expected only finite numbers.", () => fit.Basis.CreateContrast([0, 1], [1, double.NaN]));
        Assert.Throws<ArgumentOutOfRangeException>("cells", () => fit.Basis.CreateContrast([0, 8], [1, 1]));
        Assert.Throws<ArgumentOutOfRangeException>("cells", () => fit.Basis.CreateContrast([-1], [1]));
    }

    private static TableFit Square(long[] counts, int size, bool poisson, bool sum)
    {
        var levels = Enumerable.Range(0, size).ToArray();
        var (first, second) = (TableAxis.Create<int>("first", levels), TableAxis.Create<int>("second", levels));
        return Fit(CountTable.Create([first, second], counts), poisson ? SamplingPlan.Poisson : SamplingPlan.FixedTotal,
            [Generator.Of(first, second)], sum ? CodingOptions.Sum : CodingOptions.Treatment);
    }

    // Each cell above the diagonal has the same mean as its mirror image.
    private static LinearHypothesis Symmetry(TableFit fit, int size) => Equations(fit, [.. Pairs(size).Select(pair =>
        new[] { ((pair.First * size) + pair.Second, 1.0), ((pair.Second * size) + pair.First, -1.0) })]);

    // For levels i, j and k, the product of the means of ij, jk and ki is that of ji, kj and ik.
    private static LinearHypothesis QuasiSymmetry(TableFit fit, int size, int? without = null)
    {
        var rows = new List<(int, double)[]>();
        for (var i = 0; i < size; i++)
        {
            foreach (var (j, k) in Pairs(size).Where(pair => pair.First > i))
            {
                rows.Add([(Cell(i, j), 1), (Cell(j, k), 1), (Cell(k, i), 1), (Cell(j, i), -1), (Cell(k, j), -1), (Cell(i, k), -1)]);
            }
        }

        if (without is int index)
            rows.RemoveAt(index);
        return Equations(fit, [.. rows]);

        int Cell(int row, int column) => (row * size) + column;
    }

    private static IEnumerable<(int First, int Second)> Pairs(int size) =>
        from first in Enumerable.Range(0, size)
        from second in Enumerable.Range(first + 1, size - first - 1)
        select (first, second);

    private static (int Cell, double Weight)[] OddsRatio(int a, int b, int c, int d) => [(a, 1), (b, -1), (c, -1), (d, 1)];

    private static LinearHypothesis Equations(TableFit fit, params (int Cell, double Weight)[][] rows)
    {
        var cells = rows.SelectMany(row => row.Select(term => term.Cell)).Distinct().ToArray();
        var weights = new double[rows.Length * cells.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            foreach (var (cell, weight) in rows[i])
                weights[(i * cells.Length) + Array.IndexOf(cells, cell)] = weight;
        }

        return fit.Basis.CreateContrast(cells, weights).EqualTo();
    }

    // The columns of each term, given by the positions of its axes.
    private static LinearHypothesis Terms(TableFit fit, params int[][] terms)
    {
        var columns = fit.Basis.Design.Columns;
        var schema = fit.Basis.ColumnRank.Schema;
        return Contrast.Stack([.. Enumerable.Range(0, columns.Count)
            .Where(i => terms.Any(term => columns[i].Term.AxisIndices.SequenceEqual(term)))
            .Select(i => Contrast.ForColumn(schema.Columns[i]))]).EqualTo();
    }

    private static TableFit Restrict(TableFit fit, LinearHypothesis hypothesis) =>
        Assert.IsType<TableFitResult.Regular>(LogLinear.FitRestricted(fit, hypothesis, Token)).Fit;

    private static SamplingInference Infer(TableFit fit) => SamplingInference.From(fit, Token);

    private static void Near(double[] expected, ReadOnlySpan<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
            LogLinearTests.Near(expected[i], actual[i]);
    }

    private static void Near(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual) => Near(expected.ToArray(), actual);

    private static void Near(double expected, double actual) => LogLinearTests.Near(expected, actual);

    private static void Check(WaldTestResult test, int df, double statistic, double? probability)
    {
        Near(statistic, test.Statistic);
        Assert.Equal(df, test.NumeratorDegreesOfFreedom);
        Assert.Null(test.DenominatorDegreesOfFreedom);
        if (probability is double value)
            Near(value, test.PValue);
    }

    private static void Check(TableFit reduced, TableFit full, int df, params (double Statistic, double PValue)?[] expected)
    {
        foreach (var kind in Enum.GetValues<NestedStatistic>())
        {
            var test = TableComparison.Nested(reduced, full, kind);
            Assert.Equal(df, test.DegreesOfFreedom);
            if (expected[(int)kind] is not var (statistic, probability))
                continue;

            Near(statistic, test.Statistic);
            Near(probability, test.PValue);
        }
    }

    private static void Refuse(string parameter, string message, Action action) =>
        Assert.StartsWith(message, Assert.Throws<ArgumentException>(parameter, action).Message, StringComparison.Ordinal);
}
