// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics.Optimization;

public sealed class StochasticOptimizerReferenceTests
{
    private static readonly JsonElement s_data = ReferenceFile.Load("stochastic_optimizers.json");

    public static TheoryData<string> Trajectories => ReferenceFile.Names(s_data.GetProperty("cases"));

    [Theory]
    [MemberData(nameof(Trajectories))]
    public void EveryBatchMatchesNumPyAndSciPy(string name)
    {
        var entry = ReferenceFile.Find(s_data.GetProperty("cases"), name);
        if (entry.GetProperty("single").GetBoolean())
        {
            Check<float>(entry, 2e-6);
        }
        else
        {
            Check<double>(entry, 3e-14);
        }
    }

    private static void Check<T>(JsonElement entry, double tolerance) where T : struct, IFloatingPointIeee754<T>
    {
        var rule = entry.GetProperty("method").GetString() switch
        {
            "sgd" => Optimizers.Sgd(0.05),
            "momentum" => Optimizers.Sgd(0.05, 0.8),
            "adam" => Optimizers.Adam(0.05),
            _ => throw new InvalidOperationException(),
        };
        var initial = Array.ConvertAll(ReferenceFile.Doubles(s_data.GetProperty("start")), T.CreateChecked);
        var state = rule.Start<T>(initial, [new(2), new(1, Frozen: true), new(1)]);
        var features = s_data.GetProperty("features").EnumerateArray().Select(ReferenceFile.Doubles).ToArray();
        var logistic = entry.GetProperty("logistic").GetBoolean();
        var y = ReferenceFile.Doubles(s_data.GetProperty(logistic ? "labels" : "response"));
        var steps = entry.GetProperty("steps");
        var iteration = 0;
        foreach (var batch in s_data.GetProperty("batches").EnumerateArray())
        {
            var rows = batch.EnumerateArray().Select(x => x.GetInt32()).ToArray();
            var values = rows.SelectMany(i => features[i]).Select(T.CreateChecked).ToArray();
            var matrix = new ReadOnlyTensorSpan<T>(values, [rows.Length, initial.Length]);
            var residual = new T[rows.Length];
            Matrix.MultiplyVector(matrix, state.Parameters, residual);
            if (logistic)
            {
                var labels = rows.Select(i => (int)y[i]).ToArray();
                Losses.BinaryCrossEntropyFromLogits<T>(residual, labels, residual);
            }
            else
            {
                var targets = rows.Select(i => T.CreateChecked(y[i])).ToArray();
                Losses.HalfSquaredError<T>(residual, targets, residual);
            }

            var gradient = new T[initial.Length];
            Matrix.MultiplyVector(matrix, residual, gradient, T.One, T.Zero, transpose: true);
            var norm = state.Step(gradient, learningRate: iteration < 3 ? null : 0.0125, maxGradientNorm: 0.25);
            var expected = steps[iteration++];
            Assert.Equal(expected.GetProperty("norm").GetDouble(), norm, tolerance);
            var point = ReferenceFile.Doubles(expected.GetProperty("point"));
            for (var j = 0; j < initial.Length; j++)
            {
                Assert.Equal(point[j], double.CreateChecked(state.Parameters[j]), tolerance);
            }

            Assert.Equal(initial[2], state.Parameters[2]);
            Assert.Equal(iteration, state.StepCount);
        }

        Assert.Equal(steps.GetArrayLength(), iteration);
    }
}
