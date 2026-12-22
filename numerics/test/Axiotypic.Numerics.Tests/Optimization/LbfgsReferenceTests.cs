// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Optimization;

public sealed class LbfgsReferenceTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("lbfgs.json");

    public static TheoryData<string> RosenbrockCases => ReferenceFile.Names(s_reference.GetProperty("rosenbrock"));

    public static TheoryData<string> LeastSquaresCases => ReferenceFile.Names(s_reference.GetProperty("leastSquares"));

    [Theory]
    [MemberData(nameof(RosenbrockCases))]
    public void ChainedRosenbrockMatchesSciPy(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("rosenbrock"), name);
        var start = ReferenceFile.Doubles(entry.GetProperty("start"));
        var result = Lbfgs.Minimize(Rosenbrock, start);
        AssertSolution(entry, result, 1e-6);
        foreach (var coordinate in result.Point.Span)
        {
            Assert.Equal(1, coordinate, 5e-6);
        }
    }

    [Theory]
    [MemberData(nameof(LeastSquaresCases))]
    public void LeastSquaresFromZeroMatchesSciPyAndNumPyMinimumNormSolution(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("leastSquares"), name);
        var start = ReferenceFile.Doubles(entry.GetProperty("start"));
        var design = entry.GetProperty("matrix").EnumerateArray().Select(ReferenceFile.Doubles).ToArray();
        var response = ReferenceFile.Doubles(entry.GetProperty("response"));
        var result = Lbfgs.Minimize(Loss, start, new() { GradientTolerance = 1e-8 });
        AssertSolution(entry, result, 1e-8);
        var expected = ReferenceFile.Doubles(entry.GetProperty("numpyPoint"));
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], result.Point.Span[i], 1e-7);
        }

        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            gradient.Clear();
            var loss = 0.0;
            for (var i = 0; i < design.Length; i++)
            {
                var residual = -response[i];
                for (var j = 0; j < point.Length; j++)
                {
                    residual += design[i][j] * point[j];
                }

                loss += residual * residual;
                for (var j = 0; j < point.Length; j++)
                {
                    gradient[j] += residual * design[i][j];
                }
            }

            return loss / 2;
        }
    }

    private static double Rosenbrock(ReadOnlySpan<double> point, Span<double> gradient)
    {
        gradient.Clear();
        var loss = 0.0;
        for (var i = 0; i < point.Length - 1; i++)
        {
            var shift = point[i] - 1;
            var error = point[i + 1] - point[i] * point[i];
            loss += 100 * error * error + shift * shift;
            gradient[i] += 2 * shift - 400 * point[i] * error;
            gradient[i + 1] += 200 * error;
        }

        return loss;
    }

    private static void AssertSolution(JsonElement entry, LbfgsResult result, double tolerance)
    {
        Assert.True(result.Converged,
            $"{result.Status} after {result.Iterations} steps, ||g||∞ = {result.GradientNorm:R}");
        Assert.InRange(result.GradientNorm, 0, tolerance);
        Assert.Equal(entry.GetProperty("value").GetDouble(), result.Value, 1e-10);
        var expected = ReferenceFile.Doubles(entry.GetProperty("point"));
        Assert.Equal(expected.Length, result.Point.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], result.Point.Span[i], 5e-6);
        }
    }
}
