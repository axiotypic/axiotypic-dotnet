// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class ScoreTermsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void C26LinearByLinearKeepsBothMarginsAndHasOneCommonOddsRatio()
    {
        var row = TableAxis.Create<int>("row", [1, 2, 3, 4]);
        var column = TableAxis.Create<int>("column", [1, 2, 3, 4]);
        var table = CountTable.Create([row, column], [35, 10, 11, 4, 13, 22, 15, 14, 8, 16, 28, 68, 4, 16, 66, 254]);
        var main = GeneratorSet.Maximal(Generator.Of(row), Generator.Of(column));
        var spec = LogLinearSpec.Create(table, main, SamplingPlan.FixedTotal);
        var independence = Regular(LogLinear.Fit(spec));
        var full = Regular(LogLinear.Fit(LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(row, column)),
            SamplingPlan.FixedTotal)));
        double[] scores = [1, 2, 3, 4];
        var product = ScoreTerms.LinearByLinear(row, scores, column, scores);
        var byRow = ScoreTerms.SlopesByLevel(column, scores, row);
        var byColumn = ScoreTerms.SlopesByLevel(row, scores, column);
        scores[2] = 0;

        var common = Fit(spec, product);
        Assert.Same(product, Assert.Single(common.Basis.Scores));
        Assert.Equal((8, 8, 7), (common.Rank, common.DegreesOfFreedom, common.ParameterCount));
        Near(232.22911858929712, independence.Deviance);
        Near(7.661782039210749, common.Deviance);
        Near(Math.Log(2), common.Poisson.Coefficients.AsReadOnlySpan()[7]);
        for (var i = 0; i < 4; i++)
        {
            for (var j = 0; j < 4; j++)
                Near(16 * Math.Pow(2, (i - 1) * (j - 1)), common.FittedCounts[(4 * i) + j]);
        }

        var odds = common.Basis.CreateContrast([0, 1, 4, 5], [1, -1, -1, 1]);
        Near(Math.Log(2), SamplingInference.From(common, Token).Estimate(odds)[0].Estimate);
        var noAssociation = Regular(LogLinear.FitRestricted(common, odds.EqualTo(), Token));
        SameFit(independence, noAssociation);
        Nested(independence, common, 1, 224.56733655008637);
        var rows = Fit(spec, byRow);
        var columns = Fit(spec, byColumn);
        Nested(common, rows, 2, 0.23804741285176);
        Nested(common, columns, 2, 0.71664804786898);
        Nested(rows, full, 6, 7.42373462635899);
        Nested(columns, full, 6, 6.94513399134177);
        Assert.Throws<ArgumentException>("reduced", () => TableComparison.Nested(rows, columns, NestedStatistic.LikelihoodRatio));

        var shifted = ScoreTerms.LinearByLinear(row, [4, 3, 2, 1], column, [1e14, 1e14 + 2, 1e14 + 4, 1e14 + 6]);
        var reversed = Fit(spec, shifted, CodingOptions.Sum);
        SameFit(common, reversed);
        Near(-Math.Log(2) / 2, reversed.Poisson.Coefficients.AsReadOnlySpan()[7]);
        SameFit(rows, Fit(spec, byRow, CodingOptions.Treatment.With(row, Coding.Treatment(3))));
        SameFit(columns, Fit(spec, byColumn, CodingOptions.Sum));
    }

    [Fact]
    public void C26FifthDegreeRecoversEveryAgeEffect()
    {
        var region = TableAxis.Create<int>("region", [0, 1]);
        var sex = TableAxis.Create<int>("sex", [0, 1]);
        var age = TableAxis.Create<int>("age", [1, 2, 3, 4, 5, 6]);
        var opinion = TableAxis.Create<string>("opinion", ["undecided", "yes", "no"]);
        var table = CountTable.Create([region, sex, age, opinion],
        [
            19, 1, 128, 10, 14, 64, 19, 13, 32, 16, 32, 16, 16, 64, 8, 16, 128, 4,
            16, 4, 128, 16, 8, 64, 16, 16, 32, 16, 32, 16, 16, 64, 8, 16, 128, 4,
            16, 4, 128, 16, 8, 64, 16, 16, 32, 20, 32, 12, 8, 64, 16, 20, 128, 0,
            16, 4, 128, 16, 8, 64, 16, 16, 32, 16, 32, 16, 16, 64, 8, 16, 128, 4
        ]);
        var groups = Generator.Of(region, sex, opinion);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(groups, Generator.Of(age)), SamplingPlan.FixedTotal);
        var all = LogLinearSpec.Create(table, GeneratorSet.Maximal(groups, Generator.Of(age, opinion)), SamplingPlan.FixedTotal);
        var linear = Trend(1);
        var quadratic = Trend(2);
        var full = Regular(LogLinear.Fit(all));
        Assert.Equal(53, linear.DegreesOfFreedom);
        Assert.Equal(51, quadratic.DegreesOfFreedom);
        Near(33.196046052482245, linear.Deviance);
        Near(33.07894484811773, quadratic.Deviance);
        Near(25.7963945510677, full.Deviance);
        Nested(linear, quadratic, 2, 0.117101204364515);
        SameFit(full, Trend(5));

        TableFit Trend(int degree) => Fit(spec, ScoreTerms.SlopesByLevel(age, [1, 2, 3, 4, 5, 6], opinion, degree));
    }

    [Fact]
    public void C16TyingTwoEffectsKeepsAllTwentyFourFixedProfiles()
    {
        var sex = TableAxis.Create<string>("sex", ["male", "female"]);
        var region = TableAxis.Create<int>("region", [0, 1]);
        var age = TableAxis.Create<int>("age", [1, 2, 3, 4, 5, 6]);
        var vote = TableAxis.Create<string>("vote", ["no", "yes"]);
        long[] yes = [5, 9, 8, 13, 19, 23, 7, 10, 12, 18, 21, 25, 14, 13, 15, 22, 28, 30, 17, 20, 25, 23, 27, 34];
        var table = CountTable.Create([sex, region, age, vote], yes.SelectMany(n => new[] { 40 - n, n }).ToArray());
        var groups = Generator.Of(sex, region, vote);
        var plan = SamplingPlan.FixedBy(sex, region, age);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(groups), plan);
        var all = LogLinearSpec.Create(table, GeneratorSet.Maximal(groups, Generator.Of(age, vote)), plan);
        var full = Regular(LogLinear.Fit(all));
        var trend = Fit(spec, ScoreTerms.SlopesByLevel(age, [1, 2, 3, 4, 5, 6], vote));
        var tied = Tie(full);
        var both = Tie(trend);
        Check(full, 15, 6.572087308742738);
        Check(tied, 16, 9.162288204215876);
        Check(trend, 19, 8.60779857034818);
        Check(both, 20, 11.178657449149785);
        Nested(both, tied, 4, 2.01636924493391);
        Nested(both, trend, 1, 2.570858878801605);
        var probabilities = both.ConditionalProbabilities(vote, "yes");
        for (var i = 0; i < 6; i++)
            Near(probabilities[i], probabilities[6 + i]);

        static TableFit Tie(TableFit fit) => Regular(LogLinear.FitRestricted(fit,
            fit.Basis.CreateContrast([0, 1, 12, 13], [1, -1, -1, 1]).EqualTo(), Token));

        static void Check(TableFit fit, int df, double deviance)
        {
            Assert.Equal(df, fit.DegreesOfFreedom);
            Near(deviance, fit.Deviance);
            Assert.Equal(24, fit.Spec.Sample.FixedTotals.Length);
            for (var i = 0; i < 48; i += 2)
                Near(40, fit.FittedCounts[i] + fit.FittedCounts[i + 1]);
        }
    }

    [Fact]
    public void C26OppositeAssociationsCancelOnlyInTheCommonModel()
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var layer = TableAxis.Create<int>("layer", [0, 1]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var table = CountTable.Create([a, layer, b], [30, 10, 10, 30, 10, 30, 30, 10]);
        var terms = GeneratorSet.Maximal(Generator.Of(a, layer), Generator.Of(b, layer));
        var spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(layer));
        var product = ScoreTerms.LinearByLinear(a, [0, 1], b, [0, 1]);
        var common = Fit(spec, product);
        var separate = Fit(spec, ScoreTerms.Layered(product, layer));
        var coefficients = separate.Poisson.Coefficients.AsReadOnlySpan();
        Near(Math.Log(9), coefficients[6]);
        Near(-Math.Log(9), coefficients[7]);
        for (var i = 0; i < table.Counts.Length; i++)
        {
            Near(table.Counts[i], separate.FittedCounts[i]);
            Near(20, common.FittedCounts[i]);
        }

        Nested(common, separate, 1, 8 * ((30 * Math.Log(1.5)) + (10 * Math.Log(0.5))));
        var equal = separate.Basis.CreateContrast([0, 1, 4, 5, 2, 3, 6, 7], [1, -1, -1, 1, -1, 1, 1, -1]);
        SameFit(common, Regular(LogLinear.FitRestricted(separate, equal.EqualTo(), Token)));
    }

    [Fact]
    public void C16TiedScoresPoolOddsWithoutMergingRowsOrDroppingALegalZero()
    {
        var group = TableAxis.Create<int>("group", [0, 1, 2, 3, 4]);
        var vote = TableAxis.Create<int>("vote", [0, 1]);
        var table = CountTable.Create([group, vote], [20, 5, 0, 0, 30, 0, 30, 30, 20, 20]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(vote)), SamplingPlan.FixedBy(group));
        var scores = ScoreTerms.SlopesByLevel(group, [0, 3, 1, 1, 2], vote);
        var fit = Fit(spec, scores);
        Assert.Equal((8, 2, 2), (fit.Basis.Matrix.RowCount, fit.ParameterCount, fit.DegreesOfFreedom));
        Assert.Equal([0d, 0, 0, 1, 0, 1, 0, 2], fit.Basis.GetColumn(spec.CandidateColumnCount));
        Near(10, fit.FittedCounts[5]);
        Near(20, fit.FittedCounts[7]);
        Assert.True(double.IsNaN(fit.ConditionalProbabilities(vote, 1)[1]));
        var repeated = Regular(LogLinear.FitScored(spec, [scores, scores], cancellationToken: Token));
        SameFit(fit, repeated);
        Assert.Equal(-1, repeated.Basis.CandidateToBasis[^1]);
        var odds = repeated.Basis.CreateContrast([0, 1, 4, 5], [1, -1, -1, 1]);
        Near(Math.Log(2), SamplingInference.From(repeated, Token).Estimate(odds)[0].Estimate);
    }

    [Fact]
    public void C26PowersAndSlopeDeviationsFollowTheDeclaredCoding()
    {
        var x = TableAxis.Create<int>("x", [1, 2, 3]);
        var group = TableAxis.Create<int>("group", [0, 1]);
        var table = CountTable.Create([x, group], [3, 5, 6, 15, 48, 45]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(group)), SamplingPlan.Poisson);
        var common = ScoreTerms.Polynomial(x, [1, 2, 3], 2);
        var differences = ScoreTerms.SlopesByLevel(x, [1, 2, 3], group, 2);
        var options = new LogLinearOptions { Coding = CodingOptions.Sum };
        var fit = Regular(LogLinear.FitScored(spec, [common, differences], options, Token));
        Assert.Equal([1d, -1, 1, -1, 1, -1], fit.Basis.GetColumn(1));
        Assert.Equal([0d, 0, 1, 1, 2, 2], fit.Basis.GetColumn(2));
        Assert.Equal([0d, 0, 1, 1, 4, 4], fit.Basis.GetColumn(3));
        Assert.Equal([0d, 0, 1, -1, 2, -2], fit.Basis.GetColumn(4));
        Assert.Equal([0d, 0, 1, -1, 4, -4], fit.Basis.GetColumn(5));
        var beta = fit.Poisson.Coefficients.AsReadOnlySpan();
        Near(Math.Log(3) / 2, beta[2]);
        Near(Math.Log(2) / 2, beta[3]);
        Near(-Math.Log(3) / 2, beta[4]);
        Near(Math.Log(2) / 2, beta[5]);
        Assert.Throws<ArgumentOutOfRangeException>("candidate", () => fit.Basis.GetColumn(6));
    }

    [Fact]
    public void NestedChecksTheDifferenceBetweenNearlyEqualScoreColumns()
    {
        var x = TableAxis.Create<int>("x", [0, 1, 2, 3, 4]);
        var table = CountTable.Create([x], [10, 35, 20, 20, 15]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.Poisson);
        double[] tied = [0, 1, 1, 2, 3];
        var cubic = Fit(spec, ScoreTerms.Polynomial(x, tied, 3));
        var first = ScoreTerms.Polynomial(x, tied, 1);
        var second = ScoreTerms.Polynomial(x, [0, 1, 1 + 1e-11, 2, 3], 1);
        var pair = Regular(LogLinear.FitScored(spec, [first, second], cancellationToken: Token));

        // Only the pair can vary the third cell independently of the second.
        Assert.Equal((3, 4), (pair.Rank, cubic.Rank));
        Assert.Throws<ArgumentException>("reduced", () => TableComparison.Nested(pair, cubic, NestedStatistic.LikelihoodRatio));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1e155)]
    public void NestedDistinguishesLinearAndAlternatingScoresAtEitherScale(double scale)
    {
        var x = TableAxis.Create<int>("x", [0, 1, 2, 3]);
        var table = CountTable.Create([x], [10, 20, 20, 10]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.Poisson);
        var linear = Fit(spec, ScoreTerms.Polynomial(x, [0, scale, 2 * scale, 3 * scale], 1));
        var alternating = Fit(spec, ScoreTerms.Polynomial(x, [0, scale, 0, scale], 1));
        var quadratic = Fit(spec, ScoreTerms.Polynomial(x, [0, 1, 2, 3], 2));

        Assert.Equal(1, TableComparison.Nested(linear, quadratic, NestedStatistic.LikelihoodRatio).DegreesOfFreedom);
        Assert.Throws<ArgumentException>("reduced", () =>
            TableComparison.Nested(alternating, quadratic, NestedStatistic.LikelihoodRatio));
    }

    [Fact]
    public void CenteringAllowsDeclaredTiesButCannotCreateNewOnes()
    {
        var group = TableAxis.Create<int>("group", [0, 1, 2]);
        var vote = TableAxis.Create<int>("vote", [0, 1]);
        var tied = ScoreTerms.SlopesByLevel(group, [1e16, 0, 0], vote);
        Assert.Equal(1, tied.ColumnCount);

        // Both 0 and 1 round to -1e16 after subtracting the first score.
        var error = Assert.Throws<ArgumentException>("scores", () => ScoreTerms.SlopesByLevel(group, [1e16, 0, 1], vote));
        Assert.Contains("Rescale", error.Message, StringComparison.Ordinal);
        var unsorted = TableAxis.Create<int>("unsorted", [0, 1, 2, 3]);
        Assert.Throws<ArgumentException>("columnScores", () =>
            ScoreTerms.LinearByLinear(vote, [0, 1], unsorted, [1e16, 0, 4, 1]));
    }

    [Fact]
    public void SmallScoreProductsKeepBothRowRestrictionsInTheFitAndWaldTest()
    {
        var row = TableAxis.Create<int>("row", [0, 1]);
        var column = TableAxis.Create<int>("column", [0, 1]);
        var table = CountTable.Create([row, column], [30, 10, 10, 30]);
        var terms = GeneratorSet.Maximal(Generator.Of(row), Generator.Of(column));
        var spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(row));
        var fit = Fit(spec, ScoreTerms.LinearByLinear(row, [0, 1e-6], column, [0, 1e-6]));
        var both = fit.Basis.CreateContrast([0, 1, 2, 3], [-1, 1, 0, 0, 0, 0, -1, 1]).EqualTo();

        var restricted = Regular(LogLinear.FitRestricted(fit, both, Token));
        foreach (var mean in restricted.FittedCounts)
            Near(20, mean);
        Assert.Equal(2, SamplingInference.From(fit, Token).WaldTest(both).NumeratorDegreesOfFreedom);
    }

    [Fact]
    public void RestrictingALargeScoreToZeroKeepsTheCommonIntercept()
    {
        var x = TableAxis.Create<int>("x", [0, 1]);
        var table = CountTable.Create([x], [10, 20]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.Poisson);
        var fit = Fit(spec, ScoreTerms.Polynomial(x, [0, 1e12], 1));
        var slope = Contrast.ForColumn(fit.Basis.ColumnRank.Schema.Columns[1]);
        var restricted = Regular(LogLinear.FitRestricted(fit, slope.EqualTo(), Token));

        // The common Poisson mean is the arithmetic mean, regardless of the units of x.
        Near(15, restricted.FittedCounts[0]);
        Near(15, restricted.FittedCounts[1]);
        var second = fit.Basis.CreateContrast([1], [1]);
        Near(Math.Log(15), SamplingInference.From(restricted, Token).Estimate(second)[0].Estimate);
    }

    [Fact]
    public void AScoredRestrictionAndItsWaldTestUseTheOriginalCoefficientUnits()
    {
        const double scale = 1e12;
        var x = TableAxis.Create<int>("x", [0, 1]);
        var table = CountTable.Create([x], [10, 20]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.Poisson);
        var fit = Fit(spec, ScoreTerms.Polynomial(x, [0, scale], 1));
        var slope = Contrast.ForColumn(fit.Basis.ColumnRank.Schema.Columns[1]);
        var triple = slope.EqualTo([Math.Log(3) / scale]);
        var test = SamplingInference.From(fit, Token).WaldTest(triple);
        // The estimated log ratio is log(2) with variance 1/10 + 1/20.
        Near(Math.Pow(Math.Log(2.0 / 3), 2) / 0.15, test.Statistic);

        var restricted = Regular(LogLinear.FitRestricted(fit, triple, Token));
        Near(7.5, restricted.FittedCounts[0]);
        Near(22.5, restricted.FittedCounts[1]);
        var estimate = SamplingInference.From(restricted, Token).Estimate(slope)[0];
        Near(Math.Log(3), scale * estimate.Estimate);
        Assert.Equal(0, estimate.StandardError);
    }

    [Fact]
    public void CloseScoresGiveTheSameUnitContrastAsAStepFromZeroToOne()
    {
        const double scale = 1L << 44;
        var x = TableAxis.Create<int>("x", [0, 1, 2]);
        var table = CountTable.Create([x], [10, 20, 20]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.Poisson);
        var fit = Fit(spec, ScoreTerms.Polynomial(x, [0, 1, 1 + (1 / scale)], 1));
        var close = fit.Basis.CreateContrast([1, 2], [-scale, scale]);
        var unit = fit.Basis.CreateContrast([0, 1], [-1, 1]);

        Assert.Equal(1, close.RowSpan(0)[1]);
        var inference = SamplingInference.From(fit, Token);
        Near(inference.Estimate(unit)[0].Estimate, inference.Estimate(close)[0].Estimate);
        var restricted = Regular(LogLinear.FitRestricted(fit, close.EqualTo(), Token));
        foreach (var mean in restricted.FittedCounts)
            Near(50.0 / 3, mean);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1e307)]
    public void ALargeRankToleranceCannotHideAMissedScoreEquation(double scale)
    {
        var x = TableAxis.Create<int>("x", [0, 1, 2]);
        var table = CountTable.Create([x], [12, 6, 12]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.Poisson);
        var first = ScoreTerms.Polynomial(x, [0, 1, 2], 1);
        var second = ScoreTerms.Polynomial(x, [0, scale, 2.0001 * scale], 1);
        var options = new LogLinearOptions { Counts = new CountFitOptions { RankTolerance = 1e-3 } };
        var failure = Assert.IsType<TableFitResult.Failure>(LogLinear.FitScored(spec, [first, second], options, Token));
        Assert.Equal(TableFitError.InvalidSolution, failure.Error);
        Assert.Equal(-1, failure.Basis!.CandidateToBasis[2]);
        // The second equation misses by 0.0002 times the scale. At 1e307 the denominator alone overflows.
        Near(0.0002 / 30.0012, failure.MaximumScaledMarginError!.Value);
        var errors = TableMargins.Errors(failure.Basis, [10, 10, 10], Token);
        Near(0.0002, errors.Absolute / scale);
    }

    [Fact]
    public void ScoreTermsCheckTheAxesTheArithmeticAndBothBudgets()
    {
        var a = TableAxis.Create<int>("a", [0, 1, 2]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var table = CountTable.Create([a, b], [8, 4, 6, 6, 4, 8]);
        var terms = GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b));
        var spec = LogLinearSpec.Create(table, terms, SamplingPlan.Poisson);
        var product = ScoreTerms.LinearByLinear(a, [0, 1, 2], b, [0, 1]);
        Assert.Throws<ArgumentException>("scores", () => ScoreTerms.Polynomial(a, [0, 1], 1));
        Assert.Throws<ArgumentException>("scores", () => ScoreTerms.Polynomial(a, [0, 0, 0], 1));
        Assert.Throws<ArgumentException>("scores", () => ScoreTerms.Polynomial(a, [0, double.NaN, 1], 1));
        Assert.Throws<ArgumentException>("scores", () => ScoreTerms.Polynomial(a, [0, 1e200, 1], 2));
        Assert.Throws<ArgumentException>("columnScores", () => ScoreTerms.LinearByLinear(a, [0, 1e-200, 1], b, [0, 1e-200]));
        Assert.Throws<ArgumentOutOfRangeException>("degree", () => ScoreTerms.Polynomial(a, [0, 1, 2], 3));
        Assert.Throws<ArgumentException>("by", () => ScoreTerms.SlopesByLevel(a, [0, 1, 2], a));
        Assert.Throws<ArgumentException>("layer", () => ScoreTerms.Layered(product, b));
        var copy = TableAxis.Create<int>("b", [0, 1]);
        Assert.Throws<ArgumentException>("scores", () => Fit(spec, ScoreTerms.Polynomial(copy, [0, 1], 1)));
        var narrow = LogLinearSpec.Create(table, terms, SamplingPlan.Poisson, maxColumns: 4);
        var few = LogLinearSpec.Create(table, terms, SamplingPlan.Poisson, maxTerms: 3);
        Assert.Throws<ArgumentException>("scores", () => Fit(narrow, product));
        Assert.Throws<ArgumentException>("scores", () => Fit(few, product));

        var options = new LogLinearOptions { MaxWorkspaceBytes = Regular(LogLinear.Fit(spec)).EstimatedWorkspaceBytes };
        var failure = Assert.IsType<TableFitResult.Failure>(LogLinear.FitScored(spec, [product], options, Token));
        Assert.Equal(TableFitError.WorkspaceLimit, failure.Error);
        Assert.Null(failure.Basis);
    }

    private static TableFit Fit(LogLinearSpec spec, ScoreTerms scores, CodingOptions? coding = null) =>
        Regular(LogLinear.FitScored(spec, [scores], new LogLinearOptions { Coding = coding ?? CodingOptions.Treatment }, Token));

    private static void SameFit(TableFit expected, TableFit actual)
    {
        Assert.Equal(expected.Rank, actual.Rank);
        Near(expected.LogLikelihood, actual.LogLikelihood);
        Near(expected.Deviance, actual.Deviance);
        for (var i = 0; i < expected.FittedCounts.Length; i++)
            Near(expected.FittedCounts[i], actual.FittedCounts[i]);
    }

    private static void Nested(TableFit reduced, TableFit full, int df, double improvement)
    {
        var comparison = TableComparison.Nested(reduced, full, NestedStatistic.LikelihoodRatio);
        Assert.Equal(df, comparison.DegreesOfFreedom);
        Near(improvement, comparison.Statistic);
    }
}
