// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class MulticlassPipelineTests
{
    private static readonly ClassLabels s_classes = new("low", "mid", "high");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheClassifierSeesStandardizedFeaturesAndTheLabels()
    {
        // The mean is 4 and the population standard deviation is 2.
        var classifier = new Recorder();
        var plan = Pipeline.Start(Transforms.Standardize()).Then(classifier);
        Assert.Same(s_classes, plan.Classes);
        Assert.True(plan.AcceptsWeights);
        Assert.False(plan.AcceptsMissingFeatures);
        var model = plan.Fit(Column(2, 6, 6, 2), ["high", "low", "mid", "high"], new FitOptions { Seed = 31 }, Token);
        Assert.Equal([-1, 1, 1, -1], classifier.Features!);
        Assert.Equal(["high", "low", "mid", "high"], classifier.Labels!);
        Assert.Null(classifier.Weights);
        Assert.Equal(31UL, classifier.Seed);
        Assert.Same(s_classes, model.Classes);
        Assert.Equal((1, 4.0, 2.0), (model.FeatureCount, model.Standardizer.Means[0], model.Standardizer.Scales[0]));

        // This model gives "low" and "high" one half plus and minus an eighth of the standardized feature.
        var x = Column(10, 4, 0);
        Assert.Equal([0.875, 0, 0.125, 0.5, 0, 0.5, 0.25, 0, 0.75], model.PredictProbabilities(x).ToArray());
        Assert.Equal(["low", "low", "high"], model.PredictLabels(x));
        var output = new double[9];
        model.PredictProbabilitiesInto(x.AsReadOnlyTensorSpan(), output);
        Assert.Equal([0.875, 0, 0.125, 0.5, 0, 0.5, 0.25, 0, 0.75], output);
    }

    [Fact]
    public void WeightsReachTheScalesAndTheClassifier()
    {
        // The row with weight 0 changes nothing. The weighted mean of the others is 3 and their variance is 3.
        var classifier = new Recorder();
        var plan = Pipeline.Start(Transforms.Standardize()).Then(classifier);
        var model = plan.FitWeighted(Column(2, 1000, 6, 2), ["low", "low", "mid", "high"], [1, 0, 1, 2], null, Token);
        Assert.Equal(3, model.Standardizer.Means[0], 1e-15);
        Assert.Equal(Math.Sqrt(3), model.Standardizer.Scales[0], 1e-15);
        Assert.Equal(["low", "mid", "high"], classifier.Labels!);
        Assert.Equal([1, 1, 2], classifier.Weights!);

        var unweighted = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.MultinomialLogistic(s_classes, 1));
        Assert.False(unweighted.AcceptsWeights);
        var error = Assert.Throws<NotSupportedException>(() =>
            unweighted.FitWeighted(Column(1, 2, 3), ["low", "mid", "high"], [1, 2, 1], null, Token));
        Assert.Contains("'MultinomialLogisticClassifier' does not support row weights", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePenaltyDoesNotDependOnTheUnits()
    {
        double[] x = [1, 2, 3, 4, 5, 6];
        string[] y = ["low", "low", "mid", "high", "mid", "high"];
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.MultinomialLogistic(s_classes, 0.5));
        var expected = plan.Fit(Column(x), y, cancellationToken: Token);
        foreach (var (center, scale) in new[] { (0.0, 0.001), (100, 1), (-5, 1e6) })
        {
            double[] other = [.. x.Select(value => center + (scale * value))];
            var actual = plan.Fit(Column(other), y, cancellationToken: Token);
            for (var k = 0; k < 3; k++)
            {
                Assert.Equal(expected.Model.Slopes[k, 0], actual.Model.Slopes[k, 0], 1e-7);
            }

            Assert.All(expected.PredictProbabilities(Column(x)).ToArray().Zip(actual.PredictProbabilities(Column(other)).ToArray()),
                pair => Assert.Equal(pair.First, pair.Second, 1e-7));
        }
    }

    [Fact]
    public void AModelWithClassesInAnotherOrderIsRefused()
    {
        var classifier = new Recorder { ModelClasses = new("high", "mid", "low") };
        var plan = Pipeline.Start(Transforms.Standardize()).Then(classifier);
        Assert.Throws<InvalidOperationException>(() =>
            plan.Fit(Column(1, 2, 3), ["low", "mid", "high"], cancellationToken: Token));
    }

    [Fact]
    public void InvalidInputsAreRefused()
    {
        var pipeline = Pipeline.Start(Transforms.Standardize());
        Assert.Throws<ArgumentNullException>("multiclassClassifier", () =>
            pipeline.Then((IMulticlassClassifier<ClassShareClassificationModel>)null!));
        Assert.Throws<ArgumentNullException>("pipeline", () => ((Pipeline)null!).Then(Classifiers.ClassShares(s_classes)));
        var plan = pipeline.Then(Classifiers.ClassShares(s_classes));
        string[] y = ["low", "mid", "high"];
        Assert.Throws<ArgumentException>("features", () => plan.Fit(Column(1, double.NaN, 3), y, cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(Column(1, 2, 3), ["low", "mid", "mid"], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(Column(1, 2, 3), ["low", "mid", "top"], cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() => plan.Fit(Column(1, 2, 3), y, cancellationToken: new(true)));
        var model = plan.Fit(Column(1, 2, 3), y, cancellationToken: Token);
        Assert.Throws<ArgumentException>("features", () => model.PredictProbabilities(Tensor.Create<double>([1, 2], [1, 2])));
        Assert.Throws<ArgumentException>("features", () => model.PredictLabels(Column(double.NaN)));
    }

    private static Tensor<double> Column(params double[] values) => Tensor.Create(values, [values.Length, 1]);

    // Keeps what it gets. Its model reads one feature.
    private sealed class Recorder : MulticlassClassifier<Recorder.Model>
    {
        internal Recorder() : base(s_classes)
        {
        }

        public override bool AcceptsWeights => true;

        public double[]? Features { get; private set; }

        public string[]? Labels { get; private set; }

        public double[]? Weights { get; private set; }

        public ulong? Seed { get; private set; }

        public ClassLabels? ModelClasses { get; init; }

        protected override Model FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
            FitOptions options, CancellationToken cancellationToken)
        {
            Features = new double[targets.Length];
            features.FlattenTo(Features);
            Labels = [.. targets.ToArray().Select(position => Classes.Labels[position])];
            Seed = options.Seed;
            return new Model(ModelClasses ?? Classes);
        }

        protected override Model FitWeightedCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
            ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
        {
            Weights = weights.ToArray();
            return FitCore(features, targets, options, cancellationToken);
        }

        internal sealed class Model(ClassLabels classes) : MulticlassClassificationModel(1, classes)
        {
            protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
            {
                for (var row = 0; row < features.Lengths[0]; row++)
                {
                    var part = features[row, 0] / 8;
                    destination[3 * row] = 0.5 + part;
                    destination[(3 * row) + 1] = 0;
                    destination[(3 * row) + 2] = 0.5 - part;
                }
            }
        }
    }
}
