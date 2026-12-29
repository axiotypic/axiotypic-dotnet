// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning.Explainability;

public sealed class ReferenceTests
{
    private const double Tolerance = 5.5e-13;
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static JsonElement Cases => ReferenceFile.Load("exact.json").GetProperty("cases");
    public static TheoryData<string> Names => ReferenceFile.Names(Cases);

    [Theory]
    [MemberData(nameof(Names))]
    public void MatchesPythonExactExplainer(string name)
    {
        var example = ReferenceFile.Find(Cases, name);
        var reference = Matrix(example.GetProperty("reference"));
        var rows = Matrix(example.GetProperty("rows"));
        int[][] groups = [.. example.GetProperty("groups").EnumerateArray()
            .Select(group => group.EnumerateArray().Select(column => column.GetInt32()).ToArray())];

        // With seed 4 the first three orders and their reverses cover all six orders for three
        // inputs. For two inputs each pair already covers both. This removes sampling error.
        const int pairs = 3;
        const ulong seed = 4;
        if (name == "probability")
        {
            var classifier = new Logistic();
            Check(Shap.ExactBinary(classifier, reference, rows, ShapOutput.Probability, groups, cancellationToken: Token));
            Check(Shap.PermutationBinary(classifier, reference, rows, ShapOutput.Probability, pairs, seed, groups,
                cancellationToken: Token));
            return;
        }

        IRegressionModel model = name switch
        {
            "linear" => Regressors.OrdinaryLeastSquares().Fit(
                Tensor.Create<double>([0, 0, 0, 2, 2, 0, 2, 2], [4, 2]), [5, -1, 9, 3], cancellationToken: Token),
            "product" => new TestRegressor(3, x => x[0] * x[1] * x[2]),
            "grouped" => new TestRegressor(4, x => x[0] * x[1] * x[3] + x[2] * (x[1] - 2 * x[3]) + 3 * x[0] * x[2]),
            _ => throw new InvalidOperationException(name),
        };
        Check(Shap.Exact(model, reference, rows, groups, cancellationToken: Token));
        Check(Shap.Permutation(model, reference, rows, pairs, seed, groups, cancellationToken: Token));
        if (name == "linear")
        {
            Check(Shap.Linear(model, reference, rows, groups, cancellationToken: Token));
        }

        void Check(ShapResult result)
        {
            Assert.Equal(groups.Length, result.InputCount);
            Assert.Equal(example.GetProperty("reference").GetArrayLength(), result.ReferenceCount);
            for (var i = 0; i < groups.Length; i++)
            {
                Assert.Equal(groups[i], result.GetColumns(i).ToArray());
            }

            var baseline = Difference(example.GetProperty("baseValue").GetDouble(), result.BaseValue);
            var predictions = ReferenceFile.Doubles(example.GetProperty("predictions"));
            var values = example.GetProperty("values");
            Assert.Equal(predictions.Length, result.Predictions.Length);
            Assert.Equal(predictions.Length, values.GetArrayLength());
            double prediction = 0, contribution = 0;
            for (var row = 0; row < predictions.Length; row++)
            {
                prediction = Math.Max(prediction, Difference(predictions[row], result.Predictions[row]));
                var expected = ReferenceFile.Doubles(values[row]);
                Assert.Equal(result.InputCount, expected.Length);
                for (var i = 0; i < expected.Length; i++)
                {
                    contribution = Math.Max(contribution, Difference(expected[i], result.Values[row, i]));
                }
            }

            TestContext.Current.TestOutputHelper?.WriteLine(
                $"{name} {result.Method} maximum errors: base {baseline:E6}, prediction {prediction:E6}, contribution {contribution:E6}");
        }
    }

    private static double Difference(double expected, double actual)
    {
        Assert.Equal(expected, actual, Tolerance);
        return Math.Abs(expected - actual);
    }

    private static Tensor<double> Matrix(JsonElement rows) => Tensor.Create(
        rows.EnumerateArray().SelectMany(ReferenceFile.Doubles).ToArray(), [rows.GetArrayLength(), rows[0].GetArrayLength()]);

    private sealed class Logistic() : BinaryClassificationModel(3, new LabelRule(1, 0))
    {
        protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        {
            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = -0.45 + 0.3 * features[i, 0] - 0.7 * features[i, 1] + 0.55 * features[i, 2];
            }
        }
    }
}
