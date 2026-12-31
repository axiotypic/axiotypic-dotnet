// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Testing;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class GskTransformTests
{
    [Fact]
    public void RepeatedCellsCancelBeforeTakingLogsOrShares()
    {
        var sample = Scores();
        int[] cells = [0, 1, 0];
        double[] weights = [1e40, 1, -1e40];
        var logs = GskTransform.LogCounts(sample, cells, weights);
        Near(Math.Log(9), logs.Values[0]);
        Near(1.0 / 9 - 1.0 / 26, logs.Covariance[0, 0]);
        var shares = GskTransform.Proportions(sample, cells, weights);
        Near(9.0 / 26, shares.Values[0]);
        Near(9.0 * 17 / (26 * 26 * 26), shares.Covariance[0, 0]);
    }

    [Fact]
    public void TheLogRatioKeepsAOneCountDifferenceAboveDoublePrecision()
    {
        var a = TableAxis.Create<int>("a", [0, 1, 2]);
        const long n = 1L << 60;
        var sample = SamplingPlan.FixedTotal.Apply(CountTable.Create([a], [1, n, n + 1]));

        // log(1 + 1/n) differs from 1/n by less than 1/(2n²).
        var logs = GskTransform.LogCounts(sample, [0, 1, 2], [1, -1, 1, 0, 1, -1, 0, 0, 0]);
        Assert.Equal(1.0 / n, logs.Values[0]);
        Assert.Equal(-1.0 / n, logs.Values[1]);
        Assert.Equal(0, logs.Values[2]);
    }

    [Fact]
    public void EqualCountsCancelInALogRatioButStillContributeToItsVariance()
    {
        const long n = 1L << 60;
        const long m = 2 * n / 3 + 1;
        var axis = TableAxis.Create<int>("a", [0, 1, 2, 3]);
        var sample = SamplingPlan.FixedTotal.Apply(CountTable.Create([axis], [m, m, n, n + 1]));
        foreach (var cells in new int[][] { [0, 1, 2, 3], [3, 2, 1, 0], [1, 3, 0, 2] })
        {
            var logs = GskTransform.LogCounts(sample, cells, [n, -n, -n, n]);
            // The value is ±n log(1 + 1/n). All four cells contribute to the variance.
            Assert.Equal(cells[0] == 1 ? -1 : 1, logs.Values[0]);
            Assert.Equal(1, logs.Covariance[0, 0] / (5.0 * n), 1e-12);
        }
    }

    [Fact]
    public void AShareIsScaledBeforeMultiplyingByItsScore()
    {
        var mean = GskTransform.Proportions(Scores(), [0, 1, 2], [1e308, 1e308, 1e308]);
        Assert.Equal(1e308, mean.Values[0]);
        Assert.Equal(0, mean[0].StandardError);

        var axis = TableAxis.Create<int>("a", [0, 1]);
        var sample = SamplingPlan.FixedTotal.Apply(CountTable.Create([axis], [3, 1]));
        var small = GskTransform.Proportions(sample, [0], [double.Epsilon]);
        Assert.Equal(double.Epsilon, small.Values[0]);
    }

    [Fact]
    public void OnlyTheSelectedProfilesNeedStorageForTheirFixedTotals()
    {
        var profile = TableAxis.Create<int>("profile", [.. Enumerable.Range(0, 10_000)]);
        var item = TableAxis.Create<int>("item", [1, 2]);
        var table = CountTable.Create([profile, item], [.. Enumerable.Repeat(1L, 20_000)]);
        var sample = SamplingPlan.FixedBy(profile).Apply(table);
        var share = GskTransform.Proportions(sample, [19_999], [1]);
        Near(0.5, share.Values[0]);
        Near(0.125, share.Covariance[0, 0]);
        var bytes = AllocationCounter.Allocated(() => GskTransform.Proportions(sample, [19_999], [1]));
        Assert.True(bytes < sizeof(long) * sample.FixedTotals.Length);
    }

    [Theory]
    [InlineData(SamplingKind.Poisson, 1.0 / 9)]
    [InlineData(SamplingKind.Multinomial, 25.0 / 234)]
    [InlineData(SamplingKind.ProductMultinomial, 46.0 / 495)]
    public void C38ALogCountHasAVarianceThatDependsOnThePlan(SamplingKind kind, double variance)
    {
        var sample = Injuries(kind);

        // The second sum is the log odds ratio, whose weights add to zero in each profile. The third repeats a cell.
        var logs = GskTransform.LogCounts(sample, [1, 0, 4, 5, 1], [1, 0, 0, 0, 0, 1, -1, 1, -1, 0, 3, 0, 0, 0, -2]);
        Near(Math.Log(9), logs.Values[0]);
        Near(variance, logs.Covariance[0, 0]);
        Near(Math.Log(9 * 32 / (46.0 * 19)), logs.Values[1]);
        Near((1.0 / 9) + (1.0 / 46) + (1.0 / 32) + (1.0 / 19), logs.Covariance[1, 1]);
        Near(1.0 / 9, logs.Covariance[0, 1]);
        Near(variance, logs.Covariance[2, 2]);
        Near(variance, logs.Covariance[0, 2]);
    }

    [Fact]
    public void C36ProportionsHaveAMultinomialCovariance()
    {
        var sample = Scores();

        // The shares of levels 1 and 2 in the first group, its mean score, and the mean score of the third group.
        var result = GskTransform.Proportions(sample, [0, 1, 2, 6, 7, 8],
            [1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 2, 3, 0, 0, 0, 0, 0, 0, 1, 2, 3]);
        Near(14.0 / 26, result.Values[0]);
        Near(41.0 / 26, result.Values[2]);
        Near(70.0 / 27, result.Values[3]);
        Near(21.0 / 2197, result.Covariance[0, 0]);
        Near(-63.0 / 8788, result.Covariance[0, 1]);
        Near(321.0 / 17576, result.Covariance[2, 2]);
        Near(176.0 / 19683, result.Covariance[3, 3]);
        Assert.Equal(0, result.Covariance[2, 3]);

        // The shares of one group add to one, so their sum has no variance.
        var sum = GskTransform.Proportions(sample, [0, 1, 2], [1, 1, 1])[0];
        Near(1, sum.Estimate);
        Assert.Equal(0, sum.StandardError);
    }

    [Fact]
    public void DeltaAgreesOnBothScales()
    {
        // The log of the ratio of two shares, 9/55 and 29/63.
        var sample = Injuries(SamplingKind.ProductMultinomial);
        var value = Math.Log(9.0 / 55 / (29.0 / 63));
        var logs = GskTransform.Delta(sample, [1, 3], [value], [1, -1], MeanScale.Log);
        var counts = GskTransform.Delta(sample, [1, 3], [value], [1.0 / 9, -1.0 / 29]);
        Near(-1.0342697114911929, logs.Values[0]);
        Near(3736.0 / 33495, logs.Covariance[0, 0]);
        Near(3736.0 / 33495, counts.Covariance[0, 0]);

        // With one total for the whole table, the two shares are not independent samples but the variance has the same form.
        var one = GskTransform.Delta(Injuries(SamplingKind.Multinomial), [0, 1], [0], [-1.0 / 46, 1.0 / 9]);
        Near((1.0 / 46) + (1.0 / 9), one.Covariance[0, 0]);
    }

    [Fact]
    public void ACellThatHoldsNearlyAllOfALargeTotalKeepsItsVariance()
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var sample = SamplingPlan.FixedTotal.Apply(CountTable.Create([a], [1, 2_000_000_000]));

        // The variance is 1/n − 1/N = 1/(n N), where the two fractions agree to nine digits.
        var variance = GskTransform.LogCounts(sample, [1], [1]).Covariance[0, 0];
        Assert.Equal(1, variance / 2.49999999875e-19, 1e-12);
        var both = GskTransform.LogCounts(sample, [0, 1], [0, 1]).Covariance[0, 0];
        Assert.Equal(1, both / 2.49999999875e-19, 1e-12);
    }

    [Theory]
    [InlineData(1L << 53, 1, 1.2325951644078308e-32)]
    [InlineData(1L << 60, 3, 2.256949153578792e-36)]
    public void ATotalAboveTheIntegersOfADoubleKeepsEveryObservation(long most, long rest, double variance)
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var sample = SamplingPlan.FixedTotal.Apply(CountTable.Create([a], [most, rest]));
        Assert.Equal(1, GskTransform.LogCounts(sample, [0], [1]).Covariance[0, 0] / variance, 1e-12);
        Assert.Equal(1, GskTransform.LogCounts(sample, [0, 1], [1, 0]).Covariance[0, 0] / variance, 1e-12);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1e10)]
    [InlineData(-1e10)]
    [InlineData(1e12)]
    public void ANumberAddedToEveryScoreDoesNotChangeTheVariance(double number)
    {
        var a = TableAxis.Create<int>("a", [0, 1, 2]);
        var sample = SamplingPlan.FixedTotal.Apply(CountTable.Create([a], [14, 9, 3]));
        double[] scores = [number + 1, number + 2, number + 3];
        var mean = GskTransform.Proportions(sample, [0, 1, 2], scores);
        Near(number + (41.0 / 26), mean.Values[0]);
        Near(321.0 / 17576, mean.Covariance[0, 0]);
        Assert.Equal(1, CategoricalWls.Fit(mean, new DesignMatrixBuilder(1).Intercept().Build()).GetFitOrThrow().Rank);

        // The derivative of the mean score by a count is the score over the total.
        var slopes = GskTransform.Delta(sample, [0, 1, 2], mean.Values, [.. scores.Select(score => score / 26)]);
        Assert.Equal(1, slopes.Covariance[0, 0] / (321.0 / 17576), number == 0 ? 1e-12 : 1e-3);

        // A score of zero for the cell that is left out is part of the function.
        if (number == 1e10)
        {
            var some = GskTransform.Proportions(sample, [0, 1], [1e10, 1e10 + 1]);
            Near(3.9258079201979974e17, some.Covariance[0, 0]);
        }
    }

    [Fact]
    public void AConstantScoreHasNoVariance()
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var sample = SamplingPlan.FixedTotal.Apply(CountTable.Create([a], [47, 53]));
        foreach (var score in new[] { 0.1, 1e10, -1e10 })
            Assert.Equal(0, GskTransform.Proportions(sample, [0, 1], [score, score])[0].StandardError);

        // Here the two scores of 0.3 differ by rounding.
        Assert.NotEqual(0.3, 0.1 + 0.2);
        Assert.Equal(0, GskTransform.Proportions(sample, [0, 1, 1], [0.3, 0.1, 0.2])[0].StandardError);

        // The sum of 10,000 equal products ends about 1e-13 of itself away from the exact one.
        var many = TableAxis.Create("many", [.. Enumerable.Range(0, 10_000)]);
        var wide = SamplingPlan.FixedTotal.Apply(CountTable.Create([many], [.. Enumerable.Repeat(1L, 10_000)]));
        var mean = GskTransform.Proportions(wide, [.. Enumerable.Range(0, 10_000)], [.. Enumerable.Repeat(0.1, 10_000)])[0];
        Assert.Equal(0, mean.StandardError);

        // The log of the total has the derivatives n / N by the logs of the counts.
        var total = GskTransform.Delta(sample, [0, 1], [Math.Log(100)], [0.47, 0.53], MeanScale.Log);
        Assert.Equal(0, total[0].StandardError);
    }

    [Fact]
    public void AConstantScoreInOneTotalDoesNotHideTheOther()
    {
        // The first row adds a constant, and the second one the share of its last cell.
        var row = TableAxis.Create<int>("row", [0, 1]);
        var item = TableAxis.Create<int>("item", [0, 1]);
        var table = CountTable.Create([row, item], [50, 50, 10_000_000, 10_000_000]);
        var sample = SamplingPlan.FixedBy(row).Apply(table);
        var sum = GskTransform.Proportions(sample, [0, 1, 2, 3], [1e12, 1e12, 0, 1]);
        Assert.Equal(1, sum.Covariance[0, 0] / 1.25e-8, 1e-12);

        // One observation in a million has another score. The variance is p (1 − p) / N.
        var rare = GskTransform.Proportions(SamplingPlan.FixedTotal.Apply(CountTable.Create([item], [999_999, 1])), [0, 1],
            [1e12, 1e12 + 1]);
        Assert.Equal(1, rare.Covariance[0, 0] / 9.99999e-13, 1e-12);
    }

    [Fact]
    public void AVarianceOutsideTheRangeIsNotZero()
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var sample = SamplingPlan.FixedTotal.Apply(CountTable.Create([a], [10, 10]));
        Assert.Throws<OverflowException>(() => GskTransform.Delta(sample, [0], [1], [1e308]));
        Assert.Throws<OverflowException>(() => GskTransform.Delta(sample, [0], [1], [1e160]));
    }

    [Fact]
    public void AZeroCountHasAProportionButNoLog()
    {
        var sample = Scores();
        var share = GskTransform.Proportions(sample, [6], [1])[0];
        Assert.Equal((0, 0), (share.Estimate, share.StandardError));
        Refuse("cells", "Cell 6 has a count of zero, so it has no log.", () => GskTransform.LogCounts(sample, [7, 6], [1, -1]));
        Refuse("cells", "Cell 6 has a count of zero, so it has no log.",
            () => GskTransform.Delta(sample, [6], [0], [1], MeanScale.Log));
    }

    [Fact]
    public void AnImpossibleCellHasNoShareAndAnEmptyProfileHasNone()
    {
        var a = TableAxis.Create<int>("a", [0, 1, 2]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var table = CountTable.Create([a, b], [3, 5, 4, 0, 0, 0], CellMask.Create([true, true, true, false, true, true]));
        var sample = SamplingPlan.FixedBy(a).Apply(table);
        Assert.Equal(0, GskTransform.Proportions(sample, [3], [1])[0].Estimate);
        Refuse("cells", "Cell 4 belongs to a total of zero", () => GskTransform.Proportions(sample, [0, 4], [1, 1]));
    }

    [Fact]
    public void ArgumentsAreChecked()
    {
        var sample = Injuries(SamplingKind.Multinomial);
        var poisson = Injuries(SamplingKind.Poisson);
        Assert.Throws<ArgumentNullException>("sample", () => GskTransform.LogCounts(null!, [0], [1]));
        Assert.Throws<ArgumentNullException>("sample", () => GskTransform.Proportions(null!, [0], [1]));
        Assert.Throws<ArgumentNullException>("sample", () => GskTransform.Delta(null!, [0], [1], [1]));
        Assert.Throws<ArgumentOutOfRangeException>("cells", () => GskTransform.LogCounts(sample, [8], [1]));
        Assert.Throws<ArgumentOutOfRangeException>("cells", () => GskTransform.Proportions(sample, [-1], [1]));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => GskTransform.Delta(sample, [0], [1], [1], (MeanScale)2));
        Refuse("sample", "A Poisson plan fixes no total", () => GskTransform.Proportions(poisson, [0], [1]));
        Refuse("cells", "Expected at least one position.", () => GskTransform.LogCounts(sample, [], []));
        Refuse("weights", "Expected 2 weights for each sum.", () => GskTransform.LogCounts(sample, [0, 1], [1, 2, 3]));
        Refuse("weights", "Expected 1 weights for each sum.", () => GskTransform.Proportions(sample, [0], []));
        Refuse("weights", "Expected only finite numbers.", () => GskTransform.Proportions(sample, [0], [double.NaN]));
        Refuse("values", "Expected at least one value.", () => GskTransform.Delta(sample, [0], [], []));
        Refuse("values", "Expected only finite numbers.", () => GskTransform.Delta(sample, [0], [double.NaN], [1]));
        Refuse("derivatives", "Expected 1 derivatives for each value.", () => GskTransform.Delta(sample, [0], [1], [1, 2]));
        Refuse("derivatives", "Expected only finite numbers.",
            () => GskTransform.Delta(sample, [0], [1], [double.PositiveInfinity]));
    }

    internal static TableSample Injuries(SamplingKind kind)
    {
        var (table, a, b, _) = TableComparisonTests.Injuries();
        return Plan(kind, a, b).Apply(table);
    }

    internal static SamplingPlan Plan(SamplingKind kind, params TableAxis[] axes) => kind switch
    {
        SamplingKind.Poisson => SamplingPlan.Poisson,
        SamplingKind.Multinomial => SamplingPlan.FixedTotal,
        _ => SamplingPlan.FixedBy(axes)
    };

    // Three groups rated on three levels. Nobody in the third group has the lowest level.
    internal static TableSample Scores()
    {
        var group = TableAxis.Create<int>("group", [0, 1, 2]);
        var score = TableAxis.Create<int>("score", [1, 2, 3]);
        return SamplingPlan.FixedBy(group).Apply(CountTable.Create([group, score], [14, 9, 3, 8, 12, 7, 0, 11, 16]));
    }

    internal static void Refuse(string parameter, string message, Action action) =>
        Assert.StartsWith(message, Assert.Throws<ArgumentException>(parameter, action).Message, StringComparison.Ordinal);
}
