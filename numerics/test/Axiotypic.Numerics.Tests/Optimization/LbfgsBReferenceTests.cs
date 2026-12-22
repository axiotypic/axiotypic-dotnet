// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Optimization;

public sealed class LbfgsBReferenceTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("lbfgsb.json");

    public static TheoryData<string> LeastSquaresCases => ReferenceFile.Names(s_reference.GetProperty("leastSquares"));

    public static TheoryData<string> RosenbrockCases => ReferenceFile.Names(s_reference.GetProperty("rosenbrock"));

    [Theory]
    [MemberData(nameof(LeastSquaresCases))]
    public void ConstrainedLeastSquaresMatchesSciPyAndNumPyFaceEnumeration(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("leastSquares"), name);
        var design = entry.GetProperty("matrix").EnumerateArray().Select(ReferenceFile.Doubles).ToArray();
        var response = ReferenceFile.Doubles(entry.GetProperty("response"));
        var fit = FitAndCheck(entry, Loss);
        foreach (var field in new[] { "scipyLinear", "numpyPoint" })
        {
            var expected = ReferenceFile.Doubles(entry.GetProperty(field));
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.Equal(expected[i], fit.Point.Span[i], 1e-6);
            }
        }

        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            gradient.Clear();
            var cost = 0.0;
            for (var i = 0; i < design.Length; i++)
            {
                var residual = -response[i];
                for (var j = 0; j < point.Length; j++)
                {
                    residual += design[i][j] * point[j];
                }

                cost += residual * residual;
                for (var j = 0; j < point.Length; j++)
                {
                    gradient[j] += residual * design[i][j];
                }
            }

            return 0.5 * cost;
        }
    }

    [Theory]
    [MemberData(nameof(RosenbrockCases))]
    public void RosenbrockMatchesSciPyWithInteriorAndActiveSolutions(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("rosenbrock"), name);
        FitAndCheck(entry, Loss);

        static double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            gradient.Clear();
            var cost = 0.0;
            for (var i = 0; i < point.Length - 1; i++)
            {
                var shift = point[i] - 1;
                var difference = point[i + 1] - point[i] * point[i];
                cost += shift * shift + 100 * difference * difference;
                gradient[i] += 2 * shift - 400 * point[i] * difference;
                gradient[i + 1] += 200 * difference;
            }

            return cost;
        }
    }

    private static LbfgsBResult FitAndCheck(JsonElement entry, ObjectiveGradient objective)
    {
        var start = ReferenceFile.Doubles(entry.GetProperty("start"));
        var lower = Bounds(entry.GetProperty("lower"), double.NegativeInfinity);
        var upper = Bounds(entry.GetProperty("upper"), double.PositiveInfinity);
        var options = new LbfgsOptions { GradientTolerance = 1e-7 };
        var calls = 0;
        var result = LbfgsB.Minimize(Checked, start, lower, upper, options);
        Assert.True(result.Converged,
            $"{result.Status} after {result.Iterations} iterations and {result.Evaluations} calls, " +
            $"norm {result.ProjectedGradientNorm:R}");
        Assert.Equal(calls, result.Evaluations);
        Assert.Equal(entry.GetProperty("value").GetDouble(), result.Value, 1e-10);
        var expected = ReferenceFile.Doubles(entry.GetProperty("point"));
        var expectedGradient = ReferenceFile.Doubles(entry.GetProperty("gradient"));
        var gradient = new double[start.Length];
        Assert.Equal(result.Value, objective(result.Point.Span, gradient));
        var projected = 0.0;
        for (var i = 0; i < start.Length; i++)
        {
            var x = result.Point.Span[i];
            Assert.Equal(expected[i], x, 2e-6);
            Assert.Equal(expectedGradient[i], gradient[i], 5e-6);
            projected = Math.Max(projected, Math.Abs(x - Math.Clamp(x - gradient[i], lower[i], upper[i])));
        }

        Assert.Equal(projected, result.ProjectedGradientNorm, 1e-15);
        Assert.InRange(result.ProjectedGradientNorm, 0, options.GradientTolerance);
        return result;

        double Checked(ReadOnlySpan<double> point, Span<double> output)
        {
            calls++;
            for (var i = 0; i < point.Length; i++)
            {
                Assert.True(double.IsFinite(point[i]));
                Assert.InRange(point[i], lower[i], upper[i]);
            }

            return objective(point, output);
        }
    }

    private static double[] Bounds(JsonElement values, double missing) =>
        [.. values.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Null ? missing : x.GetDouble())];
}
