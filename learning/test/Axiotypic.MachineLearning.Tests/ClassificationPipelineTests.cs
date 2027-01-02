// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class ClassificationPipelineTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheClassifierSeesStandardizedFeaturesAndItsOwnLabels()
    {
        // The mean is 4 and the population standard deviation is 2.
        var rule = new LabelRule(positiveLabel: 7, negativeLabel: 2, threshold: 0.3);
        var classifier = new Recorder(rule);
        var plan = Pipeline.Start(Transforms.Standardize()).Then(classifier);
        Assert.Same(rule, plan.LabelRule);
        var options = new FitOptions { Seed = 31 };
        var model = plan.Fit(Column([2, 6, 6, 2]), [2, 7, 2, 7], options, Token);
        Assert.Equal([-1, 1, 1, -1], classifier.Features!);
        Assert.Equal([2, 7, 2, 7], classifier.Targets!);
        Assert.Equal(31UL, classifier.Seed);
        Assert.Equal((1, rule), (model.FeatureCount, model.LabelRule));
        Assert.Equal((4, 2), (model.Standardizer.Means[0], model.Standardizer.Scales[0]));

        // This model's log odds are the standardized feature. Its probabilities are deliberately not made from them.
        var x = Column([10, 4, 2]);
        Assert.Equal([3, 0, -1], model.PredictLogOdds(x));
        Assert.Equal([0.75, 0, 0.25], model.PredictProbabilities(x));
        Assert.Equal([7, 2, 2], model.PredictLabels(x));
        var output = new double[3];
        model.PredictProbabilitiesInto(x.AsReadOnlyTensorSpan(), output);
        Assert.Equal([0.75, 0, 0.25], output);
    }

    [Fact]
    public void ThePenaltyActsOnStandardizedSlopes()
    {
        // The standardized values are −1 and 1, so the slope is ln 3 as in the test of the classifier alone.
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.Logistic(0.5 / Math.Log(3)));
        foreach (var (center, scale) in new[] { (0.0, 1.0), (100, 0.001), (-5, 1e6) })
        {
            var x = Column([center - scale, center + scale]);
            var model = plan.Fit(x, [0, 1], cancellationToken: Token);
            Assert.Equal(1.0986122886681098, model.Model.Slopes[0], 1e-7);
            var probabilities = model.PredictProbabilities(x);
            Assert.Equal(0.25, probabilities[0], 1e-8);
            Assert.Equal(0.75, probabilities[1], 1e-8);
        }
    }

    [Fact]
    public void AModelWithReversedLabelsIsRefused()
    {
        var classifier = new Recorder(new LabelRule()) { ModelRule = new(0, 1) };
        var plan = Pipeline.Start(Transforms.Standardize()).Then(classifier);
        Assert.Throws<InvalidOperationException>(() => plan.Fit(Column([1, 2]), [0, 1], cancellationToken: Token));
    }

    [Fact]
    public void InvalidInputsAreRefused()
    {
        var pipeline = Pipeline.Start(Transforms.Standardize());
        Assert.Throws<ArgumentNullException>("classifier", () => pipeline.Then((IBinaryClassifier<LogisticClassificationModel>)null!));
        Assert.Throws<ArgumentNullException>("pipeline", () => ((Pipeline)null!).Then(Classifiers.Logistic(1)));
        var plan = pipeline.Then(Classifiers.Logistic(1));
        Assert.Throws<ArgumentException>("features", () => plan.Fit(Column([1, double.NaN]), [0, 1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(Column([1, 2]), [1, 1], cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() => plan.Fit(Column([1, 2]), [0, 1], cancellationToken: new(true)));
    }

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);

    // Keeps what it gets.
    private sealed class Recorder(LabelRule rule) : BinaryClassifier<Recorder.Model>(rule)
    {
        public double[]? Features { get; private set; }

        public double[]? Targets { get; private set; }

        public ulong? Seed { get; private set; }

        public LabelRule? ModelRule { get; init; }

        protected override Model FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
            FitOptions options, CancellationToken cancellationToken)
        {
            Features = new double[targets.Length];
            features.FlattenTo(Features);
            Targets = [.. targets.ToArray().Select(t => t == 1 ? LabelRule.PositiveLabel : LabelRule.NegativeLabel)];
            Seed = options.Seed;
            return new Model(ModelRule ?? LabelRule);
        }

        internal sealed class Model(LabelRule rule) : BinaryClassificationModel(1, rule)
        {
            protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
                features.FlattenTo(destination);

            protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features,
                Span<double> destination)
            {
                features.FlattenTo(destination);
                TensorPrimitives.Abs(destination, destination);
                TensorPrimitives.Divide(destination, 4, destination);
            }
        }
    }
}
