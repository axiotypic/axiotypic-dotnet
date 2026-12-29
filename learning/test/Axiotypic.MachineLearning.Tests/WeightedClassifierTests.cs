// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class WeightedClassifierTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AWeightActsAsThatManyCopiesOfTheRow()
    {
        var x = Column(-2, 1, 3, double.MaxValue);
        double[] y = [7, 2, 7, 2];
        double[] weights = [1, 2, 3, 0];
        var copies = Column(-2, 1, 1, 3, 3, 3);
        double[] labels = [7, 2, 2, 7, 7, 7];
        var plan = Classifiers.Logistic(0.75, new LabelRule(7, 2), tolerance: 1e-11);
        var pipeline = Pipeline.Start(Transforms.Standardize()).Then(plan);

        Compare(plan.Fit(copies, labels, cancellationToken: Token), plan.FitWeighted(x, y, weights, cancellationToken: Token));
        var expected = pipeline.Fit(copies, labels, cancellationToken: Token);
        var actual = pipeline.FitWeighted(x, y, weights, cancellationToken: Token);
        Assert.Equal(expected.Standardizer.Means[0], actual.Standardizer.Means[0], 1e-14);
        Assert.Equal(expected.Standardizer.Scales[0], actual.Standardizer.Scales[0], 1e-14);
        Compare(expected.Model, actual.Model);

        static void Compare(LogisticClassificationModel expected, LogisticClassificationModel actual)
        {
            Assert.Equal(expected.LabelRule, actual.LabelRule);
            Assert.Equal(expected.Intercept, actual.Intercept, 1e-8);
            Assert.Equal(expected.Slopes[0], actual.Slopes[0], 1e-8);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0.125)]
    [InlineData(8e307)]
    [InlineData(1e-300)]
    public void TheWeightedFitAndItsErrorBoundAgreeWithAHandSolution(double unit)
    {
        // At −1 and 1 the probabilities 1/4 and 1/2 give weighted residuals 1/2 and −1/2 in units of weight.
        // Their sum is zero. The slope is ln(3)/2, and its penalty must balance a slope gradient of −1.
        var x = Column(-1, 1);
        double[] weights = [2 * unit, unit];
        var penalty = unit * (2 / Math.Log(3));
        foreach (var tolerance in (double[])[0.1, 1e-4, 1e-11])
        {
            var fit = Classifiers.Logistic(penalty, tolerance: tolerance)
                .FitWeighted(x, [0, 1], weights, cancellationToken: Token);
            var p = fit.PredictProbabilities(x);
            var error = Math.Sqrt((2 * Math.Pow(p[0] - 0.25, 2) + Math.Pow(p[1] - 0.5, 2)) / 3);
            Assert.InRange(fit.ErrorBound, 0, tolerance);
            Assert.InRange(error, 0, fit.ErrorBound + 1e-14);
            Assert.Equal(penalty, fit.Penalty);
            if (tolerance < 1e-10)
            {
                Assert.Equal(-Math.Log(3) / 2, fit.Intercept, 1e-8);
                Assert.Equal(Math.Log(3) / 2, fit.Slopes[0], 1e-8);
            }
        }
    }

    [Fact]
    public void DoublingTheWeightsHalvesTheEffectivePenalty()
    {
        var x = Column(2, 3, 5, 9);
        double[] y = [1, 0, 1, 1];
        var expected = Classifiers.Logistic(0.5, tolerance: 1e-11).FitWeighted(x, y, [0.25, 2, 3, 1], cancellationToken: Token);
        var actual = Classifiers.Logistic(1, tolerance: 1e-11).FitWeighted(x, y, [0.5, 4, 6, 2], cancellationToken: Token);
        Assert.Equal(expected.Intercept, actual.Intercept, 1e-8);
        Assert.Equal(expected.Slopes[0], actual.Slopes[0], 1e-8);
    }

    [Fact]
    public void UnitWeightsGiveTheSameBitsAfterLeavingOutZeros()
    {
        var plan = Classifiers.Logistic(1);
        var x = Tensor.Create<double>([-1, 1, 0, 3, 2, 4], [3, 2]);
        var expected = plan.Fit(x, [1, 0, 1], cancellationToken: Token);
        // Take the last two columns of every other row, then give the third selected row no weight.
        double[] data = [7, -1, 1, 0, 0, 0, 8, 0, 3, 0, 0, 0, 9, 100, 5, 0, 0, 0, 10, 2, 4, 0, 0, 0];
        var view = new ReadOnlyTensorSpan<double>(data.AsSpan(1), [4, 2], [6, 1]);
        var actual = plan.FitWeightedSpan(view, [1, 0, 0, 1], [1, 1, 0, 1], cancellationToken: Token);
        Assert.Equal(expected.PredictLogOdds(x), actual.PredictLogOdds(x));
        Assert.Equal(expected.Iterations, actual.Iterations);
    }

    [Fact]
    public void TheShareAndLogOddsStayInRangeWhenTheSumOrRatioOverflows()
    {
        var x = Column(0, 1);
        var plan = Classifiers.PositiveShare();
        var fit = plan.FitWeighted(x, [1, 0], [double.MaxValue, double.MaxValue / 2], cancellationToken: Token);
        Assert.Equal(2.0 / 3, fit.PositiveShare, 1e-15);
        Assert.Equal(Math.Log(2), fit.PredictLogOdds(x)[0], 1e-15);
        var rare = plan.FitWeighted(x, [1, 0], [double.Epsilon, double.MaxValue], cancellationToken: Token);
        Assert.Equal(Math.Log(double.Epsilon) - Math.Log(double.MaxValue), rare.PredictLogOdds(x)[0], 1e-12);
    }

    [Fact]
    public void AShareThatRoundsToAnEndpointSurvivesSaving()
    {
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.PositiveShare());
        var x = Column(1, 1);
        foreach (var weights in (double[][])[[1, 1e-100], [double.Epsilon, double.MaxValue]])
        {
            var fitted = plan.FitWeighted(x, [1, 0], weights, cancellationToken: Token);
            using var stream = new MemoryStream();
            fitted.Save(stream);
            stream.Position = 0;
            var loaded = Pipeline.LoadClassifier<PositiveShareClassificationModel>(stream);
            Assert.Equal(fitted.PredictProbabilities(x), loaded.PredictProbabilities(x));
            Assert.Equal(fitted.PredictLogOdds(x), loaded.PredictLogOdds(x));
        }
    }

    [Fact]
    public void AWeightMultipliesTheLossChangeAcrossChunkBoundaries()
    {
        var starts = new double[513];
        var moves = new double[513];
        var weights = new double[513];
        for (var i = 0; i < moves.Length; i++)
        {
            moves[i] = i % 2 == 0 ? Math.Log(3) : -Math.Log(3);
            weights[i] = i + 1;
        }

        // Starting at 0 gives changes of log(2) and log(2/3). The odd weights sum to 257² and the even to 256 × 257.
        var expected = 257 * 257 * Math.Log(2) + 256 * 257 * Math.Log(2.0 / 3);
        Assert.Equal(expected, LogisticLoss.Change(starts, moves, weights), 1e-9);
    }

    [Fact]
    public void WeightsAndLabelsAreCheckedAtTheirOriginalRows()
    {
        var x = Column(-1, 0, 1);
        var plan = Classifiers.Logistic(1);
        foreach (var bad in (double[])[-1, double.NaN, double.NegativeInfinity, double.PositiveInfinity])
        {
            var error = Assert.Throws<ArgumentException>("weights", () =>
                plan.FitWeighted(x, [0, 1, 0], [0, 1, bad], cancellationToken: Token));
            Assert.Contains("row 2", error.Message, StringComparison.Ordinal);
        }

        foreach (var weights in (double[][])[[1, 2], [0, 0, 0]])
        {
            var error = Assert.Throws<ArgumentException>("weights", () =>
                plan.FitWeighted(x, [0, 1, 0], weights, cancellationToken: Token));
            Assert.Contains("2", error.Message, StringComparison.Ordinal);
        }

        var label = Assert.Throws<ArgumentException>("targets", () =>
            plan.FitWeighted(x, [0, 1, 7], [1, 2, 0], cancellationToken: Token));
        Assert.Contains("row 2", label.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("targets", () =>
            plan.FitWeighted(x, [0, 1, 0], [1, 0, 2], cancellationToken: Token));
    }

    [Theory]
    [InlineData(WeightUse.FitAndScore)]
    [InlineData(WeightUse.FitOnly)]
    [InlineData(WeightUse.ScoreOnly)]
    public void EachFoldFitsTheOriginalLabelsAndScoresThePositiveLabel(WeightUse use)
    {
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.PositiveShare(new LabelRule(2, 7)));
        var split = Splits.FromAssignments([0, 1, 0, 1]);
        var report = Validation.CrossValidateWeighted(plan, Column(1, 2, 3, 4), [2, 7, 7, 2], [3, 4, 1, 1], split,
            Metrics.BrierScore, use, cancellationToken: Token);

        var first = use == WeightUse.ScoreOnly ? 0.5 : 0.2;
        var second = use == WeightUse.ScoreOnly ? 0.5 : 0.75;
        Assert.Equal([first, second, first, second], report.Predictions);
        var a = use == WeightUse.FitOnly ? 1 : 3;
        var b = use == WeightUse.FitOnly ? 1 : 4;
        var sum0 = a * (1 - first) * (1 - first) + first * first;
        var sum1 = b * second * second + (1 - second) * (1 - second);
        Assert.Equal(sum0 / (a + 1), report.FoldScores[0], 1e-15);
        Assert.Equal(sum1 / (b + 1), report.FoldScores[1], 1e-15);
        Assert.Equal((sum0 + sum1) / (a + b + 2), report.PooledScore, 1e-15);
    }

    [Fact]
    public void AClassifierWithoutSupportCanOnlyBeScored()
    {
        var classifier = new Unweighted();
        var inner = Pipeline.Start(Transforms.Standardize()).Then(classifier);
        var outer = Pipeline.Start(Transforms.Standardize()).Then(inner);
        var x = Column(1, 2, 3, 4);
        double[] y = [0, 1, 0, 1];
        var split = Splits.FromAssignments([0, 0, 1, 1]);
        Assert.False(outer.AcceptsWeights);
        var error = Assert.Throws<NotSupportedException>(() => outer.FitWeighted(x, y, [1, 1, 1, 1], cancellationToken: Token));
        Assert.Contains(nameof(Unweighted), error.Message, StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() =>
            Validation.CrossValidateWeighted(outer, x, y, [1, 2, 3, 4], split, cancellationToken: Token));
        Assert.Equal(0, classifier.Fits);

        var result = Validation.CrossValidateWeighted(outer, x, y, [1, 0, 0, 0], split, weightUse: WeightUse.ScoreOnly,
            cancellationToken: Token);
        Assert.Equal(2, classifier.Fits);
        Assert.True(double.IsNaN(result.FoldScores[1]));
        Assert.Equal(0.5, result.PooledScore);
    }

    [Fact]
    public void ALabelWithNoTrainingWeightFailsBeforeTheFirstFit()
    {
        var plan = new CountingClassifier();
        var split = Splits.FromAssignments([0, 0, 1, 1]);
        foreach (var weights in (double[][])[[1, 0, 2, 3], [0, 0, 2, 3]])
        {
            var error = Assert.Throws<ArgumentException>("weights", () =>
                Validation.CrossValidateWeighted(plan, Column(1, 2, 3, 4), [0, 1, 0, 1], weights, split,
                    cancellationToken: Token));
            Assert.Contains("fold 1", error.Message, StringComparison.Ordinal);
        }

        Assert.Equal(0, plan.Fits);
    }

    [Fact]
    public void AColumnFactorAboveTheRangeKeepsAZeroSlope()
    {
        var x = Column(-2.2250738585072014e-308, 0);
        var model = Classifiers.Logistic(double.Epsilon)
            .FitWeighted(x, [0, 1], [double.MaxValue, 1.8488927466117464e-32], cancellationToken: Token);
        Assert.Equal<double>([0], model.Slopes);
        using var file = new MemoryStream();
        model.Save(file);
        file.Position = 0;
        var loaded = LogisticClassificationModel.Load(file);
        Assert.Equal(model.Intercept, loaded.Intercept);
        Assert.Equal<double>(model.Slopes, loaded.Slopes);
    }

    [Fact]
    public void WeightsThatLeaveAColumnWithoutAScaleGiveTheDocumentedException()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Classifiers.Logistic(4.6e-41)
            .FitWeighted(Column(0, 1.48e225), [0, 1], [4.4e-106, 2.3e223], cancellationToken: Token));
        Assert.Contains("scale", error.Message, StringComparison.Ordinal);
    }

    private static Tensor<double> Column(params double[] data) => Tensor.Create(data, [data.Length, 1]);

    private sealed class Unweighted : BinaryClassifier<PositiveShareClassificationModel>
    {
        public int Fits { get; private set; }

        protected override PositiveShareClassificationModel FitCore(in ReadOnlyTensorSpan<double> features,
            ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
        {
            Fits++;
            return Classifiers.PositiveShare().FitSpan(features, targets, options, cancellationToken);
        }
    }

    private sealed class CountingClassifier : IWeightedBinaryClassifier<PositiveShareClassificationModel>
    {
        public int Fits { get; private set; }
        public LabelRule LabelRule { get; } = new();

        public PositiveShareClassificationModel Fit(Tensor<double> features, double[] targets,
            FitOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException();

        public PositiveShareClassificationModel FitWeighted(Tensor<double> features, double[] targets, double[] weights,
            FitOptions? options = null, CancellationToken cancellationToken = default)
        {
            Fits++;
            return Classifiers.PositiveShare().FitWeighted(features, targets, weights, options, cancellationToken);
        }
    }
}
