// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class StructuredScoreTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void C26CholesterolAnalogueNestsTheProductInEitherSetOfSlopes()
    {
        var row = TableAxis.Create<int>("row", [1, 2, 3, 4]);
        var column = TableAxis.Create<int>("column", [1, 2, 3, 4]);
        var table = CountTable.Create([row, column], [41, 30, 24, 13, 19, 38, 27, 20, 26, 23, 33, 29, 14, 21, 31, 37]);
        var main = GeneratorSet.Maximal(Generator.Of(row), Generator.Of(column));
        var spec = LogLinearSpec.Create(table, main, SamplingPlan.FixedTotal);
        double[] scores = [1, 2, 3, 4];
        var product = ScoreTerms.LinearByLinear(row, scores, column, scores, center: false);
        var reversed = ScoreTerms.LinearByLinear(row, [4, 3, 2, 1], column, scores);
        var rows = ScoreTerms.SlopesByLevel(column, scores, row);
        var columns = ScoreTerms.SlopesByLevel(row, scores, column);
        scores[0] = 42;

        var independence = Regular(LogLinear.Fit(spec));
        var common = Fit(spec, product);
        var reverse = Fit(spec, reversed);
        var rowFit = Fit(spec, rows);
        var columnFit = Fit(spec, columns);
        var full = Regular(LogLinear.Fit(LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(row, column)),
            SamplingPlan.FixedTotal)));
        Assert.Equal((8, 8), (common.Rank, common.DegreesOfFreedom));
        Near(37.16771196403887, independence.Deviance);
        Near(7.982140638513715, common.Deviance);
        Near(6.905840784052171, rowFit.Deviance);
        Near(7.645775385475544, columnFit.Deviance);
        Near(38.02190957799957, common.FittedCounts[0]);
        const double gamma = 0.2241868470335935;
        Near(gamma, Coefficient(common, 7));
        Near(-gamma, Coefficient(reverse, 7));
        SameFit(common, reverse);
        var adjacent = common.Basis.CreateContrast([0, 1, 4, 5], [1, -1, -1, 1]);
        Near(gamma, SamplingInference.From(common, Token).Estimate(adjacent)[0].Estimate);
        var means = common.FittedCounts;
        Near(Math.Exp(gamma), means[0] * means[5] / (means[1] * means[4]));
        Nested(independence, common, 1);
        foreach (var fit in new[] { rowFit, columnFit })
        {
            Nested(common, fit, 2);
            Nested(fit, full, 6);
        }

        // Fixing the adjacent odds ratio at one removes the entire scored interaction.
        SameFit(independence, Regular(LogLinear.FitRestricted(common, adjacent.EqualTo(), Token)));
        var sum = Fit(spec, rows, CodingOptions.Sum);
        SameFit(rowFit, sum);
        Near(-0.03591534988347538, Coefficient(sum, 8));
        var last = Fit(spec, rows, CodingOptions.Treatment.With(row, Coding.Treatment(4)));
        SameFit(rowFit, last);
        Near(0.07175588484122516 - 0.33955843683251286, Coefficient(last, 9));
    }

    [Fact]
    public void C26OpinionTrendsRecoverTheFullAgeEffectAtDegreeFive()
    {
        var (table, race, sex, opinion, age) = Opinions();
        var strata = Generator.Of(race, sex, opinion);
        var main = GeneratorSet.Maximal(strata, Generator.Of(age));
        var spec = LogLinearSpec.Create(table, main, SamplingPlan.Poisson);
        var full = LogLinearSpec.Create(table, GeneratorSet.Maximal(strata, Generator.Of(age, opinion)), SamplingPlan.Poisson);
        TableFit Trend(int degree) => Fit(spec, ScoreTerms.SlopesByLevel(age, [1, 2, 3, 4, 5, 6], opinion, degree));

        var linear = Trend(1);
        var quadratic = Trend(2);
        var fifth = Trend(5);
        Assert.Equal((53, 51, 45), (linear.DegreesOfFreedom, quadratic.DegreesOfFreedom, fifth.DegreesOfFreedom));
        Near(136.62896658200353, linear.Deviance);
        Near(128.67359545526287, quadratic.Deviance);
        Near(87.34613145536099, fifth.Deviance);
        Near(24.539818054318626, linear.FittedCounts[0]);
        Near(32.474135048738056, quadratic.FittedCounts[^1]);
        Nested(linear, quadratic, 2);
        Nested(quadratic, fifth, 6);
        SameFit(Regular(LogLinear.Fit(full)), fifth);
    }

    [Fact]
    public void C16TheAgeTrendAndTiedMaleEffectsKeepAllTwentyFourProfiles()
    {
        var (source, race, sex, _, age) = Opinions();
        var opinion = TableAxis.Create<string>("opinion", ["Yes", "No"]);
        var counts = source.Counts.ToArray().Where((_, i) => i % 18 >= 6).ToArray();
        var table = CountTable.Create([race, sex, opinion, age], counts);
        var strata = Generator.Of(race, sex, opinion);
        var plan = SamplingPlan.FixedBy(race, sex, age);
        var full = LogLinearSpec.Create(table, GeneratorSet.Maximal(strata, Generator.Of(age, opinion)), plan);
        var reduced = LogLinearSpec.Create(table, GeneratorSet.Maximal(strata), plan);
        var free = Regular(LogLinear.Fit(full));
        var trend = Fit(reduced, ScoreTerms.SlopesByLevel(age, [1, 2, 3, 4, 5, 6], opinion));
        var tied = TieMaleEffects(free);
        var both = TieMaleEffects(trend);

        Assert.Equal((15, 19, 16, 20), (free.DegreesOfFreedom, trend.DegreesOfFreedom, tied.DegreesOfFreedom, both.DegreesOfFreedom));
        Near(28.060053623422395, free.Deviance);
        Near(47.52373310099305, trend.Deviance);
        Near(28.85330439539013, tied.Deviance);
        Near(48.75410760025239, both.Deviance);
        Near(35.17245787205475, both.FittedCounts[0]);
        Near(-0.06364643206741658, Coefficient(both, 28));
        Nested(both, trend, 1);
        Nested(both, tied, 4);
        Nested(tied, free, 1);
        Nested(trend, free, 4);
        Assert.Equal(24, both.Spec.Sample.FixedTotals.Length);
        var probabilities = both.ConditionalProbabilities(opinion, "Yes");
        for (var i = 0; i < 6; i++)
            Near(probabilities[i], probabilities[12 + i]);

        // Compare Yes/No at the same age for the two male groups.
        static TableFit TieMaleEffects(TableFit fit)
        {
            var equal = fit.Basis.CreateContrast([0, 6, 24, 30], [1, -1, -1, 1]).EqualTo();
            return Regular(LogLinear.FitRestricted(fit, equal, Token));
        }
    }

    [Fact]
    public void LayeredProductsCanPoolTwoOfThreeLayersWithoutMergingTheirProfiles()
    {
        var layer = TableAxis.Create<int>("layer", [1, 2, 3]);
        var row = TableAxis.Create<int>("row", [0, 1]);
        var column = TableAxis.Create<int>("column", [0, 1]);
        var table = CountTable.Create([layer, row, column], [24, 12, 12, 24, 9, 18, 18, 9, 24, 6, 6, 24]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(column, layer)), SamplingPlan.FixedBy(row, layer));
        var product = ScoreTerms.LinearByLinear(row, [0, 1], column, [0, 1]);
        int[] groups = [1, 0, 1];
        var pooled = ScoreTerms.Layered(product, layer, groups);
        groups[0] = 0;
        var common = Fit(spec, product);
        var partial = Fit(spec, pooled);
        var separate = Fit(spec, ScoreTerms.Layered(product, layer));
        Assert.Equal((10, 11, 12), (common.Rank, partial.Rank, separate.Rank));
        Assert.Equal(6, partial.Spec.Sample.FixedTotals.Length);
        Near(2 * Math.Log(57.0 / 36), Coefficient(common, 9));
        Near(2 * Math.Log(0.5), Coefficient(partial, 9));
        Near(2 * Math.Log(48.0 / 18), Coefficient(partial, 10));
        Near(36 * 48.0 / 66, partial.FittedCounts[0]);
        Near(30 * 48.0 / 66, partial.FittedCounts[8]);
        var moved = ScoreTerms.LinearByLinear(row, [10_000.1, 10_001.1], column, [10_000.1, 10_001.1], center: false);
        var shifted = Fit(spec, ScoreTerms.Layered(moved, layer, [1, 0, 1]), CodingOptions.Sum);
        SameFit(partial, shifted);
        Near(Coefficient(partial, 9), Coefficient(shifted, 9));
        Near(Coefficient(partial, 10), Coefficient(shifted, 10));
        Near(2 * Math.Log(2), Coefficient(separate, 9));
        Near(2 * Math.Log(4), Coefficient(separate, 11));
        Nested(common, partial, 1);
        Nested(partial, separate, 1);

        var reordered = table.Reorder(column, layer, row);
        var other = LogLinearSpec.Create(reordered, GeneratorSet.Maximal(Generator.Of(column, layer)), SamplingPlan.FixedBy(layer, row));
        var result = Fit(other, pooled);
        for (var i = 0; i < table.Counts.Length; i++)
            Near(partial.FittedCounts[i], result.FittedCounts[(i % 2) * 6 + (i / 2)]);
    }

    [Fact]
    public void ATrendAloneFitsAGeometricProgression()
    {
        var axis = TableAxis.Create<int>("time", [1, 2, 3]);
        // Adding (1, −2, 1) to the geometric progression keeps both the total and the first moment.
        var table = CountTable.Create([axis], [5, 6, 17]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.Poisson);
        var linear = Fit(spec, ScoreTerms.Polynomial(axis, [-1, 0, 1], 1));
        var quadratic = Fit(spec, ScoreTerms.Polynomial(axis, [-1, 0, 1], 2));
        Near(Math.Log(2), Coefficient(linear, 1));
        Near(4, linear.FittedCounts[0]);
        Near(8, linear.FittedCounts[1]);
        Near(16, linear.FittedCounts[2]);
        Near(17, quadratic.FittedCounts[2]);
        Nested(linear, quadratic, 1);
    }

    [Fact]
    public void TiedScoresKeepTheOffsetsAndRowsOfEveryActiveCell()
    {
        var age = TableAxis.Create<int>("age", [1, 2, 3, 4, 5]);
        var answer = TableAxis.Create<int>("answer", [0, 1]);
        var table = CountTable.Create([age, answer], [10, 10, 11, 19, 4, 11, 0, 0, 0, 25],
            CellMask.Create([true, true, true, true, true, true, true, true, false, true]));
        var exposure = Offset.LogExposure([1, 2, 1, 1, 1, 1, 1, 1, 1, 2]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(answer)), SamplingPlan.FixedBy(age), exposure);
        var score = ScoreTerms.Polynomial(age, [0, 1, 1, 2, 3], 1);
        var slopes = ScoreTerms.SlopesByLevel(age, [0, 1, 1, 2, 3], answer);
        var fit = Regular(LogLinear.FitScored(spec, [score, slopes], cancellationToken: Token));
        var basis = fit.Basis;
        Assert.Equal([0, 1, 2, 3, 4, 5, 9], basis.Design.RowToCell.ToArray());
        Assert.Equal([0d, 0, 1, 1, 1, 1, 3], basis.GetColumn(6));
        Assert.Equal([0d, 0, 0, 1, 0, 1, 3], basis.GetColumn(7));
        Assert.Equal(2, basis.ColumnRank.AliasedColumns.Count);
        Assert.Throws<ArgumentException>(() => Coefficient(fit, 6));
        // The odds per unit exposure rise from 1/2 in the first profile to 30/15 in the tied pair.
        Near(Math.Log(4), Coefficient(fit, 7));
        Near(20, fit.FittedCounts[3]);
        Near(10, fit.FittedCounts[5]);
        Near(25, fit.FittedCounts[9]);
        var inference = SamplingInference.From(fit, Token);
        var means = inference.Contrast([0, 1], [0, 1, -1, 1]);
        Near(Math.Log(fit.FittedCounts[1]), means[0].Estimate);
        Near(Math.Log(fit.FittedCounts[1] / fit.FittedCounts[0]), means[1].Estimate);
        SameFit(fit, Fit(spec, slopes));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10_000.1)]
    [InlineData(100_000)]
    public void MovingTheScoreOriginPreservesBothNestingDecisions(double origin)
    {
        var row = TableAxis.Create<int>("row", [0, 1, 2]);
        var column = TableAxis.Create<int>("column", [0, 1, 2]);
        var table = CountTable.Create([row, column], [25, 10, 25, 10, 40, 10, 25, 10, 25]);
        var main = GeneratorSet.Maximal(Generator.Of(row), Generator.Of(column));
        var spec = LogLinearSpec.Create(table, main, SamplingPlan.Poisson);
        double[] scores = [origin - 1, origin, origin + 1];
        var product = Fit(spec, ScoreTerms.LinearByLinear(row, scores, column, scores, center: false));
        var linear = Fit(spec, ScoreTerms.SlopesByLevel(column, [-1, 0, 1], row));
        var curved = Fit(spec, ScoreTerms.SlopesByLevel(column, [1, 0, 1], row));

        // With the main effects, the product adds just the outer product of the centered scores.
        // The curved slopes force the first and last columns to have identical row profiles.
        Assert.Equal(6, product.Rank);
        SameFit(product, Fit(spec, ScoreTerms.LinearByLinear(row, scores, column, scores)));
        Assert.Equal(1, product.Basis.CreateContrast([0, 1, 3, 4], [1, -1, -1, 1]).RowSpan(0)[5]);
        Assert.Throws<ArgumentException>("reduced",
            () => TableComparison.Nested(product, curved, NestedStatistic.LikelihoodRatio));
        Nested(product, linear, 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MovingBothScoreOriginsPreservesTheInteractionAndMapsBackTheMainEffects(bool sum)
    {
        var row = TableAxis.Create<int>("row", [0, 1, 2]);
        var column = TableAxis.Create<int>("column", [0, 1, 2]);
        var table = CountTable.Create([row, column], [25, 10, 5, 10, 40, 10, 5, 10, 25]);
        var main = GeneratorSet.Maximal(Generator.Of(row), Generator.Of(column));
        var spec = LogLinearSpec.Create(table, main, SamplingPlan.Poisson);
        var coding = sum ? CodingOptions.Sum : CodingOptions.Treatment;
        const double origin = 2_000_000;
        double[] scores = [origin - 1, origin, origin + 1];
        var centered = Fit(spec, ScoreTerms.LinearByLinear(row, [-1, 0, 1], column, [-1, 0, 1], center: false), coding);
        var moved = Fit(spec, ScoreTerms.LinearByLinear(row, scores, column, scores, center: false), coding);

        Assert.Equal(6, moved.Rank);
        SameFit(moved, Fit(spec, ScoreTerms.LinearByLinear(row, scores, column, scores), coding));
        SameFit(centered, moved);
        var gamma = Coefficient(centered, 5);
        Near(gamma, Coefficient(moved, 5));
        Near(Coefficient(centered, 0) - origin * (sum ? origin : origin - 2) * gamma, Coefficient(moved, 0));
        Near(Coefficient(centered, 1) + (sum ? origin : -origin) * gamma, Coefficient(moved, 1));
        Assert.Equal(origin * origin, moved.Basis.GetColumn(5)[4]);
        var mean = moved.Basis.CreateContrast([4], [1]);
        Near(Math.Log(centered.FittedCounts[4]), SamplingInference.From(moved, Token).Estimate(mean)[0].Estimate);
    }

    [Fact]
    public void AliasedProductsKeepTheOriginalCoefficientSchemaAndStackedCellContrasts()
    {
        var row = TableAxis.Create<int>("row", [0, 1]);
        var column = TableAxis.Create<int>("column", [0, 1]);
        var table = CountTable.Create([row, column], [25, 10, 10, 40]);
        var main = GeneratorSet.Maximal(Generator.Of(row), Generator.Of(column));
        var spec = LogLinearSpec.Create(table, main, SamplingPlan.Poisson);
        double[] moved = [1e12, 1e12 + 1];
        var first = ScoreTerms.LinearByLinear(row, moved, column, moved, center: false);
        var second = ScoreTerms.LinearByLinear(row, [0, 1], column, [0, 1]);
        var fit = Regular(LogLinear.FitScored(spec, [first, second], cancellationToken: Token));
        var basis = fit.Basis;
        Assert.Equal(4, fit.Rank);
        Assert.False(basis.ColumnRank.IsEstimable(Contrast.ForColumn(basis.ColumnRank.Schema.Columns[0])));
        var cells = Contrast.Stack(basis.CreateContrast([0], [1]), basis.CreateContrast([3], [1]));
        Assert.True(basis.ColumnRank.IsEstimable(cells));
        var inference = SamplingInference.From(fit, Token);
        var estimates = inference.Estimate(cells);
        Near(Math.Log(25), estimates[0].Estimate);
        Near(Math.Log(40), estimates[1].Estimate);
        var adjacent = basis.CreateContrast([0, 1, 2, 3], [1, -1, -1, 1]);
        Near(Math.Log(10), inference.Estimate(adjacent)[0].Estimate);
        SameFit(Regular(LogLinear.Fit(spec)), Regular(LogLinear.FitRestricted(fit, adjacent.EqualTo(), Token)));
    }

    [Fact]
    public void EquivalentScoreOriginsCanServeAsEitherComparisonBasis()
    {
        var row = TableAxis.Create<int>("row", [0, 1, 2]);
        var column = TableAxis.Create<int>("column", [0, 1, 2, 3]);
        var table = CountTable.Create([row, column], [25, 10, 10, 25, 10, 25, 25, 10, 25, 10, 10, 25]);
        var main = GeneratorSet.Maximal(Generator.Of(row), Generator.Of(column));
        var spec = LogLinearSpec.Create(table, main, SamplingPlan.Poisson);
        var centered = Fit(spec, ScoreTerms.LinearByLinear(row, [-1, 0, 1], column, [-2, -1, 1, 2]));
        var moved = Fit(spec, ScoreTerms.LinearByLinear(row, [99_999, 100_000, 100_001],
            column, [99_998, 99_999, 100_001, 100_002], center: false));
        Assert.Equal(7, moved.Rank);
        Near(0, ModelCriteria.From(centered, moved).RSquared);
        Near(0, ModelCriteria.From(moved, centered).RSquared);
        var independence = Regular(LogLinear.Fit(spec));
        Near(0, TableComparison.Nested(independence, moved, NestedStatistic.Score).Statistic);
    }

    private static TableFit LargeProducts()
    {
        var row = TableAxis.Create<int>("row", [0, 1, 2]);
        var column = TableAxis.Create<int>("column", [0, 1, 2]);
        var table = CountTable.Create([row, column], [25, 10, 25, 10, 40, 10, 25, 10, 25]);
        var main = GeneratorSet.Maximal(Generator.Of(row), Generator.Of(column));
        var spec = LogLinearSpec.Create(table, main, SamplingPlan.Poisson);
        double[] scores = [0, 2_000_000, 2_000_001];
        return Fit(spec, ScoreTerms.LinearByLinear(row, scores, column, scores, center: false));
    }

    [Fact]
    public void FixingALargeProductAtZeroKeepsTheInterceptAndMainEffects()
    {
        var fit = LargeProducts();
        var adjacent = fit.Basis.CreateContrast([4, 5, 7, 8], [1, -1, -1, 1]);
        var restricted = Regular(LogLinear.FitRestricted(fit, adjacent.EqualTo(), Token));
        SameFit(Regular(LogLinear.Fit(fit.Spec)), restricted);
        Near(180, restricted.FittedCounts.ToArray().Sum());
    }

    [Fact]
    public void AdjacentScoreDifferencesSurviveCancellationOfLargeProducts()
    {
        var fit = LargeProducts();
        var adjacent = fit.Basis.CreateContrast([4, 5, 7, 8], [1, -1, -1, 1]);
        // The adjacent log odds ratio is the coefficient times the two unit steps.
        Assert.Equal([0d, 0, 0, 0, 0, 1], adjacent.RowSpan(0).ToArray());
        var inference = SamplingInference.From(fit, Token);
        Assert.Equal(Coefficient(fit, 5), inference.Estimate(adjacent)[0].Estimate);
        Assert.Equal(1, inference.WaldTest(adjacent.EqualTo()).NumeratorDegreesOfFreedom);

        var coefficient = inference.Estimate(adjacent)[0];
        var cells = inference.Contrast([4, 5, 7, 8], [1, -1, -1, 1])[0];
        Assert.True(coefficient.StandardError > 0);
        Assert.Equal(coefficient.StandardError, cells.StandardError, 1e-10 * coefficient.StandardError);
        Assert.True(double.IsFinite(cells.Statistic));
        Near(coefficient.Statistic, cells.Statistic);
    }

    [Theory]
    [InlineData(1, 1e-18)]
    [InlineData(1e14, 1)]
    public void RepeatedCellsCancelAcrossEveryContrastColumn(double outside, double inside)
    {
        var fit = LargeProducts();
        var single = fit.Basis.CreateContrast([4], [inside]);
        var repeated = fit.Basis.CreateContrast([8, 4, 8], [outside, inside, -outside]);
        Assert.Equal(4e12 * inside, repeated.RowSpan(0)[5]);
        Assert.Equal(single.RowSpan(0).ToArray(), repeated.RowSpan(0).ToArray());
        var inference = SamplingInference.From(fit, Token);
        Assert.Equal(inference.Estimate(single)[0], inference.Contrast([8, 4, 8], [outside, inside, -outside])[0]);
    }

    [Fact]
    public void UnrepresentableInteractionDoesNotSilentlyFitIndependence()
    {
        var row = TableAxis.Create<int>("row", [0, 1]);
        var column = TableAxis.Create<int>("column", [0, 1]);
        var table = CountTable.Create([row, column], [25, 10, 10, 40]);
        var main = GeneratorSet.Maximal(Generator.Of(row), Generator.Of(column));
        var spec = LogLinearSpec.Create(table, main, SamplingPlan.Poisson);
        double[] scores = [1e-150, Math.BitIncrement(1e-150)];
        var product = ScoreTerms.LinearByLinear(row, scores, column, scores, center: false);
        var failure = Assert.IsType<TableFitResult.Failure>(LogLinear.FitScored(spec, [product], cancellationToken: Token));
        Assert.Equal(TableFitError.RankDeficient, failure.Error);
    }

    [Fact]
    public void NonzeroProductsMustNotRoundToZero()
    {
        var row = TableAxis.Create<int>("row", [0, 1]);
        var column = TableAxis.Create<int>("column", [0, 1]);
        Assert.Throws<ArgumentException>("columnScores",
            () => ScoreTerms.LinearByLinear(row, [0, 1e-170], column, [0, 1e-170]));
        Assert.Throws<ArgumentException>("columnScores",
            () => ScoreTerms.LinearByLinear(row, [1, 1e-170], column, [-1e-170, 1], center: false));

        // The smallest positive double can still represent the product exactly.
        Assert.Equal(1, ScoreTerms.LinearByLinear(row, [0, double.Epsilon], column, [0, -1]).ColumnCount);
    }

    [Fact]
    public void NonzeroPowersMustNotRoundToZero()
    {
        var axis = TableAxis.Create<int>("axis", [0, 1, 2]);
        Assert.Throws<ArgumentException>("scores", () => ScoreTerms.Polynomial(axis, [-1e-170, 0, 1e-170], 2));
        Assert.Throws<ArgumentException>("scores", () => ScoreTerms.Polynomial(axis, [1, 0, 1e-170], 2));
        Assert.Equal(2, ScoreTerms.Polynomial(axis, [-1e-160, 0, 1e-160], 2).ColumnCount);
    }

    [Theory]
    [InlineData(TableFitError.EmptySupport)]
    [InlineData(TableFitError.WorkspaceLimit)]
    [InlineData(TableFitError.CountOverflow)]
    public void InvalidScoreAxesTakePrecedenceOverFitFailures(TableFitError error)
    {
        var axis = TableAxis.Create<int>("axis", [0, 1]);
        var other = TableAxis.Create<int>("axis", [0, 1]);
        var count = error == TableFitError.CountOverflow ? (long)int.MaxValue + 1 : 1;
        var table = CountTable.Create([axis], error == TableFitError.EmptySupport ? [0, 0] : [count, 1]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.FixedBy(axis));
        var options = error == TableFitError.WorkspaceLimit
            ? new LogLinearOptions { MaxWorkspaceBytes = 1 } : new LogLinearOptions();
        var valid = ScoreTerms.Polynomial(axis, [0, 1], 1);
        var failure = Assert.IsType<TableFitResult.Failure>(LogLinear.FitScored(spec, [valid], options, Token));
        Assert.Equal(error, failure.Error);
        foreach (var invalid in new[]
        {
            ScoreTerms.Polynomial(other, [0, 1], 1),
            ScoreTerms.SlopesByLevel(axis, [0, 1], other),
            ScoreTerms.Layered(valid, other)
        })
        {
            Assert.Throws<ArgumentException>("scores", () => LogLinear.FitScored(spec, [invalid], options, Token));
        }
    }

    [Fact]
    public void InvalidScoresAndUnrelatedAxesFailBeforeFitting()
    {
        var a = TableAxis.Create<int>("a", [0, 1, 2]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var other = TableAxis.Create<int>("a", [2, 1, 0]);
        var spec = LogLinearSpec.Create(CountTable.Create([a], [1, 2, 3]), GeneratorSet.Maximal(), SamplingPlan.Poisson);
        Assert.Throws<ArgumentException>("scores", () => ScoreTerms.Polynomial(a, [1, 2], 1));
        Assert.Throws<ArgumentException>("scores", () => ScoreTerms.Polynomial(a, [1, 1, 1], 1));
        Assert.Throws<ArgumentException>("scores", () => ScoreTerms.Polynomial(a, [1, 2, double.NaN], 1));
        Assert.Throws<ArgumentException>("scores", () => ScoreTerms.Polynomial(a, [1, 2, double.MaxValue], 2));
        Assert.Throws<ArgumentOutOfRangeException>("degree", () => ScoreTerms.Polynomial(a, [1, 2, 2], 2));
        Assert.Throws<ArgumentException>("by", () => ScoreTerms.SlopesByLevel(a, [1, 2, 3], a));
        Assert.Throws<ArgumentException>("columnScores", () => ScoreTerms.LinearByLinear(a, [1, 2, 3], b, [1, double.MaxValue]));
        var score = ScoreTerms.Polynomial(other, [1, 2, 3], 1);
        Assert.Throws<ArgumentException>("scores", () => Fit(spec, score));
        Assert.Throws<ArgumentException>("layer", () => ScoreTerms.Layered(score, other));
        Assert.Throws<ArgumentException>("groups", () => ScoreTerms.Layered(score, b, [1, 1]));
    }

    [Fact]
    public void EvenAliasedScoresCountAgainstTheBudgets()
    {
        var axis = TableAxis.Create<int>("axis", [1, 2, 3]);
        var table = CountTable.Create([axis], [4, 7, 8]);
        var terms = GeneratorSet.Maximal(Generator.Of(axis));
        var score = ScoreTerms.Polynomial(axis, [1, 2, 3], 1);
        var narrow = LogLinearSpec.Create(table, terms, SamplingPlan.Poisson, maxColumns: 3);
        Assert.Throws<ArgumentException>("scores", () => Fit(narrow, score));
        var spec = LogLinearSpec.Create(table, terms, SamplingPlan.Poisson);
        var plain = Regular(LogLinear.Fit(spec));
        var options = new LogLinearOptions { MaxWorkspaceBytes = plain.EstimatedWorkspaceBytes };
        var failure = Assert.IsType<TableFitResult.Failure>(LogLinear.FitScored(spec, [score], options, Token));
        Assert.Equal(TableFitError.WorkspaceLimit, failure.Error);
        Assert.Null(failure.Basis);
        SameFit(plain, Fit(spec, score));
    }

    private static (CountTable, TableAxis, TableAxis, TableAxis, TableAxis) Opinions()
    {
        var race = TableAxis.Create<int>("race", [0, 1]);
        var sex = TableAxis.Create<string>("sex", ["Male", "Female"]);
        var opinion = TableAxis.Create<string>("opinion", ["Undecided", "Yes", "No"]);
        var age = TableAxis.Create<int>("age", [1, 2, 3, 4, 5, 6]);
        var counts = new long[72];
        for (var i = 0; i < counts.Length; i++)
        {
            var ageEffect = (i / 6 % 3) switch { 1 => 2 * (i % 6), 2 => 5 - i % 6, _ => 0 };
            counts[i] = 12 + ((17 * i + 5 * i * i) % 29) + ageEffect;
        }

        return (CountTable.Create([race, sex, opinion, age], counts), race, sex, opinion, age);
    }

    private static TableFit Fit(LogLinearSpec spec, ScoreTerms scores, CodingOptions? coding = null) =>
        Regular(LogLinear.FitScored(spec, [scores], new LogLinearOptions { Coding = coding ?? CodingOptions.Treatment }, Token));

    private static double Coefficient(TableFit fit, int index) =>
        SamplingInference.From(fit, Token).Estimate(Contrast.ForColumn(fit.Basis.ColumnRank.Schema.Columns[index]))[0].Estimate;

    private static void SameFit(TableFit first, TableFit second)
    {
        Assert.Equal(first.Rank, second.Rank);
        Near(first.Deviance, second.Deviance);
        for (var i = 0; i < first.FittedCounts.Length; i++)
            Near(first.FittedCounts[i], second.FittedCounts[i]);
    }

    private static void Nested(TableFit smaller, TableFit larger, int df)
    {
        var test = TableComparison.Nested(smaller, larger, NestedStatistic.LikelihoodRatio);
        Assert.Equal(df, test.DegreesOfFreedom);
        Near(smaller.Deviance - larger.Deviance, test.Statistic);
    }
}
