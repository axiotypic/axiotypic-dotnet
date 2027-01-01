// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>Checks the loops over <c>Predict</c> in the package guide. ShapTests.fs has the same examples in F#.</summary>
public sealed class GuideExampleTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ShufflingAColumnRaisesTheErrorOfAModelThatUsesIt()
    {
        var (_, model) = Ridge();
        var heldOut = Tensor.Create<double>([8, 3, 9, 6, 10, 2, 11, 7, 12, 4, 9, 1], [6, 2]);
        double[] outcomes = [3, 7, 5, 12, 10, 3];
        Assert.Equal(0.772, Metrics.RootMeanSquaredError(outcomes, model.Predict(heldOut)), 5e-4);
        Assert.Equal(2.55, Rise(model, 0), 5e-3);
        Assert.Equal(1.85, Rise(model, 1), 5e-3);

        // A column that the model ignores changes nothing.
        Assert.Equal(0, Rise(new TestRegressor(2, row => row[1]), 0));

        double Rise(IRegressionModel fitted, int column)
        {
            var random = new Philox(42);
            var error = Metrics.RootMeanSquaredError(outcomes, fitted.Predict(heldOut));
            var mixed = Tensor.Create(heldOut.ToArray(), [6, 2]);
            var total = 0.0;
            for (var shuffle = 0; shuffle < 5; shuffle++)
            {
                var order = Enumerable.Range(0, outcomes.Length).ToArray();
                random.Shuffle(order.AsSpan());
                for (var row = 0; row < order.Length; row++)
                {
                    mixed[row, column] = heldOut[order[row], column];
                }

                total += Metrics.RootMeanSquaredError(outcomes, fitted.Predict(mixed)) - error;
            }

            return total / 5;
        }
    }

    [Fact]
    public void MovingOneInputMovesEveryPredictionOfAnAdditiveModelByTheSameAmount()
    {
        var (reference, model) = Ridge();
        AssertClose([1.3, 6.1, 1.3, 6.1], PredictAt(model, reference, 8));
        AssertClose([6.9, 11.7, 6.9, 11.7], PredictAt(model, reference, 12));
    }

    [Fact]
    public void AShapValueHoldsHalfOfAnEffectThatTwoInputsShare()
    {
        // The model predicts 2x in group 1 and -2x in group 0. In the reference x averages 0 in both groups.
        var model = new TestRegressor(2, row => (row[1] == 1 ? 2 : -2) * row[0]);
        var reference = Tensor.Create<double>([-0.8, 0, 0.8, 0, -0.8, 1, 0.8, 1], [4, 2]);
        var result = Shap.Exact(model, reference, Tensor.Create<double>([0.8, 1], [1, 2]), cancellationToken: Token);
        Assert.Equal(1.6, result.Predictions[0], 1e-15);
        Assert.Equal(0, result.BaseValue, 1e-15);
        AssertClose([0.8, 0.8], result.GetValues(0).ToArray());

        // The average curve is flat, but the prediction of every row moves.
        var (low, high) = (PredictAt(model, reference, -0.8), PredictAt(model, reference, 0.8));
        Assert.Equal(low.Average(), high.Average(), 1e-15);
        AssertClose([-3.2, -3.2, 3.2, 3.2], [.. high.Zip(low, (after, before) => after - before)]);
    }

    private static (Tensor<double> Reference, IRegressionModel Model) Ridge()
    {
        var reference = Tensor.Create<double>([8, 1, 8, 7, 12, 1, 12, 7], [4, 2]);
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty: 1));
        return (reference, plan.Fit(reference, [2, 4, 5, 15], cancellationToken: Token));
    }

    private static double[] PredictAt(IRegressionModel model, Tensor<double> reference, double value)
    {
        var changed = Tensor.Create(reference.ToArray(), [4, 2]);
        for (var row = 0; row < 4; row++)
        {
            changed[row, 0] = value;
        }

        return model.Predict(changed);
    }

    private static void AssertClose(double[] expected, double[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        Assert.All(expected.Zip(actual), pair => Assert.Equal(pair.First, pair.Second, 1e-12));
    }
}
