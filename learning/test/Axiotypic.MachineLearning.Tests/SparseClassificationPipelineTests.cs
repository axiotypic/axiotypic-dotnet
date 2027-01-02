// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

public sealed class SparseClassificationPipelineTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheClassifierSeesScaledFeaturesAndItsOwnLabels()
    {
        // The mean is 2 and the population standard deviation is 2. The zeros stay unstored.
        var rule = new LabelRule(positiveLabel: 7, negativeLabel: 2, threshold: 0.3);
        var classifier = new Recorder(rule);
        var plan = SparsePipeline.Start(Transforms.ScaleSparse()).Then(classifier);
        Assert.Same(rule, plan.LabelRule);
        var options = new FitOptions { Seed = 31 };
        var model = plan.Fit(Column([4, 0, 0, 4]), [2, 7, 2, 7], options, Token);
        Assert.Equal([2, 2], classifier.Features!.Values);
        Assert.Equal([0, 1, 1, 1, 2], classifier.Features.RowOffsets);
        Assert.Equal([2, 7, 2, 7], classifier.Targets!);
        Assert.Equal((31UL, Token), (classifier.Options!.Seed, classifier.Token));
        Assert.Equal((1, rule), (model.FeatureCount, model.LabelRule));
        Assert.Equal([2], model.Scaler.Scales);
        Assert.Same(classifier.Fitted, model.Model);

        // This model's log odds are the scaled feature. Its probabilities are deliberately not made from them.
        var x = Column([6, 0, -2]);
        Assert.Equal([3, 0, -1], model.PredictLogOdds(x));
        Assert.Equal([0.75, 0, 0.25], model.PredictProbabilities(x));
        Assert.Equal([7, 2, 2], model.PredictLabels(x));
        var output = new double[3];
        model.PredictLogOddsInto(x, output);
        Assert.Equal([3, 0, -1], output);
        model.PredictProbabilitiesInto(x, output);
        Assert.Equal([0.75, 0, 0.25], output);
        model.PredictLabelsInto(x, output);
        Assert.Equal([7, 2, 2], output);
    }

    [Fact]
    public void ThePenaltyActsOnScaledSlopes()
    {
        // The scaled values are 0 and 2, so the slope is ln 3 whatever the units were.
        var plan = SparsePipeline.Start(Transforms.ScaleSparse()).Then(Classifiers.Logistic(0.5 / Math.Log(3)));
        foreach (var largest in new[] { 2, 0.001, 1e6 })
        {
            var x = Column([0, largest]);
            var model = plan.Fit(x, [0, 1], cancellationToken: Token);
            Assert.Equal(1.0986122886681098, model.Model.Slopes[0], 1e-7);
            var probabilities = model.PredictProbabilities(x);
            Assert.Equal(0.25, probabilities[0], 1e-8);
            Assert.Equal(0.75, probabilities[1], 1e-8);
        }
    }

    [Fact]
    public void TheBaselineFollowsAScaler()
    {
        var plan = SparsePipeline.Start(Transforms.ScaleSparse()).Then(Classifiers.PositiveShare());
        var x = Column([1, 0, 0, 2]);
        Assert.Equal([0.25, 0.25, 0.25, 0.25], plan.Fit(x, [0, 0, 1, 0], cancellationToken: Token).PredictProbabilities(x));
    }

    [Fact]
    public void SelectBestComparesPenalties()
    {
        // Larger values make the label 1 more likely, but the fourth row does not fit that.
        var x = Column([0, 1, 0, 5, 2, 4, 0, 3, 6, 5]);
        double[] y = [0, 0, 0, 0, 0, 1, 0, 1, 1, 1];
        var pipeline = SparsePipeline.Start(Transforms.ScaleSparse());
        SparseClassificationPipeline<LogisticClassificationModel>[] plans =
            [.. new[] { 1e-3, 1, 1e3 }.Select(penalty => pipeline.Then(Classifiers.Logistic(penalty)))];
        var split = Splits.KFold(5, shuffle: false);
        var selection = Validation.SelectBest(plans, x, y, split, Metrics.LogLoss, BestScore.Smallest,
            cancellationToken: Token);
        double[] scores = [.. plans.Select(
            plan => Validation.CrossValidate(plan, x, y, split, Metrics.LogLoss, cancellationToken: Token).PooledScore)];
        Assert.Equal(scores.IndexOf(scores.Min()), selection.BestIndex);
        Assert.Equal(1, selection.BestIndex);
        Assert.Equal(plans[1].Fit(x, y, cancellationToken: Token).PredictLogOdds(x), selection.Model.PredictLogOdds(x));
    }

    [Fact]
    public void AModelWithReversedLabelsIsRefused()
    {
        var classifier = new Recorder(new LabelRule()) { ModelRule = new(0, 1) };
        var plan = SparsePipeline.Start(Transforms.ScaleSparse()).Then(classifier);
        Assert.Throws<InvalidOperationException>(() => plan.Fit(Column([1, 2]), [0, 1], cancellationToken: Token));
    }

    [Fact]
    public void InvalidInputsAreRefused()
    {
        var pipeline = SparsePipeline.Start(Transforms.ScaleSparse());
        Assert.Throws<ArgumentNullException>("classifier",
            () => pipeline.Then((ISparseBinaryClassifier<LogisticClassificationModel>)null!));
        Assert.Throws<ArgumentNullException>("pipeline", () => ((SparsePipeline)null!).Then(Classifiers.Logistic(1)));
        var classifier = new Recorder(new LabelRule());
        var plan = pipeline.Then(classifier);
        Assert.Throws<ArgumentNullException>("features", () => plan.Fit(null!, [0, 1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("features",
            () => plan.Fit(Column([1, double.NaN]), [0, 1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(Column([1, 2]), [0, 1, 1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(Column([1, 2]), [0, 3], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(Column([1, 2]), [1, 1], cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() => plan.Fit(Column([1, 2]), [0, 1], cancellationToken: new(true)));
        Assert.Null(classifier.Features);

        var model = plan.Fit(Column([1, 2]), [0, 1], cancellationToken: Token);
        var output = new double[1];
        Assert.Throws<ArgumentNullException>("features", () => model.PredictLabelsInto(null!, output));
        Assert.Throws<OverflowException>(() => model.PredictLogOdds(Column([double.MaxValue, 1])));

        // These check the destination before they scale a value.
        var large = Column([double.MaxValue, 1]);
        Assert.Throws<ArgumentException>("destination", () => model.PredictLogOddsInto(large, output));
        Assert.Throws<ArgumentException>("destination", () => model.PredictProbabilitiesInto(large, output));
        Assert.Throws<ArgumentException>("destination", () => model.PredictLabelsInto(large, output));
    }

    [Fact]
    public void ACancellationThatTheClassifierIgnoresStopsThePipeline()
    {
        Action<Recorder, CancellationToken>[] fits =
        [
            (classifier, token) => SparsePipeline.Start(Transforms.ScaleSparse()).Then(classifier)
                .Fit(Column([1, 2]), [0, 1], cancellationToken: token),
            (classifier, token) => TextPipeline.Start(Transforms.CountWords()).Then(classifier)
                .Fit(["a", "a a"], [0, 1], cancellationToken: token),
        ];
        foreach (var fit in fits)
        {
            using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
            var classifier = new Recorder(new LabelRule(), source.Cancel);
            Assert.Throws<OperationCanceledException>(() => fit(classifier, source.Token));
            Assert.NotNull(classifier.Fitted);
        }
    }

    private static SparseMatrix<double> Column(double[] values) =>
        SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(values, [values.Length, 1]));

    // Keeps what it gets.
    private sealed class Recorder(LabelRule rule, Action? afterFit = null) : ISparseBinaryClassifier<Recorder.Model>
    {
        public SparseMatrix<double>? Features { get; private set; }

        public double[]? Targets { get; private set; }

        public FitOptions? Options { get; private set; }

        public CancellationToken Token { get; private set; }

        public Model? Fitted { get; private set; }

        public LabelRule? ModelRule { get; init; }

        public LabelRule LabelRule => rule;

        public Model Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets, FitOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            (Features, Targets, Options, Token) = (features, targets.ToArray(), options, cancellationToken);
            Fitted = new Model(ModelRule ?? rule);
            afterFit?.Invoke();
            return Fitted;
        }

        internal sealed class Model(LabelRule rule) : ISparseBinaryClassificationModel
        {
            public int FeatureCount => 1;

            public LabelRule LabelRule => rule;

            public double[] PredictLogOdds(SparseMatrix<double> features) =>
                [.. Enumerable.Range(0, features.RowCount).Select(row => features[row, 0])];

            public double[] PredictProbabilities(SparseMatrix<double> features) =>
                [.. PredictLogOdds(features).Select(x => Math.Abs(x) / 4)];

            public double[] PredictLabels(SparseMatrix<double> features) =>
                [.. PredictProbabilities(features).Select(p => p > rule.Threshold ? rule.PositiveLabel : rule.NegativeLabel)];

            public void PredictLogOddsInto(SparseMatrix<double> features, Span<double> destination) =>
                PredictLogOdds(features).CopyTo(destination);

            public void PredictProbabilitiesInto(SparseMatrix<double> features, Span<double> destination) =>
                PredictProbabilities(features).CopyTo(destination);

            public void PredictLabelsInto(SparseMatrix<double> features, Span<double> destination) =>
                PredictLabels(features).CopyTo(destination);
        }
    }
}
