// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics;

public sealed class InterpolationReferenceTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("interpolation.json");

    public static TheoryData<string> Curves => ReferenceFile.Names(s_reference.GetProperty("curves"));
    public static TheoryData<string> Periodic => ReferenceFile.Names(s_reference.GetProperty("periodic"));
    public static TheoryData<string> Averages => ReferenceFile.Names(s_reference.GetProperty("averages"));

    [Theory]
    [MemberData(nameof(Curves))]
    public void Interpolation_MatchesSciPyAndNumPy(string name)
    {
        var reference = ReferenceFile.Find(s_reference.GetProperty("curves"), name);
        var x = ReferenceFile.Doubles(reference.GetProperty("x"));
        var y = ReferenceFile.Doubles(reference.GetProperty("y"));
        var points = ReferenceFile.Doubles(reference.GetProperty("points"));
        var linear = Interpolation.Linear(x, y);
        Check(linear, "linear", Extrapolation.Extend);
        Check(linear, "clamped", Extrapolation.Clamp);
        Check(Interpolation.CubicSpline(x, y), "spline", Extrapolation.Extend);
        Check(Interpolation.CubicSpline(x, y, SplineBoundaryCondition.Natural), "natural", Extrapolation.Extend);
        Check(Interpolation.Pchip(x, y), "pchip", Extrapolation.Extend);
        Check(Interpolation.Akima(x, y), "akima", Extrapolation.Extend);
        var slopes = ReferenceFile.Doubles(reference.GetProperty("slopes"));
        Check(Interpolation.CubicSpline(x, y, slopes[0], slopes[^1]), "ends", Extrapolation.Extend);
        Check(Interpolation.CubicHermite(x, y, slopes), "hermite", Extrapolation.Extend);

        void Check(Interpolation curve, string key, Extrapolation extrapolation)
        {
            var actual = new double[points.Length];
            curve.Evaluate(points, actual, extrapolation);
            Assert.Equal(actual, curve.Evaluate(points, extrapolation));
            AssertClose(reference.GetProperty(key), actual);
            for (var i = 0; i < actual.Length; i++)
            {
                Assert.Equal(curve.Evaluate(points[i], extrapolation), actual[i]);
            }

            curve.Evaluate(x, actual);
            Assert.Equal(y, actual[..y.Length]);
        }
    }

    [Theory]
    [MemberData(nameof(Curves))]
    public void DerivativesTangentsAndIntegrals_MatchSciPy(string name)
    {
        var reference = ReferenceFile.Find(s_reference.GetProperty("curves"), name);
        var x = ReferenceFile.Doubles(reference.GetProperty("x"));
        var y = ReferenceFile.Doubles(reference.GetProperty("y"));
        var points = ReferenceFile.Doubles(reference.GetProperty("points"));
        var limits = reference.GetProperty("limits").EnumerateArray().Select(ReferenceFile.Doubles).ToArray();
        Check(Interpolation.Linear(x, y), "linear");
        Check(Interpolation.CubicSpline(x, y), "spline");
        Check(Interpolation.CubicSpline(x, y, SplineBoundaryCondition.Natural), "natural");
        Check(Interpolation.Pchip(x, y), "pchip");

        void Check(Interpolation curve, string key)
        {
            var order = 0;
            double largest = 0;
            foreach (var derivative in reference.GetProperty("derivatives").GetProperty(key).EnumerateArray())
            {
                order++;
                var actual = curve.Derivative(points, order, Extrapolation.Extend);
                // A parabola has no third derivative, but SciPy leaves the rounding of the lower ones in its place.
                largest = Math.Max(largest, ReferenceFile.Doubles(derivative).Max(Math.Abs));
                AssertClose(derivative, actual, 1e-12 * largest);
                for (var i = 0; i < actual.Length; i++)
                {
                    Assert.Equal(curve.Derivative(points[i], order, Extrapolation.Extend), actual[i]);
                }
            }

            var integrals = reference.GetProperty("integrals").GetProperty(key);
            AssertClose(integrals, [.. limits.Select(l => curve.Integral(l[0], l[1], Extrapolation.Extend))],
                1e-12 * ReferenceFile.Doubles(integrals).Max(Math.Abs));
            if (reference.GetProperty("tangents").TryGetProperty(key, out var tangent))
            {
                AssertClose(tangent, curve.Evaluate(points, Extrapolation.Tangent));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Curves))]
    public void Solve_MatchesSciPy(string name)
    {
        var reference = ReferenceFile.Find(s_reference.GetProperty("curves"), name);
        var x = ReferenceFile.Doubles(reference.GetProperty("x"));
        var y = ReferenceFile.Doubles(reference.GetProperty("y"));
        var levels = ReferenceFile.Doubles(reference.GetProperty("levels"));
        Check(Interpolation.CubicSpline(x, y), "spline");
        Check(Interpolation.Pchip(x, y), "pchip");
        Check(Interpolation.Akima(x, y), "akima");
        Check(Interpolation.CubicHermite(x, y, ReferenceFile.Doubles(reference.GetProperty("slopes"))), "hermite");

        void Check(Interpolation curve, string key)
        {
            var solutions = reference.GetProperty("solutions").GetProperty(key);
            Assert.Equal(levels.Length, solutions.GetArrayLength());
            for (var i = 0; i < levels.Length; i++)
            {
                var found = curve.Solve(levels[i]);
                Assert.All(found, point => Assert.Equal(point.Start, point.End));
                AssertClose(solutions[i], [.. found.Select(point => point.Start)]);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Periodic))]
    public void PeriodicSpline_MatchesSciPy(string name)
    {
        var reference = ReferenceFile.Find(s_reference.GetProperty("periodic"), name);
        var points = ReferenceFile.Doubles(reference.GetProperty("points"));
        var curve = Interpolation.CubicSpline(ReferenceFile.Doubles(reference.GetProperty("x")),
            ReferenceFile.Doubles(reference.GetProperty("y")), SplineBoundaryCondition.Periodic);
        AssertClose(reference.GetProperty("values"), curve.Evaluate(points, Extrapolation.Periodic));
        var order = 0;
        foreach (var derivative in reference.GetProperty("derivatives").EnumerateArray())
        {
            order++;
            AssertClose(derivative, curve.Derivative(points, order, Extrapolation.Periodic),
                1e-12 * ReferenceFile.Doubles(derivative).Max(Math.Abs));
        }

        var integrals = reference.GetProperty("integrals");
        AssertClose(integrals, [.. reference.GetProperty("limits").EnumerateArray().Select(ReferenceFile.Doubles)
            .Select(limits => curve.Integral(limits[0], limits[1], Extrapolation.Periodic))],
            1e-12 * ReferenceFile.Doubles(integrals).Max(Math.Abs));
    }

    [Theory]
    [MemberData(nameof(Averages))]
    public void MovingAverage_MatchesNumPyConvolutionAndSciPyFilter(string name)
    {
        var reference = ReferenceFile.Find(s_reference.GetProperty("averages"), name);
        var values = ReferenceFile.Doubles(reference.GetProperty("values"));
        foreach (var sample in reference.GetProperty("simple").EnumerateArray())
        {
            var window = sample.GetProperty("window").GetInt32();
            var result = MovingAverage.Simple(values, window);
            AssertClose(sample.GetProperty("expected"), result);
            var copy = values.ToArray();
            MovingAverage.Simple(copy, window, copy);
            Assert.Equal(result, copy[..result.Length]);
            Assert.Equal(values[result.Length..], copy[result.Length..]);
        }

        foreach (var sample in reference.GetProperty("exponential").EnumerateArray())
        {
            var alpha = sample.GetProperty("alpha").GetDouble();
            var result = MovingAverage.Exponential(values, alpha);
            AssertClose(sample.GetProperty("expected"), result);
            var copy = values.ToArray();
            MovingAverage.Exponential(copy, alpha, copy);
            Assert.Equal(result, copy);
        }
    }

    // Uneven knots give derivatives and areas of very different sizes, and SciPy's rounding follows the largest.
    private static void AssertClose(JsonElement expected, double[] actual, double tolerance)
    {
        Assert.Equal(expected.GetArrayLength(), actual.Length);
        for (var i = 0; i < actual.Length; i++)
        {
            Assert.Equal(expected[i].GetDouble(), actual[i], tolerance);
        }
    }

    private static void AssertClose(JsonElement expected, double[] actual)
    {
        Assert.Equal(expected.GetArrayLength(), actual.Length);
        for (var i = 0; i < actual.Length; i++)
        {
            var value = expected[i].GetDouble();
            Assert.Equal(value, actual[i], 3e-13 * Math.Max(1, Math.Abs(value)));
        }
    }
}
