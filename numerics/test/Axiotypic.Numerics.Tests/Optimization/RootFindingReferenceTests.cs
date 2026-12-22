// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Optimization;

public sealed class RootFindingReferenceTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("root_finding.json").GetProperty("cases");

    public static TheoryData<string> Cases => ReferenceFile.Names(s_cases);

    [Theory]
    [MemberData(nameof(Cases))]
    public void BracketedRoots_MatchSciPyAndNumPy(string name)
    {
        var reference = ReferenceFile.Find(s_cases, name);
        var lower = reference.GetProperty("lower").GetDouble();
        var upper = reference.GetProperty("upper").GetDouble();
        var function = Function(name, reference);
        var options = new ScalarSolverOptions { AbsoluteTolerance = 1e-250, RelativeTolerance = 1e-14 };

        Check(RootFinding.Brent(function, lower, upper, options), "brentq");
        Check(RootFinding.Bisection(function, lower, upper, options), "bisect");

        void Check(ScalarSolverResult result, string method)
        {
            Assert.Equal(SolverStatus.Converged, result.Status);
            Assert.Equal(2 + result.Iterations, result.Evaluations);
            Assert.Equal(function(result.X), result.Value);
            Assert.InRange(result.LowerBound, lower, result.X);
            Assert.InRange(result.UpperBound, result.X, upper);
            var tolerance = options.AbsoluteTolerance + options.RelativeTolerance * Math.Abs(result.X);
            Assert.InRange(result.UpperBound - result.LowerBound, 0, tolerance);
            Assert.Equal(reference.GetProperty(method).GetDouble(), result.X, 2 * tolerance);
            if (reference.TryGetProperty("numpy", out var numpy))
            {
                Assert.Equal(numpy.GetDouble(), result.X, 3 * tolerance);
            }

            if (result.Value == 0)
            {
                Assert.Equal(result.LowerBound, result.UpperBound);
            }
            else
            {
                var left = function(result.LowerBound);
                var right = function(result.UpperBound);
                Assert.Equal(-Math.Sign(left), Math.Sign(right));
                Assert.Equal(Math.Min(Math.Abs(left), Math.Abs(right)), Math.Abs(result.Value));
            }
        }
    }

    private static Func<double, double> Function(string name, JsonElement reference)
    {
        if (reference.TryGetProperty("coefficients", out var array))
        {
            var coefficients = ReferenceFile.Doubles(array);
            return x =>
            {
                var value = 0.0;
                foreach (var coefficient in coefficients)
                {
                    value = value * x + coefficient;
                }

                return value;
            };
        }

        return name switch
        {
            "fixed-point" => x => Math.Cos(x) - x,
            "oscillation" => x => Math.Cos(9 * x) - x,
            "lambert" => x => x * Math.Exp(x) - 1,
            "sine" => Math.Sin,
            "log" => x => Math.Log(x) - 1,
            "negative-log" => x => Math.Exp(x) - 1e-12,
            "saturated" => x => Math.Tanh(1000 * x) + 0.5,
            "arctangent" => x => Math.Atan(x) - 1.56,
            "flat" => x => Math.Pow(x - 1.0 / 3, 3),
            "large-position" => x => Math.Pow(x / 1e180, 2) - 2,
            "small-position" => x => Math.Pow(x / 1e-180, 2) - 2,
            _ => throw new ArgumentException("Unknown reference function.", nameof(name)),
        };
    }
}
