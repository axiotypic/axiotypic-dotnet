// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class WeightedMetricsTests
{
    private static readonly Dictionary<string, (RegressionMetric Plain, WeightedRegressionMetric Weighted)> s_metrics = new()
    {
        ["mean absolute error"] = (Metrics.MeanAbsoluteError, Metrics.MeanAbsoluteError),
        ["median absolute error"] = (Metrics.MedianAbsoluteError, Metrics.MedianAbsoluteError),
        ["root mean squared error"] = (Metrics.RootMeanSquaredError, Metrics.RootMeanSquaredError),
        ["R squared"] = (Metrics.RSquared, Metrics.RSquared),
        ["ROC area"] = (Metrics.AreaUnderRocCurve, Metrics.AreaUnderRocCurve),
        ["average precision"] = (Metrics.AveragePrecision, Metrics.AveragePrecision),
        ["log loss"] = (Metrics.LogLoss, Metrics.LogLoss),
        ["Brier score"] = (Metrics.BrierScore, Metrics.BrierScore),
    };

    public static TheoryData<string> Names => [.. s_metrics.Keys];

    [Fact]
    public void FourRowsGiveTheValuesFoundByHand()
    {
        double[] labels = [0, 0, 1, 1];
        double[] scores = [0.1, 0.4, 0.35, 0.8];
        double[] weights = [1, 2, 1, 1];

        // The pairs have weights 1, 1, 2 and 2, and one with weight 2 is in the wrong order. The precisions of the
        // positive rows are 1 and 2 / 4.
        Assert.Equal(2.0 / 3, Metrics.AreaUnderRocCurve(labels, scores, weights), 1e-15);
        Assert.Equal(0.75, Metrics.AveragePrecision(labels, scores, weights), 1e-15);
        Assert.Equal(-Math.Log(0.9 * 0.6 * 0.6 * 0.35 * 0.8) / 5, Metrics.LogLoss(labels, scores, weights), 1e-15);
        Assert.Equal(0.479995, Metrics.LogLoss(labels, scores, weights), 5e-7);
        Assert.Equal(0.1585, Metrics.BrierScore(labels, scores, weights), 1e-15);

        // The errors are 1, 2 and 6, and the targets 0, 2 and 6 have a weighted mean of 3.
        double[] targets = [0, 2, 6];
        double[] predictions = [1, 0, 0];
        double[] counts = [1, 1.5, 1.5];
        Assert.Equal(13.0 / 4, Metrics.MeanAbsoluteError(targets, predictions, counts), 1e-15);
        Assert.Equal(2, Metrics.MedianAbsoluteError(targets, predictions, counts));
        Assert.Equal(Math.Sqrt(61.0 / 4), Metrics.RootMeanSquaredError(targets, predictions, counts), 1e-15);
        Assert.Equal(1 - 61.0 / 24, Metrics.RSquared(targets, predictions, counts), 1e-15);
    }

    [Fact]
    public void ScoresAgreeWithExactValuesAndScikitLearn()
    {
        var reference = ReferenceFile.Load("weights.json");
        var (targets, predictions, weights) = (Values("targets"), Values("predictions"), Values("weights"));
        var (labels, scores) = (Values("labels"), Values("scores"));
        var numbers = reference.GetProperty("number_scores");
        var yesOrNo = reference.GetProperty("label_scores");
        Assert.Equal(numbers.GetProperty("mean_absolute_error").GetDouble(),
            Metrics.MeanAbsoluteError(targets, predictions, weights), 1e-14);
        Assert.Equal(numbers.GetProperty("root_mean_squared_error").GetDouble(),
            Metrics.RootMeanSquaredError(targets, predictions, weights), 1e-14);
        Assert.Equal(numbers.GetProperty("r_squared").GetDouble(), Metrics.RSquared(targets, predictions, weights), 1e-14);
        Assert.Equal(yesOrNo.GetProperty("roc_area").GetDouble(), Metrics.AreaUnderRocCurve(labels, scores, weights), 1e-14);
        Assert.Equal(yesOrNo.GetProperty("average_precision").GetDouble(), Metrics.AveragePrecision(labels, scores, weights), 1e-14);
        Assert.Equal(yesOrNo.GetProperty("log_loss").GetDouble(), Metrics.LogLoss(labels, scores, weights), 1e-14);
        Assert.Equal(yesOrNo.GetProperty("brier").GetDouble(), Metrics.BrierScore(labels, scores, weights), 1e-14);

        double[] Values(string name) => ReferenceFile.Doubles(reference.GetProperty(name));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void AWeightActsAsThatManyCopiesOfTheRow(string name)
    {
        var (plain, weighted) = s_metrics[name];
        for (ulong seed = 1; seed <= 50; seed++)
        {
            var (labels, scores, weights) = Example(seed);
            var copies = Copies(weights);
            var expected = plain(Take(labels, copies), Take(scores, copies));
            Assert.Equal(expected, weighted(labels, scores, weights), 1e-14);

            // A power of two changes the size of every weight and nothing else.
            foreach (var exponent in (int[])[-1000, 1000])
            {
                double[] scaled = [.. weights.Select(weight => Math.ScaleB(weight, exponent))];
                Assert.Equal(weighted(labels, scores, weights), weighted(labels, scores, scaled));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void TheOrderOfTheRowsChangesNothing(string name)
    {
        var weighted = s_metrics[name].Weighted;
        var (labels, scores, _) = Example(3);
        var random = new Philox(4);
        double[] weights = [.. labels.Select(_ => random.NextDouble())];
        var expected = weighted(labels, scores, weights);
        for (var round = 0; round < 20; round++)
        {
            int[] order = [.. Enumerable.Range(0, labels.Length).OrderBy(_ => random.NextDouble())];
            Assert.Equal(expected, weighted(Take(labels, order), Take(scores, order), Take(weights, order)));
        }
    }

    [Fact]
    public void TheOrderOfEqualScoresCannotChangeARoundedTotal()
    {
        // A compensated sum of these weights is 1 in this order, and the next double in the opposite one.
        var tiny = Math.ScaleB(1, -107);
        double[] weights = [1, Math.ScaleB(1, -53), tiny, tiny, tiny, tiny];
        double[] ones = [1, 1, 1, 1, 1, 1];
        var expected = Metrics.Rank(ones, ones, weights).TotalWeight;
        Array.Reverse(weights);
        Assert.Equal(expected, Metrics.Rank(ones, ones, weights).TotalWeight);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void ARowWithWeightZeroChangesNothing(string name)
    {
        var weighted = s_metrics[name].Weighted;
        double[] labels = [0, 0, 1, 1, 1];
        double[] scores = [0.1, 0.4, 0.35, 0.8, 0.5];
        double[] weights = [1.5, 2, 0.25, 1, 3];
        var expected = weighted(labels, scores, weights);

        // The added row has the worst possible prediction. Its log loss is infinite.
        Assert.Equal(expected, weighted([1, .. labels, 0], [0, .. scores, 1], [0, .. weights, -0.0]));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void WeightsOfOneGiveTheBitsOfTheScoreWithoutWeights(string name)
    {
        var (plain, weighted) = s_metrics[name];
        var (labels, scores, _) = Example(5);
        double[] ones = [.. labels.Select(_ => 1.0)];
        Assert.Equal(plain(labels, scores), weighted(labels, scores, ones));
        Assert.Equal(plain(labels.AsSpan(1), scores.AsSpan(1)), weighted(labels, scores, [0, .. ones.AsSpan(1)]));

        // Any other size can only change the rounding.
        foreach (var weight in (double[])[0.1, 3, 1e-300])
        {
            Assert.Equal(plain(labels, scores), weighted(labels, scores, [.. ones.Select(_ => weight)]), 1e-15);
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void WeightsThatAreNotValidFail(string name)
    {
        var weighted = s_metrics[name].Weighted;
        double[] labels = [0, 1, 1];
        double[] scores = [0.25, 0.5, 0.75];
        foreach (var weight in (double[])[-1, -double.Epsilon, double.NaN, double.PositiveInfinity])
        {
            CheckError([1, weight, 0], "The weight at row 1 must be finite and not negative.");
        }

        CheckError([0, 0, 0], "At least one weight must be above 0.");
        CheckError([1, 1], "Supply one weight for each row.");
        CheckError([], "Supply one weight for each row.");

        // A row with weight 0 must still be valid.
        _ = Assert.Throws<ArgumentException>(() => weighted([0, double.NaN, 1], scores, [1, 0, 1]));
        _ = Assert.Throws<ArgumentException>(() => weighted(labels, [0.25, double.NaN, 0.75], [1, 0, 1]));
        _ = Assert.Throws<ArgumentException>(() => weighted([], [], []));

        void CheckError(double[] weights, string message)
        {
            var error = Assert.Throws<ArgumentException>(nameof(weights), () => weighted(labels, scores, weights));
            Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheMedianAveragesTwoErrorsOnlyAtExactlyHalfOfTheWeight()
    {
        double[] zeros = new double[4];
        double[] errors = [4, -1, 3, -2];
        Assert.Equal(2.5, Metrics.MedianAbsoluteError(zeros, errors, [1, 1, 3, 3]));
        Assert.Equal(3, Metrics.MedianAbsoluteError(zeros, errors, [1, 1, 3, 2.5]));
        Assert.Equal(2, Metrics.MedianAbsoluteError(zeros, errors, [1, 1, 3, 3.5]));

        // The doubles 0.1 and 0.2 add up to slightly more than 0.3 does, although their rounded sum hides by how much.
        Assert.Equal(2, Metrics.MedianAbsoluteError(zeros, [1, 2, 3, 3], [0.1, 0.2, 0.3, 0]));

        // One heavy row decides, wherever it is.
        Assert.Equal(1, Metrics.MedianAbsoluteError(zeros, errors, [1, 9, 1, 1]));
        Assert.Equal(4, Metrics.MedianAbsoluteError(zeros, errors, [9, 1, 1, 1]));
        Assert.Equal(1, Metrics.MedianAbsoluteError([0], [1], [2]));

        // Rounded sums cannot order weights this different.
        Assert.Equal(1, Metrics.MedianAbsoluteError([0, 0, 0], [1, 2, 3], [1, 1 - Math.ScaleB(1, -53), double.Epsilon]));
        Assert.Equal(1.5, Metrics.MedianAbsoluteError([0, 0, 0], [1, 2, 3], [1, 1 - Math.ScaleB(1, -53), Math.ScaleB(1, -53)]));
    }

    [Fact]
    public void ExtremeValuesStayInRange()
    {
        const double max = double.MaxValue;
        double[] weights = [1, 3];
        Assert.Equal(max, Metrics.MeanAbsoluteError([max, 0], [0, max], weights));
        Assert.Equal(max, Metrics.RootMeanSquaredError([max, 0], [0, max], weights));
        Assert.Equal(max, Metrics.MedianAbsoluteError([max, 0], [0, max], weights));
        Assert.Equal(max / 2, Metrics.MeanAbsoluteError([max, 0], [-max, 0], weights));
        Assert.Equal(max, Metrics.RootMeanSquaredError([max, 0], [-max, 0], weights));
        Assert.Equal(0, Metrics.MedianAbsoluteError([max, 0], [-max, 0], weights));
        Assert.Equal(double.PositiveInfinity, Metrics.MeanAbsoluteError([max, 0], [-max, max], weights));
        Assert.Equal(-3, Metrics.RSquared([max, -max], [-max, max], [1, 1 + double.Epsilon]));
        Assert.Equal(-3, Metrics.RSquared([max, -max, max, -max], [-max, max, -max, max], [1, 2, 2, 1]), 1e-14);

        const double tiny = double.Epsilon;
        Assert.Equal(2 * tiny, Metrics.MeanAbsoluteError([8 * tiny, 0], [0, 0], weights));
        Assert.Equal(4 * tiny, Metrics.RootMeanSquaredError([8 * tiny, 0], [0, 0], weights));
        Assert.Equal(-3, Metrics.RSquared([0, tiny], [tiny, tiny], [3, 1]), 1e-14);
        Assert.Equal(-3, Metrics.RSquared([0, tiny], [tiny, tiny], [3 * tiny, tiny]), 1e-14);
        Assert.Equal(0.25, Metrics.BrierScore([0, 1], [0.5, 1], [tiny, 0]));
        Assert.Equal(0.75, Metrics.AreaUnderRocCurve([0, 1, 1], [2, 2, 3], [tiny, tiny, tiny]));

        // The square of the smaller error, and the product with the smaller weight, are below the smallest double.
        Assert.Equal(1e-200, Metrics.RootMeanSquaredError([1e-200, 1], [0, 1], [1, 1e-30]), 1e-214);
        Assert.Equal(Math.Sqrt(2) * 1e-200, Metrics.RootMeanSquaredError([1e-200, 1], [0, 0], [1e300, 1e-100]), 1e-214);

        // Beside the large error, the square of the small one is a subnormal number with only three digits.
        Assert.Equal(1e-160 * Math.Sqrt(1 + tiny / 1e-160 / 1e-160),
            Metrics.RootMeanSquaredError([1e-160, 1], [0, 0], [1, tiny]), 1e-174);
        Assert.Equal(0, Metrics.RootMeanSquaredError([1, 2], [1, 2], weights));
        Assert.Equal(1, Metrics.RSquared([1, 2], [1, 2], weights));
    }

    [Fact]
    public void AClassWithVeryLittleWeightStillHasItsOwnRecall()
    {
        // One of two positives outranks the negative. The other ties it. The positive weights sum to 2e-100.
        var ranking = Metrics.Rank([1, 0, 1], [3, 2, 2], [1e-100, 1e300, 1e-100]);
        Assert.Equal(2e-100, ranking.PositiveWeight);
        Assert.Equal(0.75, ranking.AreaUnderRocCurve);
        Assert.Equal(0.5, ranking.AveragePrecision);
        Assert.Equal([new RocPoint(double.PositiveInfinity, 0, 0), new RocPoint(3, 0, 0.5), new RocPoint(2, 1, 1)],
            ranking.GetRocCurve());
        Assert.Equal([new PrecisionRecallPoint(3, 1, 0.5), new PrecisionRecallPoint(2, 0, 1)],
            ranking.GetPrecisionRecallCurve());

        var reversed = Metrics.Rank([0, 1, 0], [3, 2, 2], [1e-100, 1e300, 1e-100]);
        Assert.Equal(0.25, reversed.AreaUnderRocCurve);
        Assert.Equal(1, reversed.AveragePrecision);
        Assert.Equal(new RocPoint(3, 0.5, 0), reversed.GetRocCurve()[1]);

        // The precision is representable even though multiplying it by the scaled positive weight gives zero.
        var tied = Metrics.Rank([1, 0], [2, 2], [1e-200, 1]);
        Assert.Equal(1e-200, tied.AveragePrecision);
        Assert.Equal(tied.AveragePrecision, tied.GetPrecisionRecallCurve()[0].Precision);
    }

    [Fact]
    public void RankedSharesRetainLightRowsEvenWhenTheirWeightsWouldRoundToZero()
    {
        var ranking = Metrics.Rank([1, 0, 1], [3, 2, 2], [1e-100, 1e300, 1e-100]);
        var first = ranking.Top(1);
        Assert.Equal(1e-100, first.Weight);
        Assert.Equal(1, first.Precision);
        Assert.Equal(0.5, first.Recall);
        Assert.Equal(first, ranking.TopWeight(1e-100));
        Assert.Equal(0.75, ranking.Top(2).Recall);
        Assert.Equal(0.75, ranking.TopShare(0.5).Recall);
        Assert.Equal(1, ranking.TopShare(1).Recall);
        var groups = ranking.Divide(2);
        Assert.Equal(0.75, groups[0].Recall);
        Assert.Equal(0.25, groups[1].Recall);
    }

    [Fact]
    public void AShareAtATieBoundaryStillSelectsTheSameRowsWithAnExtremeWeight()
    {
        // Adding the smallest positive double to the last tie cannot change any rounded rate.
        var usual = Metrics.Rank([1, 0, 1], [3, 2, 1], [1, 4, 5]);
        var extreme = Metrics.Rank([1, 0, 1, 1], [3, 2, 1, 1], [1, 4, 5, double.Epsilon]);
        Assert.Equal(usual.TopShare(0.1), extreme.TopShare(0.1));
        Assert.Equal(usual.TopWeight(Math.BitDecrement(5)), extreme.TopWeight(Math.BitDecrement(5)));
        Assert.Equal(usual.Divide(2)[0], extreme.Divide(2)[0]);
        Assert.Equal(usual.Top(2), extreme.Top(2));
        Assert.Equal(usual.AreaUnderRocCurve, extreme.AreaUnderRocCurve);
        Assert.Equal(usual.AveragePrecision, extreme.AveragePrecision, 1e-15);
        Assert.Throws<ArgumentOutOfRangeException>("weight", () => extreme.TopWeight(11));
    }

    [Fact]
    public void OnlyAnAbsentClassHasAnUndefinedRateAtExtremeWeights()
    {
        var positive = Metrics.Rank([1, 1], [1, 2], [double.MaxValue, double.Epsilon]);
        Assert.True(double.IsNaN(positive.AreaUnderRocCurve));
        Assert.Equal(1, positive.AveragePrecision);
        Assert.All(positive.GetRocCurve(), point => Assert.True(double.IsNaN(point.FalsePositiveRate)));
        Assert.All(positive.GetPrecisionRecallCurve(), point => Assert.Equal(1, point.Precision));

        var negative = Metrics.Rank([0, 0], [1, 2], [double.MaxValue, double.Epsilon]);
        Assert.True(double.IsNaN(negative.AreaUnderRocCurve));
        Assert.True(double.IsNaN(negative.AveragePrecision));
        Assert.All(negative.GetRocCurve(), point => Assert.True(double.IsNaN(point.TruePositiveRate)));
        Assert.All(negative.GetPrecisionRecallCurve(), point => Assert.Equal(0, point.Precision));
    }

    [Fact]
    public void TheLogLossOfPerfectPredictionsIsPositiveZero()
    {
        // Assert.Equal would accept -0, which a report prints with its sign.
        Assert.False(double.IsNegative(Metrics.LogLoss([1, 1], [1, 1])));
        Assert.False(double.IsNegative(Metrics.LogLoss([1, 1], [1, 1], [1, 2])));
        Assert.False(double.IsNegative(Metrics.LogLoss([0, 0], [0, 0], [1, 2])));
        Assert.False(double.IsNegative(Metrics.LogLoss([0, 0], [-0.0, -0.0], [1, 2])));
    }

    [Fact]
    public void ScoresThatNeedBothKindsOfRowAreNaNWithoutThem()
    {
        // Only a row with weight 0 has another label or another target.
        Assert.Equal(double.NaN, Metrics.AreaUnderRocCurve([0, 1, 1], [0.1, 0.2, 0.3], [0, 1, 2]));
        Assert.Equal(1, Metrics.AveragePrecision([0, 1, 1], [0.1, 0.2, 0.3], [0, 1, 2]));
        Assert.Equal(double.NaN, Metrics.AveragePrecision([0, 0, 1], [0.1, 0.2, 0.3], [2, 1, 0]));
        Assert.Equal(double.NaN, Metrics.RSquared([1, 3, 3], [1, 3, 3], [0, 1, 2]));
        Assert.Equal(double.PositiveInfinity, Metrics.LogLoss([1, 1], [0, 1], [1e-300, 1]));
    }

    [Fact]
    public void ARankingOfWeightedRowsActsAsOneOfCopies()
    {
        for (ulong seed = 1; seed <= 50; seed++)
        {
            var (labels, scores, weights) = Example(seed);
            var copies = Copies(weights);
            var expected = Metrics.Rank(Take(labels, copies), Take(scores, copies));
            var actual = Metrics.Rank(labels, scores, weights);
            Assert.Equal(weights.Count(weight => weight > 0), actual.RowCount);
            Assert.Equal(weights.Where((weight, row) => weight > 0 && labels[row] == 1).Count(), actual.PositiveCount);
            Assert.Equal(expected.RowCount, expected.TotalWeight);
            Assert.Equal(expected.PositiveCount, expected.PositiveWeight);
            Assert.Equal(expected.TotalWeight, actual.TotalWeight);
            Assert.Equal(expected.PositiveWeight, actual.PositiveWeight);
            Assert.Equal(expected.AreaUnderRocCurve, actual.AreaUnderRocCurve, 1e-14);
            Assert.Equal(expected.AveragePrecision, actual.AveragePrecision, 1e-14);
            Assert.Equal(expected.GetRocCurve(), actual.GetRocCurve());
            Assert.Equal(expected.GetPrecisionRecallCurve(), actual.GetPrecisionRecallCurve());
            for (var count = 1; count <= expected.RowCount; count++)
            {
                Assert.Equal(expected.Top(count), expected.TopWeight(count));
                Check(expected.Top(count), actual.TopWeight(count));
                Check(expected.Top(count), actual.TopShare((double)count / expected.RowCount));
            }

            for (var groups = 1; groups <= actual.RowCount; groups++)
            {
                if (expected.RowCount % groups == 0)
                {
                    Assert.All(expected.Divide(groups).Zip(actual.Divide(groups)), pair => Check(pair.First, pair.Second));
                }
            }

            _ = Assert.Throws<ArgumentOutOfRangeException>("weight", () => actual.TopWeight(expected.RowCount + 1));
            _ = Assert.Throws<ArgumentOutOfRangeException>("count", () => actual.Top(actual.RowCount + 1));
            _ = Assert.Throws<ArgumentOutOfRangeException>("count", () => actual.Top(0));
            _ = Assert.Throws<ArgumentOutOfRangeException>("groups", () => actual.Divide(actual.RowCount + 1));
        }

        static void Check(RankedRows expected, RankedRows actual)
        {
            Assert.Equal(expected.Count, expected.Weight);
            Assert.Equal((expected.HighestScore, expected.LowestScore), (actual.HighestScore, actual.LowestScore));
            Assert.Equal(expected.Weight, actual.Weight, 1e-13);
            Assert.Equal(expected.MeanScore, actual.MeanScore, 1e-14);
            Assert.Equal(expected.Positives, actual.Positives, 1e-13);
            Assert.Equal(expected.Precision, actual.Precision, 1e-13);
            Assert.Equal(expected.Recall, actual.Recall, 1e-13);
        }
    }

    [Fact]
    public void TopCountsRowsWhateverTheirWeights()
    {
        // Three rows of weight 50, 30 and 40 come first, and only the second is negative.
        double[] labels = [1, 0, 1, 1, 0];
        double[] scores = [0.9, 0.8, 0.7, 0.6, 0.5];
        double[] weights = [50, 30, 40, 1, 4];
        var ranking = Metrics.Rank(labels, scores, weights);
        AssertClose(new RankedRows(3, 0.9, 0.7, (45 + 24 + 28) / 120.0, 90, 0.75, 90.0 / 91, 0) { Weight = 120 }, ranking.Top(3));
        AssertClose(new RankedRows(3, 0.9, 0.7, 0.83, 70, 0.7, 70.0 / 91, 1) { Weight = 100 }, ranking.TopWeight(100));
        AssertClose(ranking.TopWeight(125), ranking.Top(5));
        AssertClose(ranking.TopWeight(50), ranking.Top(1));
        foreach (var count in (int[])[0, 6, -1])
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>("count", () => ranking.Top(count));
            Assert.Contains("between 1 and the number of rows, 5.", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TopAveragesOverEveryOrderOfEqualScores()
    {
        // The four rows in the middle have equal scores but different weights.
        double[] labels = [1, 1, 0, 0, 1, 0];
        double[] scores = [0.9, 0.5, 0.5, 0.5, 0.5, 0.1];
        double[] weights = [2, 1, 3, 0.5, 6, 1];
        var ranking = Metrics.Rank(labels, scores, weights);
        for (var count = 1; count <= 6; count++)
        {
            var (weight, positives, orders) = (0.0, 0.0, 0);
            for (var order = 0; order < 256; order++)
            {
                int[] middle = [1 + order % 4, 1 + order / 4 % 4, 1 + order / 16 % 4, 1 + order / 64];
                if (middle.Distinct().Count() == 4)
                {
                    int[] selected = [.. ((int[])[0, .. middle, 5]).Take(count)];
                    weight += selected.Sum(row => weights[row]);
                    positives += selected.Sum(row => weights[row] * labels[row]);
                    orders++;
                }
            }

            Assert.Equal(24, orders);
            var top = ranking.Top(count);
            Assert.Equal(count, top.Count);
            Assert.Equal(weight / orders, top.Weight, 1e-14);
            Assert.Equal(positives / orders, top.Positives, 1e-14);
            Assert.Equal(positives / weight, top.Precision, 1e-14);
            Assert.Equal(positives / orders / 9, top.Recall, 1e-14);
            Assert.Equal(count is > 1 and < 5 ? 4 : 0, top.TiedRows);
        }
    }

    [Fact]
    public void TopFindsLightRowsBetweenHeavyOnes()
    {
        // One unit does not change a sum of 10^20, so a cut at a weight could not find the end of the light rows.
        var ranking = Metrics.Rank([0, 1, 1, 0, 0], [5, 4, 4, 4, 1], [1e20, 1, 1, 1, 1e20]);
        Assert.Equal((2, 4.0, 3, 2.0 / 3), (ranking.Top(2).Count, ranking.Top(2).LowestScore, ranking.Top(2).TiedRows,
            ranking.Top(2).Positives));
        Assert.Equal((4, 4.0, 0, 2.0), (ranking.Top(4).Count, ranking.Top(4).LowestScore, ranking.Top(4).TiedRows,
            ranking.Top(4).Positives));
        Assert.Equal((1, 5.0), (ranking.Top(1).Count, ranking.Top(1).LowestScore));
    }

    [Fact]
    public void AWeightCanSelectAPartOfARowWithoutWeights()
    {
        double[] labels = [1, 0, 1, 0];
        foreach (var ranking in (ScoreRanking[])[Metrics.Rank(labels, [4, 3, 2, 1]), Metrics.Rank(labels, [4, 3, 2, 1], [1, 1, 1, 1])])
        {
            AssertClose(new RankedRows(3, 4, 2, 3.2, 1.5, 0.6, 0.75, 1) { Weight = 2.5 }, ranking.TopWeight(2.5));
            Assert.Equal(ranking.Top(3), ranking.TopWeight(Math.BitDecrement(3)));
        }
    }

    [Fact]
    public void AWeightOrShareCanBeOfAnySize()
    {
        double[] weights = [0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7];
        double[] scores = [7, 6, 5, 4, 3, 2, 1];
        var ranking = Metrics.Rank([1, 0, 1, 0, 1, 0, 1], scores, weights);
        Assert.Equal(ranking.Top(7), ranking.TopWeight(ranking.TotalWeight));

        // A plain sum of the weights can be slightly above the total.
        Assert.Equal(ranking.Top(7), ranking.TopWeight(ranking.TotalWeight * (1 + 1e-15)));
        foreach (var weight in (double[])[0, -1, ranking.TotalWeight * 1.001, double.NaN, double.PositiveInfinity, double.NegativeInfinity])
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>("weight", () => ranking.TopWeight(weight));
            Assert.Contains($"at most the total weight, {ranking.TotalWeight}.", error.Message, StringComparison.Ordinal);
        }

        // The smallest double would round to no weight at all.
        foreach (var scale in (double[])[1, 1e-300, 1e300])
        {
            var scaled = Metrics.Rank([1, 0], [2, 1], [2 * scale, scale]);
            Assert.Equal((1, 2.0, 1.0, 1), Describe(scaled.TopWeight(double.Epsilon)));
            Assert.Equal((1, 2.0, 1.0, 1), Describe(scaled.TopShare(double.Epsilon)));
            Assert.Equal((2, 1.0, 0.8, 1), Describe(scaled.TopWeight(2.5 * scale)));
        }

        static (int, double, double, int) Describe(RankedRows rows) =>
            (rows.Count, rows.LowestScore, Math.Round(rows.Precision, 14), rows.TiedRows);
    }

    [Fact]
    public void ACutCanTakeAPartOfARow()
    {
        var ranking = Metrics.Rank([1, 0, 0, 1], [0.9, 0.6, 0.6, 0.2], [0.5, 1, 0.5, 2]);
        Assert.Equal((4, 2, 4.0, 2.5), (ranking.RowCount, ranking.PositiveCount, ranking.TotalWeight, ranking.PositiveWeight));

        // The first row is whole, and the two equal scores give half a unit of their one and a half.
        AssertClose(new RankedRows(3, 0.9, 0.6, 0.75, 0.5, 0.5, 0.2, 2) { Weight = 1 }, ranking.TopWeight(1));
        AssertClose(new RankedRows(4, 0.9, 0.2, 1.55 / 3, 1.5, 0.5, 0.6, 1) { Weight = 3 }, ranking.TopWeight(3));
        AssertClose(new RankedRows(3, 0.9, 0.6, 0.675, 0.5, 0.25, 0.2, 0) { Weight = 2 }, ranking.TopShare(0.5));
        AssertClose(new RankedRows(1, 0.9, 0.9, 0.9, 0.2, 1, 0.08, 1) { Weight = 0.2 }, ranking.TopShare(0.05));

        // The last row fills half of the ranking, so it belongs to two groups of four.
        var groups = ranking.Divide(4);
        Assert.Equal([3, 2, 1, 1], groups.Select(group => group.Count));
        Assert.Equal([2, 2, 1, 1], groups.Select(group => group.TiedRows));
        Assert.All(groups, group => Assert.Equal(1, group.Weight, 1e-15));
        Assert.Equal([0.5, 0, 1, 1], groups.Select(group => group.Precision));
    }

    [Fact]
    public void SmallCutsKeepTheirRequestedWeightAndThePrecisionOfTheFirstTie()
    {
        var heavy = Math.ScaleB(1, 1000);
        var ranking = Metrics.Rank([1, 0], [2, 2], [heavy, heavy]);
        var top = ranking.TopWeight(1);
        Assert.Equal(new RankedRows(2, 2, 2, 2, 0.5, 0.5, Math.ScaleB(1, -1001), 2) { Weight = 1 }, top);
        Assert.Equal(top, ranking.TopShare(Math.ScaleB(1, -1001)));

        // The requested weight is 2^-73, even though the share has only one significant bit.
        var tiny = ranking.TopShare(double.Epsilon);
        Assert.Equal(Math.ScaleB(1, -73), tiny.Weight);
        Assert.Equal(Math.ScaleB(1, -74), tiny.Positives);
        Assert.Equal(double.Epsilon, tiny.Recall);

        // Even if the number of positives rounds to zero, precision is the share of the tie.
        var plain = Metrics.Rank([1, 0], [2, 2]).TopWeight(double.Epsilon);
        Assert.Equal(new RankedRows(1, 2, 2, 2, 0, 0.5, 0, 2) { Weight = double.Epsilon }, plain);

        // The product of the cut and a row weight underflows, but the ratio is one half.
        var light = Math.ScaleB(1, -400);
        var cut = Math.ScaleB(1, -800);
        top = Metrics.Rank([1, 0, 0], [2, 2, 1], [light, light, 1]).TopWeight(cut);
        Assert.Equal(new RankedRows(2, 2, 2, 2, cut / 2, 0.5, light / 2, 2) { Weight = cut }, top);
    }

    [Fact]
    public void WeightsCanAddUpToLessThanOne()
    {
        var ranking = Metrics.Rank([1, 0], [2, 1], [0.25, 0.5]);
        Assert.Equal((1, 1.0, 0.25), (ranking.Top(1).Count, ranking.Top(1).Precision, ranking.Top(1).Weight));
        Assert.Equal((2, 0.5, 0.5), (ranking.TopWeight(0.5).Count, ranking.TopWeight(0.5).Precision, ranking.TopWeight(0.5).Weight));
        Assert.Equal(0.375, ranking.TopShare(0.5).Weight);
        Assert.Equal(1.0 / 3, ranking.TopShare(1).Precision, 1e-15);
    }

    [Fact]
    public void OnlyAnUnweightedShareRoundsToWholeRows()
    {
        double[] labels = [1, 0, 0];
        double[] scores = [3, 2, 1];
        var plain = Metrics.Rank(labels, scores);
        Assert.Equal(0.5, plain.TopShare(0.5).Precision);
        Assert.Equal([2, 1], plain.Divide(2).Select(group => group.Weight));

        foreach (var weight in (double[])[1, 2, 0.25])
        {
            var ranking = Metrics.Rank(labels, scores, [weight, weight, weight]);
            var top = ranking.TopShare(0.5);
            Assert.Equal(2.0 / 3, top.Precision);
            Assert.Equal(ranking.TopWeight(1.5 * weight), top);
            Assert.Equal(0.5, ranking.Top(2).Precision);
            var halves = ranking.Divide(2);
            Assert.Equal(top, halves[0]);
            Assert.Equal(0, halves[1].Precision);
            Assert.All(halves, half => Assert.Equal((2, 1, 1.5 * weight), (half.Count, half.TiedRows, half.Weight)));
        }
    }

    [Fact]
    public void UnitWeightsSplitTiesEvenAfterLeavingOutZeroWeights()
    {
        // Ignore the highest score. Both halves take part of the two tied rows, one of which is positive.
        foreach (var weight in (double[])[1, 2])
        {
            var ranking = Metrics.Rank([1, 1, 0, 0], [4, 3, 3, 1], [0, weight, weight, weight]);
            Assert.Equal(3, ranking.RowCount);
            Assert.Equal(1, ranking.Top(1).Count);
            var halves = ranking.Divide(2);
            Assert.Equal(ranking.TopShare(0.5), halves[0]);
            Assert.Equal([2, 3], halves.Select(half => half.Count));
            Assert.Equal([0.5, 1.0 / 6], halves.Select(half => half.Precision));
            Assert.All(halves, half => Assert.Equal((2, 1.5 * weight), (half.TiedRows, half.Weight)));
        }
    }

    [Fact]
    public void RoundingDoesNotDivideARow()
    {
        // The running sums of 0.1 are not exact, and neither are tenths of the total.
        double[] labels = [.. Enumerable.Range(0, 30).Select(row => row % 3 == 0 ? 1.0 : 0)];
        double[] scores = [.. Enumerable.Range(0, 30).Select(row => 30.0 - row)];
        double[] weights = [.. labels.Select(_ => 0.1)];
        var ranking = Metrics.Rank(labels, scores, weights);
        for (var groups = 1; groups <= 30; groups++)
        {
            if (30 % groups == 0)
            {
                Assert.All(ranking.Divide(groups), group => Assert.Equal((30 / groups, 0), (group.Count, group.TiedRows)));
            }
        }

        for (var count = 1; count <= 30; count++)
        {
            Assert.Equal((count, 0), (ranking.TopShare(count / 30.0).Count, ranking.TopShare(count / 30.0).TiedRows));
        }

        Assert.Equal((20, 0), (ranking.TopWeight(2).Count, ranking.TopWeight(2).TiedRows));
    }

    [Fact]
    public void LightRowsBelongToARunBesideHeavyOnes()
    {
        // One unit is too small to change a running sum of 10^20, but the rows still count.
        var ranking = Metrics.Rank([1, 0, 1, 0, 1], [5, 4, 3, 2, 1], [1, 1e20, 1, 1e20, 1]);
        var all = ranking.TopShare(1);
        Assert.Equal((5, 5.0, 1.0, 0), (all.Count, all.HighestScore, all.LowestScore, all.TiedRows));
        Assert.Equal((3, 1), (all.Positives, all.Recall));
        var halves = ranking.Divide(2);
        Assert.Equal([3, 2], halves.Select(group => group.Count));
        Assert.Equal([2, 1], halves.Select(group => group.Positives));
    }

    [Theory]
    [InlineData(1e-11)]
    [InlineData(1e-13)]
    [InlineData(1e-15)]
    [InlineData(1e-17)]
    [InlineData(1e-160)]
    public void EveryRowBelongsToTheWholeRankingHoweverLight(double light)
    {
        // The only positive row is last and has very little of the weight.
        var ranking = Metrics.Rank([0, 1], [2, 1], [1, light]);
        var all = ranking.Top(2);
        Assert.Equal((2, 1.0), (all.Count, all.Recall));
        Assert.Equal(all, ranking.TopShare(1));
        Assert.Equal(all, ranking.TopWeight(ranking.TotalWeight));
        Assert.Equal(all, Assert.Single(ranking.Divide(1)));
    }

    [Theory]
    [InlineData(1e-13)]
    [InlineData(1e-160)]
    public void ACutAmongLightRowsIsMeasuredByTheirOwnWeight(double light)
    {
        var top = Metrics.Rank([1, 1, 0], [3, 2, 1], [light, light, 1]).TopWeight(2 * light);
        Assert.Equal((2, 2 * light, 1.0), (top.Count, top.Weight, top.Recall));
    }

    [Fact]
    public void EveryPositiveCountsInTheWholeRanking()
    {
        // The last two rows together weigh one unit in the last place of the first.
        var light = Math.ScaleB(1, -53);
        var ranking = Metrics.Rank([1, 1, 1], [3, 2, 1], [1, light, light]);
        var all = ranking.Top(3);
        Assert.Equal(Math.BitIncrement(1), all.Positives);
        Assert.Equal(1, all.Precision);
        Assert.Equal(1, all.Recall);
    }

    [Fact]
    public void AMeanRetainsTheMiddleScoreWhenOppositeExtremesCancel()
    {
        // Scaling the scores down together would round the middle one to zero.
        double[] scores = [double.MaxValue, 1e-100, -double.MaxValue];
        double[] labels = [1, 0, 1];
        Assert.Equal(1e-100 / 3, Metrics.Rank(labels, scores).Top(3).MeanScore);
        Assert.Equal(1e-100 / 2, Metrics.Rank(labels, scores, [1, 2, 1]).TopShare(1).MeanScore);
    }

    [Fact]
    public void AMeanKeepsLightRowsInATieWhenOppositeScoresCancel()
    {
        var large = Math.ScaleB(1, 100);
        var light = 1 / large;

        // The two unit weights cancel. The light row contributes 1, though 1 + light rounds to 1.
        var full = Metrics.Rank([1, 1, 0], [large, large, -large], [1, light, 1]);
        Assert.Equal(0.5, full.Top(3).MeanScore);
        Assert.Equal(0.5, full.TopShare(1).MeanScore);
        Assert.Equal(0.5, Assert.Single(full.Divide(1)).MeanScore);

        // With one place for the last two rows, take half of each. Their light row contributes -0.5.
        var partial = Metrics.Rank([1, 0, 0], [large, -large, -large], [0.5, 1, light]);
        Assert.Equal(-0.5, partial.Top(2).MeanScore);

        // A cut at half the weight includes an extra half of the light weight. A cut at exactly 1 does not.
        var halves = Metrics.Rank([1, 0, 0], [large, -large, -large], [0.5, 1.5, light]);
        Assert.Equal(-0.5, halves.TopShare(0.5).MeanScore);
        Assert.Equal(-0.5, halves.Divide(2)[0].MeanScore);
        Assert.Equal(0, halves.TopWeight(1).MeanScore);
    }

    [Fact]
    public void TheReportedTotalSelectsEveryRowEvenWhenTheExactTotalRoundsUp()
    {
        var light = Math.ScaleB(1, -53);
        var large = 1 / light;
        var ranking = Metrics.Rank([1, 1, 0, 0], [large, large, -large, -2 * large], [1, light, 1, 2 * light]);

        // Adding the first tie can round away the light row. Recomputing the mean must keep the last row.
        var all = ranking.Top(4);
        Assert.Equal(4, all.Count);
        Assert.Equal(-1.5, all.MeanScore, 1e-15);
        Assert.Equal(all, ranking.TopShare(1));
        Assert.Equal(all, ranking.TopWeight(ranking.TotalWeight));
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(-3)]
    public void ATieBelowTheCutDoesNotChangeTheMeanOfTheFirstHalf(int last)
    {
        var large = Math.ScaleB(1, 100);
        var light = 0.5 / large;
        var ranking = Metrics.Rank([1, 0, 0, 0], [large, -large, -2 * large, last * large], [0.5, 1.5, light, light]);

        // Half the weight is 1 + light. The extra part of the second row contributes -0.5.
        Assert.Equal(-0.5, ranking.TopShare(0.5).MeanScore);
        Assert.Equal(-0.5, ranking.Divide(2)[0].MeanScore);
        Assert.Equal(0, ranking.TopWeight(1).MeanScore);
    }

    [Fact]
    public void TheMeanOfTinyScoresKeepsLightRows()
    {
        // The two rows have equal weights, so the mean is (1e-250 + 1e-270) / 2.
        var mean = Metrics.Rank([1, 1, 0], [1e-250, 1e-270, 1e-310], [1e-100, 1e-100, 1]).Top(2).MeanScore;
        Assert.Equal(1, mean / 5e-251, 1e-14);
    }

    [Fact]
    public void ARankingKeepsWeightsOfAnySize()
    {
        double[] labels = [1, 0, 1, 0];
        double[] scores = [4, 3, 2, 1];
        var large = Metrics.Rank(labels, scores, [1e308, 1e308, 1e308, 5e307]);
        Assert.Equal(double.PositiveInfinity, large.TotalWeight);
        Assert.Equal(2.0 / 3, large.AreaUnderRocCurve, 1e-15);
        Assert.Equal(5.0 / 6, large.AveragePrecision, 1e-15);
        Assert.Equal(0.5, large.TopShare(2 / 3.5).Precision, 1e-14);

        // The weight of a class does not matter for the area, even if it is tiny beside the other.
        var uneven = Metrics.Rank(labels, scores, [1e-200, 1e100, 1e-200, 5e99]);
        Assert.Equal(2.0 / 3, uneven.AreaUnderRocCurve, 1e-15);
        Assert.Equal(1.5e100, uneven.TotalWeight, 1e85);
        Assert.Equal(2e-200, uneven.PositiveWeight, 1e-214);
    }

    private static void AssertClose(RankedRows expected, RankedRows actual)
    {
        Assert.Equal((expected.Count, expected.TiedRows), (actual.Count, actual.TiedRows));
        Assert.Equal((expected.HighestScore, expected.LowestScore), (actual.HighestScore, actual.LowestScore));
        Assert.Equal(expected.MeanScore, actual.MeanScore, 1e-15);
        Assert.Equal(expected.Positives, actual.Positives, 1e-13);
        Assert.Equal(expected.Precision, actual.Precision, 1e-15);
        Assert.Equal(expected.Recall, actual.Recall, 1e-15);
        Assert.Equal(expected.Weight, actual.Weight, 1e-13);
    }

    // Twelve rows with scores of one decimal, often equal, and whole weights from 0 to 3.
    private static (double[] Labels, double[] Scores, double[] Weights) Example(ulong seed)
    {
        var random = new Philox(seed);
        double[] scores = [.. Enumerable.Range(0, 12).Select(_ => Math.Round(0.05 + 0.9 * random.NextDouble(), 1))];
        double[] labels = [.. scores.Select((score, row) => row < 2 ? row : random.NextDouble() < score ? 1.0 : 0)];
        double[] weights = [.. scores.Select((_, row) => row < 2 ? 2 : Math.Floor(4 * random.NextDouble()))];
        return (labels, [.. scores.Select(score => Math.Clamp(score, 0.1, 0.9))], weights);
    }

    private static int[] Copies(double[] weights) =>
        [.. Enumerable.Range(0, weights.Length).SelectMany(row => Enumerable.Repeat(row, (int)weights[row]))];

    private static double[] Take(double[] values, int[] rows) => [.. rows.Select(row => values[row])];
}
