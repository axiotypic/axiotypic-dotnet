// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

public sealed class RidgeConditionTests
{
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(false)]
    [InlineData(true)]
    public void GrowthAboveTheDiagonalCanCorruptEvenLargeSlopes(bool penalizeIntercept)
    {
        const int count = 45;
        var data = new double[2 * count * count];
        var targets = new double[2 * count];
        for (var i = 0; i < count; i++)
        {
            var diagonal = Math.ScaleB(i % 2 == 0 ? 1.75 : 1.25, 60 - i / 2);
            for (var j = i; j < count; j++)
            {
                var value = i == j ? diagonal : -11 * diagonal / 16;
                data[2 * i * count + j] = value;
                data[(2 * i + 1) * count + j] = -value;
                targets[2 * i] += value;
            }

            targets[2 * i + 1] = -targets[2 * i];
        }

        var features = new ReadOnlyTensorSpan<double>(data, [2 * count, count]);
        var model = Regressors.Ridge(1, penalizeIntercept).FitSpan(features, targets,
            cancellationToken: TestContext.Current.CancellationToken);

        // The paired rows force a zero intercept. Unit slopes fit every target
        // exactly, so the penalty at the optimum cannot exceed their loss.
        Assert.Equal(0, model.Intercept);
        Assert.InRange(TensorPrimitives.Dot(model.Slopes, model.Slopes), 0, count);

        // With B the even rows, 2BᵀB(1 − w) = w. Apply the two inverses
        // to w to check each slope without subtracting huge fitted values.
        var evenRows = new ReadOnlyTensorSpan<double>(data, [count, count], [2 * count, 1]);
        var correction = new double[count];
        Triangular.Solve(evenRows, model.Slopes, correction, Triangle.Upper, transpose: true);
        Triangular.Solve(evenRows, correction, correction, Triangle.Upper);
        for (var i = 0; i < count; i++)
        {
            Assert.Equal(1, model.Slopes[i] + correction[i] / 2, 1e-12);
        }
    }
}
