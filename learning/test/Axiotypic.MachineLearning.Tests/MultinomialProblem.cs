// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

// A problem whose exact fit ReferenceValues/multinomial.py worked out.
internal sealed record MultinomialProblem(Tensor<double> Features, string[] Targets, ClassLabels Classes, double Penalty,
    double[] Intercepts, double[] Slopes, double[] Probabilities, double Objective, JsonElement Json)
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("multinomial.json");
    private static readonly JsonElement s_problems = s_reference.GetProperty("problems");

    internal static TheoryData<string> Names => ReferenceFile.Names(s_problems);

    // How far the loss changes from a starting point.
    internal static JsonElement LossChanges => s_reference.GetProperty("loss_changes");

    internal double[] Doubles(string property) => ReferenceFile.Doubles(Json.GetProperty(property));

    internal static MultinomialProblem Read(string name)
    {
        var json = ReferenceFile.Find(s_problems, name);
        double[] Doubles(string property) => ReferenceFile.Doubles(json.GetProperty(property));
        var classes = new ClassLabels([.. Enumerable.Range(0, json.GetProperty("classes").GetInt32()).Select(k => $"class {k}")]);
        string[] targets = [.. json.GetProperty("targets").EnumerateArray().Select(target => classes.Labels[target.GetInt32()])];
        var features = Tensor.Create(Doubles("features"), [targets.Length, json.GetProperty("columns").GetInt32()]);
        return new(features, targets, classes, json.GetProperty("penalty").GetDouble(), Doubles("intercepts"),
            Doubles("slopes"), Doubles("probabilities"), json.GetProperty("objective").GetDouble(), json);
    }

    // The root mean square over the rows of half the sum of the absolute differences.
    internal static double RootMeanSquare(double[] exact, Tensor<double> probabilities)
    {
        var values = Values(probabilities.AsReadOnlyTensorSpan());
        var classes = (int)probabilities.Lengths[1];
        Assert.Equal(exact.Length, values.Length);
        var distances = exact.Zip(values, (a, b) => Math.Abs(a - b)).Chunk(classes).Select(row => row.Sum() / 2);
        return Math.Sqrt(distances.Average(distance => distance * distance));
    }

    internal static double[] Values(ReadOnlyTensorSpan<double> matrix)
    {
        var values = new double[matrix.FlattenedLength];
        matrix.FlattenTo(values);
        return values;
    }

    internal static void AssertClose(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual, double tolerance)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], tolerance);
        }
    }
}
