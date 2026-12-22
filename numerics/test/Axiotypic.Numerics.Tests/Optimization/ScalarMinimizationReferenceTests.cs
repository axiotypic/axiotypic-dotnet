// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Optimization;

public sealed class ScalarMinimizationReferenceTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("scalar_minimization.json").GetProperty("cases");

    public static TheoryData<string> Examples => ReferenceFile.Names(s_cases);

    [Theory]
    [MemberData(nameof(Examples))]
    public void BrentMatchesSciPyBoundedAndNumPyOptima(string name)
    {
        var reference = ReferenceFile.Find(s_cases, name);
        var bounds = ReferenceFile.Doubles(reference.GetProperty("bounds"));
        Func<double, double> function = name switch
        {
            "cubic" => x => x * x * x + 2 * x * x - 7 * x + 4,
            "quartic" => x => Square(Square(x - 0.2)),
            "exponential" => x => Math.Exp(x) + Math.Exp(-2 * x),
            "rational" => x => x + 0.125 / x,
            "cusp" => x => Math.Abs(x + Math.Sqrt(2)),
            "sine" => Math.Sin,
            "logarithm" => Math.Log,
            "decreasing" => x => Math.Exp(-x),
            "small" => x => Square(x * 1e6 - 8),
            "large" => x => Square(x * 1e-12 - 3),
            "least-squares" => x => Square(4 * x - 11) + Square(-3 * x + 6) + Square(9 * x - 10)
                + Square(8 * x - 9) + Square(x - 4),
            _ => throw new InvalidOperationException(),
        };
        var result = ScalarMinimization.Brent(function, bounds[0], bounds[1]);
        Assert.True(result.Converged);
        Assert.InRange(result.X, result.LowerBound, result.UpperBound);
        Assert.Equal(function(result.X), result.Value);

        // Near smooth minima, objective differences can disappear at about sqrt(machine epsilon)
        // in x. For the cusp, SciPy's position error translates directly into objective error.
        var expected = reference.GetProperty("numpyX").GetDouble();
        var expectedValue = reference.GetProperty("numpyValue").GetDouble();
        var positionTolerance = 1e-12 + 5e-8 * Math.Abs(expected);
        var valueTolerance = 5e-12 * Math.Max(1, Math.Abs(expectedValue));
        Assert.Equal(expected, result.X, positionTolerance);
        Assert.Equal(expectedValue, result.Value, valueTolerance);
        Assert.Equal(reference.GetProperty("scipyX").GetDouble(), result.X, positionTolerance);
        Assert.Equal(reference.GetProperty("scipyValue").GetDouble(), result.Value,
            name == "cusp" ? positionTolerance : valueTolerance);
    }

    private static double Square(double x) => x * x;
}
