// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.MachineLearning.Trees;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.Explainability;

public sealed class FittedModelTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    public void OnlyProbabilitiesMustBeInTheUnitInterval(double invalid)
    {
        var model = new UncheckedClassifier();
        var reference = Tensor.Create<double>([0, 1], [2, 1]);
        var rows = Tensor.Create<double>([1, invalid], [2, 1]);
        var exact = Assert.Throws<ArithmeticException>(() =>
            Shap.ExactBinary(model, reference, rows, ShapOutput.Probability, cancellationToken: Token));
        var sampled = Assert.Throws<ArithmeticException>(() =>
            Shap.PermutationBinary(model, reference, rows, ShapOutput.Probability, 2, 42, cancellationToken: Token));
        Assert.Contains("query row 1", exact.Message, StringComparison.Ordinal);
        Assert.Contains("query row 1", sampled.Message, StringComparison.Ordinal);
        var result = Shap.ExactBinary(model, reference, rows, ShapOutput.LogOdds, cancellationToken: Token);
        Assert.Equal(invalid, result.Predictions[1]);
    }

    private sealed class UncheckedClassifier() : BinaryClassificationModel(1, new LabelRule())
    {
        protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        {
            for (var row = 0; row < destination.Length; row++)
            {
                destination[row] = features[row, 0];
            }
        }

        protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
            PredictLogOddsCore(features, destination);
    }

    [Fact]
    public void StandardizedRidgeUsesTheFittedCentersAndScales()
    {
        var reference = Tensor.Create<double>([8, 1, 8, 7, 12, 1, 12, 7], [4, 2]);
        var rows = Tensor.Create<double>([12, 7, 8, 7], [2, 2]);
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty: 1));
        var model = plan.Fit(reference, [2, 4, 5, 15], cancellationToken: Token);
        var result = Shap.Exact(model, reference, rows, cancellationToken: Token);

        // The standardized columns are orthogonal, each with sum of squares 4. The penalty adds 1.
        Assert.Equal(6.5, result.BaseValue, 1e-12);
        Assert.Equal(14.0 / 5, result.Values[0, 0], 1e-12);
        Assert.Equal(12.0 / 5, result.Values[0, 1], 1e-12);
        Assert.Equal(11.7, result.Predictions[0], 1e-12);
        Assert.Equal(-2.8, result.Values[1, 0], 1e-12);
        Assert.Equal(2.4, result.Values[1, 1], 1e-12);
        Assert.Equal(ShapMethod.Exact, result.Method);
        Assert.Equal(ShapOutput.Prediction, result.Output);
        Assert.Null(result.PositiveLabel);
        Assert.Equal(4, result.ReferenceCount);
        CheckPredictions(result, model.Predict(rows));
    }

    [Fact]
    public void GaussianProcessExplainsThePredictiveMeanOnNewRows()
    {
        var x = Tensor.Create<double>([-2, 0, 1], [3, 1]);
        var kernel = Kernels.SquaredExponential(variance: 1, lengthScale: 1);
        var model = GaussianProcessRegressors.Exact(kernel, noiseVariance: 0.1)
            .Fit(x, [1, -2, 4], cancellationToken: Token);
        var reference = Tensor.Create<double>([-1, 0], [2, 1]);
        var rows = Tensor.Create<double>([-0.5, 2], [2, 1]);
        var result = Shap.Exact(model, reference, rows, cancellationToken: Token);
        Assert.Equal(model.Predict(reference).Average(), result.BaseValue, 1e-12);
        CheckPredictions(result, model.Predict(rows));
    }

    [Fact]
    public void TheTreeRoutesRealMissingValuesInBothReferenceAndQueryRows()
    {
        var x = Tensor.Create<double>([1, 2, 3, 4, double.NaN, double.NaN], [6, 1]);
        var model = TreeRegressors.RegressionTree(maxLeaves: 2)
            .Fit(x, [0, 0, 10, 10, 10, 10], cancellationToken: Token);
        var reference = Tensor.Create<double>([1, double.NaN], [2, 1]);
        var rows = Tensor.Create<double>([double.NaN, 1], [2, 1]);
        var result = Shap.Exact(model, reference, rows, cancellationToken: Token);
        Assert.Equal(5, result.BaseValue);
        Assert.Equal(5, result.Values[0, 0]);
        Assert.Equal(-5, result.Values[1, 0]);
        CheckPredictions(result, model.Predict(rows));
    }

    [Theory]
    [InlineData(ShapOutput.Probability)]
    [InlineData(ShapOutput.LogOdds)]
    public void TheClassifierAveragesOnTheSelectedScaleForItsPositiveLabel(ShapOutput output)
    {
        var x = Tensor.Create<double>([1, 1, 2, 0, 3, 2, 4, 1], [4, 2]);
        var rule = new LabelRule(positiveLabel: 2, negativeLabel: 7, threshold: 0.9);
        var model = Classifiers.Logistic(1, rule).Fit(x, [2, 7, 7, 7], cancellationToken: Token);
        var rows = Tensor.Create<double>([0, 2, 4, 0], [2, 2]);
        var result = Shap.ExactBinary(model, x, rows, output, cancellationToken: Token);
        double[] Score(Tensor<double> data) =>
            output == ShapOutput.Probability ? model.PredictProbabilities(data) : model.PredictLogOdds(data);

        Assert.Equal(output, result.Output);
        Assert.Equal(2, result.PositiveLabel);
        Assert.Equal(Score(x).Average(), result.BaseValue, 1e-12);
        CheckPredictions(result, Score(rows));
    }

    [Fact]
    public void ASteepClassifierCanExplainProbabilityButRejectsInfiniteLogOdds()
    {
        var x = Tensor.Create<double>([-1, 1], [2, 1]);
        var model = Classifiers.Logistic(1e-9).Fit(x, [0, 1], cancellationToken: Token);
        var rows = Tensor.Create<double>([1, 1e308], [2, 1]);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Shap.ExactBinary(model, x, rows, ShapOutput.Prediction, cancellationToken: Token));
        var error = Assert.Throws<ArithmeticException>(() =>
            Shap.ExactBinary(model, x, rows, ShapOutput.LogOdds, cancellationToken: Token));
        Assert.Contains("query row 1", error.Message, StringComparison.Ordinal);
        var result = Shap.ExactBinary(model, x, rows, ShapOutput.Probability, cancellationToken: Token);
        Assert.Equal(1, result.Predictions[1]);
        CheckPredictions(result, model.PredictProbabilities(rows));
    }

    private static void CheckPredictions(ShapResult result, double[] expected)
    {
        Assert.Equal(expected.Length, result.Predictions.Length);
        var values = result.Values;
        for (var row = 0; row < expected.Length; row++)
        {
            var sum = result.BaseValue;
            for (var input = 0; input < result.InputCount; input++)
            {
                sum += values[row, input];
            }

            Assert.Equal(expected[row], result.Predictions[row], 1e-12);
            Assert.Equal(expected[row], sum, 1e-12);
        }
    }
}
