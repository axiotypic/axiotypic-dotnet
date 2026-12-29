// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

public sealed class ClassificationMetricsTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("classification.json").GetProperty("cases");

    public static TheoryData<string> Cases => ReferenceFile.Names(s_cases);

    [Fact]
    public void FourRowsGiveTheValuesFoundByHand()
    {
        double[] labels = [0, 0, 1, 1];
        double[] scores = [0.1, 0.4, 0.35, 0.8];

        // One of the four pairs is in the wrong order. The two positive rows have precisions of 1 and 2/3.
        Assert.Equal(0.75, Metrics.AreaUnderRocCurve(labels, scores));
        Assert.Equal(5.0 / 6, Metrics.AveragePrecision(labels, scores), 1e-15);
        Assert.Equal(-Math.Log(0.9 * 0.6 * 0.35 * 0.8) / 4, Metrics.LogLoss(labels, scores), 1e-15);
        Assert.Equal(0.472288, Metrics.LogLoss(labels, scores), 5e-7);
        Assert.Equal(0.158125, Metrics.BrierScore(labels, scores), 1e-15);

        var ranking = Metrics.Rank(labels, scores);
        Assert.Equal(4, ranking.RowCount);
        Assert.Equal(2, ranking.PositiveCount);
        Assert.Equal<double>([1, 0.5, 2.0 / 3, 0.5], Enumerable.Range(1, 4).Select(count => ranking.Top(count).Precision));
        Assert.Equal<double>([0.5, 0.5, 1, 1], Enumerable.Range(1, 4).Select(count => ranking.Top(count).Recall));

        var half = ranking.TopShare(0.5);
        Assert.Equal(new RankedRows(2, 0.8, 0.4, half.MeanScore, 1, 0.5, 0.5, 0), half);
        Assert.Equal(0.6, half.MeanScore, 1e-15);
    }

    [Fact]
    public void EqualScoresGiveTheSameResultsInEveryOrder()
    {
        (double Label, double Score)[] rows = [(1, 0.8), (0, 0.5), (1, 0.5), (0, 0.2)];
        foreach (var order in Permutations(rows))
        {
            var ranking = Metrics.Rank([.. order.Select(row => row.Label)], [.. order.Select(row => row.Score)]);
            Assert.Equal(0.875, ranking.AreaUnderRocCurve);
            Assert.Equal(5.0 / 6, ranking.AveragePrecision, 1e-15);
            Assert.Equal([new(double.PositiveInfinity, 0, 0), new(0.8, 0, 0.5), new(0.5, 0.5, 1), new(0.2, 1, 1)],
                ranking.GetRocCurve());
            Assert.Equal([new(0.8, 1, 0.5), new(0.5, 2.0 / 3, 1), new(0.2, 0.5, 1)], ranking.GetPrecisionRecallCurve());
            Assert.Equal(new RankedRows(2, 0.8, 0.5, 0.65, 1.5, 0.75, 0.75, 2), ranking.Top(2));
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ScoresAgreeWithExactValuesAndScikitLearn(string name)
    {
        var expected = ReferenceFile.Find(s_cases, name);
        var labels = Values("labels");
        var scores = Values("scores");
        Assert.Equal(Value("roc_area"), Metrics.AreaUnderRocCurve(labels, scores), 1e-14);
        Assert.Equal(Value("average_precision"), Metrics.AveragePrecision(labels, scores), 1e-14);
        Assert.Equal(Value("brier"), Metrics.BrierScore(labels, scores), 1e-14);
        Assert.Equal(Value("log_loss"), Metrics.LogLoss(labels, scores), 1e-14);

        var ranking = Metrics.Rank(labels, scores);
        var roc = ranking.GetRocCurve();
        Assert.Equal(new RocPoint(double.PositiveInfinity, 0, 0), roc[0]);
        Assert.Equal(Values("thresholds"), roc[1..].Select(point => point.Threshold));
        AssertClose(Values("false_positive_rates"), roc[1..].Select(point => point.FalsePositiveRate));
        AssertClose(Values("recalls"), roc[1..].Select(point => point.TruePositiveRate));

        var precisions = ranking.GetPrecisionRecallCurve();
        Assert.Equal(Values("thresholds"), precisions.Select(point => point.Threshold));
        AssertClose(Values("precisions"), precisions.Select(point => point.Precision));
        AssertClose(Values("recalls"), precisions.Select(point => point.Recall));

        if (expected.TryGetProperty("observed_rates", out _))
        {
            var groups = ranking.Divide(10);
            Assert.All(groups, group => Assert.Equal((20, 0), (group.Count, group.TiedRows)));
            AssertClose(Values("observed_rates"), groups.Select(group => group.Precision));
            AssertClose(Values("mean_scores"), groups.Select(group => group.MeanScore));
        }

        double Value(string property) => expected.GetProperty(property).GetDouble();
        double[] Values(string property) => ReferenceFile.Doubles(expected.GetProperty(property));
    }

    [Fact]
    public void ACutAmongEqualScoresGivesTheAverageOverEveryOrder()
    {
        // The five rows that score 3 fill places 2 to 6 of the ranking.
        (double Label, double Score)[] rows = [(0, 9), (1, 3), (0, 3), (0, 3), (1, 3), (0, 3), (1, 1)];
        var ranking = Metrics.Rank([.. rows.Select(row => row.Label)], [.. rows.Select(row => row.Score)]);
        double[][] orders = [.. Permutations(rows[1..6]).Select(tied => (double[])[0, .. tied.Select(row => row.Label), 1])];
        Assert.Equal(120, orders.Length);
        for (var count = 1; count <= rows.Length; count++)
        {
            var positives = orders.Average(labels => labels[..count].Sum());
            var top = ranking.Top(count);
            Assert.Equal(positives, top.Positives, 1e-14);
            Assert.Equal(positives / count, top.Precision, 1e-14);
            Assert.Equal(positives / 3, top.Recall, 1e-14);
            Assert.Equal(count is >= 2 and <= 5 ? 5 : 0, top.TiedRows);
        }

        // Both ends of the middle group fall among the same five rows, which count once.
        var groups = ranking.Divide(3);
        Assert.Equal([3, 2, 2], groups.Select(group => group.Count));
        Assert.Equal([5, 5, 5], groups.Select(group => group.TiedRows));
        AssertClose([0.8, 0.8, 1.4], groups.Select(group => group.Positives));
        AssertClose([5, 3, 2], groups.Select(group => group.MeanScore));
    }

    [Fact]
    public void AGroupCanDivideDifferentEqualScoresAtEachEnd()
    {
        // The middle two rows take one row from each pair of equal scores: half a positive row, and one.
        var group = Metrics.Rank([0, 1, 0, 1, 1, 0], [6, 5, 5, 4, 4, 3]).Divide(3)[1];
        Assert.Equal(new RankedRows(2, 5, 4, 4.5, 1.5, 0.75, 0.5, 4), group);
    }

    [Fact]
    public void GroupsHoldEveryRowOnceAndTheFirstOnesTakeTheRemainder()
    {
        double[] labels = [1, 1, 0, 1, 0, 0, 1, 0, 0, 0, 0];
        double[] scores = [.. Enumerable.Range(0, 11).Select(row => 11.0 - row)];
        var groups = Metrics.Rank(labels, scores).Divide(4);
        Assert.Equal([3, 3, 3, 2], groups.Select(group => group.Count));
        Assert.Equal<double>([2, 1, 1, 0], groups.Select(group => group.Positives));
        Assert.Equal<double>([11, 8, 5, 2], groups.Select(group => group.HighestScore));
        Assert.Equal<double>([9, 6, 3, 1], groups.Select(group => group.LowestScore));
        Assert.Equal<double>([10, 7, 4, 1.5], groups.Select(group => group.MeanScore));
        Assert.Equal<double>([0.5, 0.25, 0.25, 0], groups.Select(group => group.Recall));
        Assert.Equal(new RankedRows(11, 11, 1, 6, 4, 4.0 / 11, 1, 0), Assert.Single(Metrics.Rank(labels, scores).Divide(1)));
    }

    [Theory]
    [InlineData(0.7, 45, 32)] // 0.7 × 45 is 31.5, but the product of the two doubles falls just below it.
    [InlineData(0.01, 20, 1)]
    [InlineData(0.24, 10, 2)]
    [InlineData(1, 10, 10)]
    public void AShareRoundsToTheNearestRowAndToAtLeastOne(double share, int rows, int expected)
    {
        double[] scores = [.. Enumerable.Range(0, rows)];
        Assert.Equal(expected, Metrics.Rank(new double[rows], scores).TopShare(share).Count);
    }

    [Fact]
    public void OneClassLeavesTheRatesOfTheOtherUndefined()
    {
        var negative = Metrics.Rank([0, 0], [0.2, 0.6]);
        Assert.True(double.IsNaN(negative.AreaUnderRocCurve));
        Assert.True(double.IsNaN(negative.AveragePrecision));
        Assert.All(negative.GetRocCurve(), point => Assert.True(double.IsNaN(point.TruePositiveRate)));
        Assert.Equal<double>([0, 0.5, 1], negative.GetRocCurve().Select(point => point.FalsePositiveRate));
        Assert.Equal(0, negative.Top(1).Precision);
        Assert.True(double.IsNaN(negative.Top(1).Recall));

        var positive = Metrics.Rank([1, 1], [0.2, 0.6]);
        Assert.True(double.IsNaN(positive.AreaUnderRocCurve));
        Assert.Equal(1, positive.AveragePrecision);
        Assert.All(positive.GetRocCurve(), point => Assert.True(double.IsNaN(point.FalsePositiveRate)));
        Assert.True(double.IsNaN(Metrics.AreaUnderRocCurve([1], [0.5])));
    }

    [Fact]
    public void TheLogLossIsInfiniteOnlyWhenAnOutcomeHadNoChance()
    {
        Assert.Equal(double.PositiveInfinity, Metrics.LogLoss([1, 0], [0, 0.5]));
        Assert.Equal(double.PositiveInfinity, Metrics.LogLoss([0, 1], [1, 0.5]));
        Assert.Equal(0, Metrics.LogLoss([1, 0], [1, 0]));
        Assert.Equal(-Math.Log(double.Epsilon), Metrics.LogLoss([1], [double.Epsilon]));
        Assert.Equal(1, Metrics.BrierScore([1, 0], [0, 1]));
        Assert.Equal(0, Metrics.BrierScore([1, 0], [1, 0]));
    }

    [Theory]
    // Python's math.log1p gives these values.
    [InlineData(1e-3, 0.0010005003335835335)]
    [InlineData(1e-5, 1.0000050000333337e-05)]
    [InlineData(1e-12, 1.0000000000005e-12)]
    [InlineData(1e-17, 1e-17)]
    [InlineData(0.999999, 13.815510557935518)]
    public void TheLogLossKeepsTheDigitsOfASmallProbability(double probability, double expected)
    {
        Assert.Equal(1, Metrics.LogLoss([0], [probability]) / expected, 1e-15);
    }

    [Fact]
    public void MeanScoresDoNotDriftWithTheNumberOfRows()
    {
        // Every term rounds in the same direction, so the error of a plain sum grows with the count.
        var labels = new double[1_000_000];
        var probabilities = Enumerable.Repeat(0.1, labels.Length).ToArray();
        Assert.Equal(-Math.Log(0.9), Metrics.LogLoss(labels, probabilities), 1e-16);
        Assert.Equal(0.01, Metrics.BrierScore(labels, probabilities), 1e-17);
    }

    [Fact]
    public void ZeroAndNegativeZeroAreOneScore()
    {
        // Try the two zeros in different classes, then in the same one. The threshold must not show which came first.
        foreach (var scores in new double[][] { [0.0, -0.0, -1], [-0.0, 0.0, -1], [-0.0, -0.0, -1] })
        {
            Assert.Equal(0.75, Metrics.AreaUnderRocCurve([1, 0, 0], scores));
            foreach (var labels in new double[][] { [1, 0, 0], [1, 1, 0], [0, 0, 1] })
            {
                var ranking = Metrics.Rank(labels, scores);
                Assert.Equal([0L, BitConverter.DoubleToInt64Bits(-1)],
                    ranking.GetPrecisionRecallCurve().Select(point => BitConverter.DoubleToInt64Bits(point.Threshold)));
                Assert.Equal(2, ranking.Top(1).TiedRows);
            }
        }
    }

    [Fact]
    public void TheNumberOfPairsCanExceedAnInteger()
    {
        // Positive and negative rows take turns, so positive row k of n beats k negative ones. That is n (n + 1) / 2 of
        // the n² pairs.
        const int n = 100_000;
        double[] scores = [.. Enumerable.Range(0, 2 * n)];
        double[] labels = [.. scores.Select(score => score % 2)];
        Assert.Equal((n + 1) / (2.0 * n), Metrics.AreaUnderRocCurve(labels, scores));

        // One threshold can also account for all of the pairs.
        Assert.Equal(1, Metrics.AreaUnderRocCurve(labels, labels));
        Assert.Equal(0.5, Metrics.AreaUnderRocCurve(labels, new double[2 * n]));
    }

    [Fact]
    public void TheMeanOfEqualScoresIsThatScore()
    {
        // 3 × 0.1 rounds up, and dividing it by 3 does not give 0.1 again.
        Assert.Equal(0.1, Metrics.Rank([0, 1, 0], [0.1, 0.1, 0.1]).Top(3).MeanScore);
    }

    [Fact]
    public void ExtremeScoresHaveAFiniteMean()
    {
        const double m = double.MaxValue;
        var ranking = Metrics.Rank([1, 0, 1, 0, 1], [m, m, m, -m, -m]);
        Assert.Equal(m, ranking.Top(3).MeanScore);
        Assert.Equal(-m, ranking.Divide(2)[1].MeanScore);
        Assert.Equal(m / 5, ranking.Top(5).MeanScore, m * 1e-15);
        Assert.Equal(7.0 / 12, ranking.AreaUnderRocCurve, 1e-15);
    }

    [Fact]
    public void ARankingKeepsItsOwnData()
    {
        double[] labels = [0, 1, 1];
        double[] scores = [0.2, 0.4, 0.9];
        var ranking = Metrics.Rank(labels, scores);
        var curve = ranking.GetRocCurve();
        Array.Clear(labels);
        Array.Clear(scores);
        Array.Clear(ranking.GetRocCurve());
        Assert.Equal(1, ranking.AreaUnderRocCurve);
        Assert.Equal(new RankedRows(1, 0.9, 0.9, 0.9, 1, 1, 0.5, 0), ranking.Top(1));
        Assert.Equal(curve, ranking.GetRocCurve());
    }

    [Fact]
    public void InvalidRowsAndCountsAreNamed()
    {
        Check("labels", "at least one row", () => Metrics.Rank([], []));
        Check("labels", "at least one row", () => Metrics.LogLoss([], []));
        Check("scores", "one value for each label", () => Metrics.AreaUnderRocCurve([0, 1], [1]));
        Check("probabilities", "one value for each label", () => Metrics.BrierScore([0], [0.5, 1]));
        foreach (var label in new[] { double.NaN, -1, 0.5, 2 })
        {
            Check("labels", "label at row 1 must be 0 or 1", () => Metrics.AveragePrecision([0, label], [0.5, 0.5]));
            Check("labels", "label at row 1 must be 0 or 1", () => Metrics.LogLoss([0, label], [0.5, 0.5]));
        }

        foreach (var score in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Check("scores", "score at row 1 must be finite", () => Metrics.Rank([0, 1], [0.5, score]));
        }

        // An infinite loss in the first row does not hide the invalid probability in the second.
        foreach (var probability in new[] { double.NaN, -double.Epsilon, Math.BitIncrement(1) })
        {
            const string message = "probability at row 1 must be between 0 and 1";
            Check("probabilities", message, () => Metrics.LogLoss([1, 1], [0, probability]));
            Check("probabilities", message, () => Metrics.BrierScore([1, 1], [0, probability]));
        }

        var ranking = Metrics.Rank([0, 1], [0.1, 0.2]);
        foreach (var count in new[] { -1, 0, 3 })
        {
            Assert.Throws<ArgumentOutOfRangeException>("count", () => ranking.Top(count));
            Assert.Throws<ArgumentOutOfRangeException>("groups", () => ranking.Divide(count));
        }

        foreach (var share in new[] { double.NaN, -0.1, 0, Math.BitIncrement(1) })
        {
            Assert.Throws<ArgumentOutOfRangeException>("share", () => ranking.TopShare(share));
        }

        static void Check(string parameter, string message, Func<object> call)
        {
            var error = Assert.Throws<ArgumentException>(parameter, call);
            Assert.Contains(message, error.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void CrossValidationCanScoreARankingInEachFoldAndOverall()
    {
        double[] x = [1, 2, 3, 4, 5, 6, 7, 8];
        double[] labels = [0, 0, 1, 0, 1, 0, 1, 1];
        var report = Validation.CrossValidate(Regressors.OrdinaryLeastSquares(), Tensor.Create(x, [8, 1]), labels,
            Splits.StratifiedKFold(2, labels), Metrics.AreaUnderRocCurve, new FitOptions { Seed = 42 },
            TestContext.Current.CancellationToken);

        // A line with a positive slope keeps the order of x. Compare every pair within a fold by hand.
        for (var fold = 0; fold < 2; fold++)
        {
            var rows = Enumerable.Range(0, 8).Where(row => report.FoldAssignments[row] == fold).ToArray();
            double[] pairs =
                [.. from a in rows where labels[a] == 1 from b in rows where labels[b] == 0 select x[a] > x[b] ? 1.0 : 0];
            Assert.Equal(4, pairs.Length);
            Assert.Equal(pairs.Average(), report.FoldScores[fold]);
        }

        Assert.Equal(Metrics.AreaUnderRocCurve(labels, [.. report.Predictions]), report.PooledScore);
    }

    private static void AssertClose(IEnumerable<double> expected, IEnumerable<double> actual) =>
        Assert.Equal(expected, actual, (a, b) => Math.Abs(a - b) <= 1e-14);

    private static IEnumerable<T[]> Permutations<T>(T[] items) => items.Length == 0
        ? [[]]
        : items.SelectMany((item, i) =>
            Permutations<T>([.. items[..i], .. items[(i + 1)..]]).Select(rest => (T[])[item, .. rest]));
}
