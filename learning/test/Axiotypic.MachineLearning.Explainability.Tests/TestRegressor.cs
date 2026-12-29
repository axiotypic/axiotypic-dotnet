// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Explainability;

// A row function with a record of every prediction call, including partial batches.
internal sealed class TestRegressor(int width, Func<double[], double> score) : IRegressionModel
{
    internal List<int> Batches { get; } = [];

    public int FeatureCount => width;

    public double[] Predict(Tensor<double> features)
    {
        var result = new double[features.Lengths[0]];
        PredictInto(features.AsReadOnlyTensorSpan(), result);
        return result;
    }

    public void PredictInto(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        Assert.Equal(destination.Length, (int)features.Lengths[0]);
        Assert.Equal(width, (int)features.Lengths[1]);
        lock (Batches)
        {
            Batches.Add(destination.Length);
        }

        var values = new double[width];
        for (var row = 0; row < destination.Length; row++)
        {
            for (var column = 0; column < width; column++)
            {
                values[column] = features[row, column];
            }

            destination[row] = score(values);
        }
    }
}
