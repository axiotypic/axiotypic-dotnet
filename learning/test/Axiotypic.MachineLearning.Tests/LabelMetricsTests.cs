// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class LabelMetricsTests
{
    private delegate double LabelMetric(ReadOnlySpan<double> labels, ReadOnlySpan<double> predictions, LabelRule rule);

    private delegate double WeightedLabelMetric(ReadOnlySpan<double> labels, ReadOnlySpan<double> predictions,
        LabelRule rule, ReadOnlySpan<double> weights);

    // Each new method beside the two methods for encoded labels that it must agree with.
    private static readonly (LabelMetric Direct, WeightedLabelMetric Weighted, RegressionMetric Encoded,
        WeightedRegressionMetric EncodedWeighted, string Predictions)[] s_metrics =
    [
        (Metrics.BrierScoreFromLabels, Metrics.BrierScoreFromLabels, Metrics.BrierScore, Metrics.BrierScore, "probabilities"),
        (Metrics.LogLossFromLabels, Metrics.LogLossFromLabels, Metrics.LogLoss, Metrics.LogLoss, "probabilities"),
        (Metrics.AreaUnderRocCurveFromLabels, Metrics.AreaUnderRocCurveFromLabels, Metrics.AreaUnderRocCurve,
            Metrics.AreaUnderRocCurve, "scores"),
        (Metrics.AveragePrecisionFromLabels, Metrics.AveragePrecisionFromLabels, Metrics.AveragePrecision,
            Metrics.AveragePrecision, "scores"),
        ((y, p, rule) => Metrics.RankFromLabels(y, p, rule).TopShare(0.5).Recall,
            (y, p, rule, w) => Metrics.RankFromLabels(y, p, rule, w).TopShare(0.5).Recall,
            (y, p) => Metrics.Rank(y, p).TopShare(0.5).Recall, (y, p, w) => Metrics.Rank(y, p, w).TopShare(0.5).Recall, "scores"),
    ];

    [Fact]
    public void ZeroAsTheEventGivesTheScoresWorkedOutByHand()
    {
        var failure = new LabelRule(positiveLabel: 0, negativeLabel: 1);
        double[] two = [0, 1];
        double[] chance = [0.8, 0.3];
        Assert.Equal(0.065, Metrics.BrierScoreFromLabels(two, chance, failure), 1e-15);
        Assert.Equal(-(Math.Log(0.8) + Math.Log(0.7)) / 2, Metrics.LogLossFromLabels(two, chance, failure), 1e-15);

        // The second error counts three times: (0.04 + 3 × 0.09) / 4.
        Assert.Equal(0.0775, Metrics.BrierScoreFromLabels(two, chance, failure, [1, 3]), 1e-15);
        Assert.Equal(-(Math.Log(0.8) + (3 * Math.Log(0.7))) / 4, Metrics.LogLossFromLabels(two, chance, failure, [1, 3]), 1e-15);

        // In descending order the labels are 0, 1, 0, 1, so the event wins three of the four pairs.
        double[] labels = [1, 1, 0, 0];
        double[] scores = [0.1, 0.4, 0.35, 0.8];
        Assert.Equal(0.75, Metrics.AreaUnderRocCurveFromLabels(labels, scores, failure));
        Assert.Equal(5.0 / 6, Metrics.AveragePrecisionFromLabels(labels, scores, failure), 1e-15);

        // The lost pair has weight 3 of a total of 2 × 4.
        Assert.Equal(5.0 / 8, Metrics.AreaUnderRocCurveFromLabels(labels, scores, failure, [1, 3, 1, 1]), 1e-15);

        // Precision is 1 at the first event and 2 / 5 at the second.
        Assert.Equal(0.7, Metrics.AveragePrecisionFromLabels(labels, scores, failure, [1, 3, 1, 1]), 1e-15);
        Assert.Equal(0.5, Metrics.RankFromLabels(labels, scores, failure).Top(2).Recall);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    [InlineData(0, 7)]
    [InlineData(-2.5, 0.1)]
    public void OriginalLabelsGiveTheSameScoresAsEncodedLabels(double positive, double negative)
    {
        double[] labels = [positive, negative, negative, positive, positive, negative, positive];
        double[] probabilities = [0.9, 0.2, 0.6, 0.6, 0.3, 0.1, 0.7];
        double[] weights = [1, 2, 0.5, 0, 3, 1, 1.25];

        // The threshold and the tie rule must not matter.
        var rule = new LabelRule(positive, negative, 0.95, tieIsPositive: false);
        var reversed = new LabelRule(negative, positive);
        var encoded = rule.EncodeTargets(labels);
        Assert.Equal([1, 0, 0, 1, 1, 0, 1], encoded);
        foreach (var metric in s_metrics)
        {
            var direct = metric.Direct(labels, probabilities, rule);
            var weighted = metric.Weighted(labels, probabilities, rule, weights);
            Assert.Equal(metric.Encoded(encoded, probabilities), direct);
            Assert.Equal(metric.EncodedWeighted(encoded, probabilities, weights), weighted);
            Assert.NotEqual(direct, weighted);
            Assert.NotEqual(direct, metric.Direct(labels, probabilities, reversed));
        }
    }

    [Fact]
    public void AMetricInValidationNeedsTheMethodForEncodedLabels()
    {
        var failure = new LabelRule(positiveLabel: 0, negativeLabel: 1);
        double[] labels = [0, 0, 1, 0, 0, 1, 0, 0];
        var features = Tensor.Create(new double[8], [8, 1]);

        // Each fold trains on three rows with the event and one without, so every probability is 0.75.
        var report = Validation.CrossValidate(Classifiers.PositiveShare(failure), features, labels,
            Splits.KFold(2, shuffle: false), Metrics.BrierScore, cancellationToken: TestContext.Current.CancellationToken);
        Assert.All(report.Predictions, probability => Assert.Equal(0.75, probability));

        // (6 × 0.25² + 2 × 0.75²) / 8
        Assert.Equal(0.1875, report.PooledScore);
        Assert.Equal(report.PooledScore, Metrics.BrierScoreFromLabels(labels, [.. report.Predictions], failure));
    }

    [Fact]
    public void AnInvalidArgumentIsNamedEvenInARowOfWeightZero()
    {
        var rule = new LabelRule(0, 7);
        double[] labels = [0, 7, 0];
        double[] probabilities = [0.8, 0.3, 0.6];
        foreach (var metric in s_metrics)
        {
            // A 1 is the usual positive label, but this rule does not have it.
            foreach (var wrong in new[] { 1, double.NaN })
            {
                Fails("labels", "row 1", () => metric.Direct([0, wrong, 7], probabilities, rule));
                Fails("labels", "row 1", () => metric.Weighted([0, wrong, 7], probabilities, rule, [1, 0, 1]));
            }

            Fails("labels", "At least one row", () => metric.Direct([], [], rule));
            Fails("rule", "", () => metric.Direct(labels, probabilities, null!));
            Fails("rule", "", () => metric.Weighted(labels, probabilities, null!, [1, 1, 1]));
            Fails(metric.Predictions, "", () => metric.Direct(labels, [0.8, 0.3], rule));
            Fails(metric.Predictions, "row 2", () => metric.Direct(labels, [0.8, 0.3, double.NaN], rule));
            Fails("weights", "", () => metric.Weighted(labels, probabilities, rule, [1, 1]));
            Fails("weights", "", () => metric.Weighted(labels, probabilities, rule, [1, -1, 1]));
            Fails("weights", "", () => metric.Weighted(labels, probabilities, rule, [0, 0, 0]));
        }

        static void Fails(string parameter, string message, Func<double> score)
        {
            var error = Assert.ThrowsAny<ArgumentException>(() => score());
            Assert.Equal(parameter, error.ParamName);
            Assert.Contains(message, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void RowsWithOneLabelHaveNoAreaButStillHaveALoss()
    {
        var rule = new LabelRule(0, 7);
        Assert.Equal(double.NaN, Metrics.AreaUnderRocCurveFromLabels([0, 0], [0.5, 0.75], rule));
        Assert.Equal(double.NaN, Metrics.AveragePrecisionFromLabels([7, 7], [0.5, 0.75], rule));
        Assert.Equal((0.25 + 0.0625) / 2, Metrics.BrierScoreFromLabels([0, 0], [0.5, 0.75], rule));
        Assert.Equal(double.PositiveInfinity, Metrics.LogLossFromLabels([0, 7], [0, 0.5], rule));
    }
}
