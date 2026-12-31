// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// Compares the studentized range distribution with values that <c>ReferenceValues/studentized_range.py</c> calculates from
/// other integrals, for probabilities from 1e-290 up in each tail.
/// </summary>
[Trait("Tier", "Slow")]
public sealed class StudentizedRangeReferenceTests
{
    private const double Step = 1.0 / (1L << 53);

    private static readonly JsonElement s_distributions =
        ReferenceFile.Load("studentized_range.json").GetProperty("distributions");

    public static TheoryData<string> Names => ReferenceFile.Names(s_distributions);

    [Theory]
    [MemberData(nameof(Names))]
    public void Tails_MatchTheReference(string name)
    {
        var distribution = Create(name);

        foreach (var point in Points(name))
        {
            var limit = Limit(point);
            AssertClose(point.Lower, distribution.CumulativeProbability(point.Argument), limit, $"{point}, lower");
            AssertClose(point.Upper, distribution.UpperProbability(point.Argument), limit, $"{point}, upper");
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Density_MatchesTheReference(string name)
    {
        var distribution = Create(name);

        foreach (var point in Points(name))
        {
            var limit = Limit(point);
            AssertClose(point.LogDensity, distribution.LogDensity(point.Argument), limit, $"{point}, log density", scale: 1.0);

            // A density below the normal numbers has few digits.
            if (point.Density > 1e-307)
            {
                AssertClose(point.Density, distribution.Density(point.Argument), limit, $"{point}, density");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Quantiles_GiveBackTheArgument(string name)
    {
        var distribution = Create(name);
        var compared = 0;

        foreach (var point in Points(name))
        {
            // Many arguments share the rounded probability where it hardly changes.
            var change = point.Argument * point.Density / point.SmallerTail;
            if (change < 1e-3)
            {
                continue;
            }

            var actual = point.Lower < point.Upper
                ? distribution.Quantile(point.Lower)
                : distribution.UpperQuantile(point.Upper);
            AssertClose(point.Argument, actual, 16.0 + (Limit(point) / change), $"{point}, quantile");
            compared++;
        }

        Assert.True(compared >= 5, $"{name}: only {compared} quantiles could be compared.");
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Moments_MatchTheReference(string name)
    {
        var distribution = Create(name);
        var entry = ReferenceFile.Find(s_distributions, name);
        var (mean, variance) = (entry.GetProperty("mean"), entry.GetProperty("variance"));

        if (mean.ValueKind == JsonValueKind.Null)
        {
            Assert.Equal(double.NaN, distribution.Mean);
        }
        else
        {
            AssertClose(mean.GetDouble(), distribution.Mean, 128.0, "mean");
        }

        if (variance.ValueKind == JsonValueKind.Null)
        {
            Assert.Equal(distribution.DegreesOfFreedom > 1.0 ? double.PositiveInfinity : double.NaN, distribution.Variance);
        }
        else
        {
            // The variance of the range is a difference, which loses the ratio of the square of the mean to it.
            var expected = variance.GetDouble();
            var lost = 1.0 + (mean.GetDouble() * mean.GetDouble() / expected);
            AssertClose(expected, distribution.Variance, 256.0 * lost, "variance");
        }
    }

    /// <summary>
    /// Gets the steps of rounding to allow. The logarithm of a small probability carries its own rounding, which grows with
    /// its size, in both integrals. A change of the argument in its last digit moves a tail by its density.
    /// </summary>
    private static double Limit(Point point)
    {
        return 200.0 + (16.0 * Math.Abs(Math.Log(point.SmallerTail))) + (4.0 * point.Argument * point.Density / point.SmallerTail);
    }

    private static void AssertClose(double expected, double actual, double steps, string what, double scale = 0.0)
    {
        var size = scale + Math.Abs(expected);
        var error = Math.Abs(actual - expected);

        Assert.True(
            error <= steps * Step * size,
            $"{what}: expected {expected:R}, got {actual:R}, {error / size / Step:F1} steps out of {steps:F1}.");
    }

    private static IEnumerable<Point> Points(string name)
    {
        return ReferenceFile.Find(s_distributions, name).GetProperty("points").EnumerateArray().Select(p => new Point(
            p.GetProperty("argument").GetDouble(),
            p.GetProperty("density").GetDouble(),
            p.GetProperty("logDensity").GetDouble(),
            p.GetProperty("lower").GetDouble(),
            p.GetProperty("upper").GetDouble()));
    }

    private static StudentizedRangeDistribution Create(string name)
    {
        var entry = ReferenceFile.Find(s_distributions, name);
        return new StudentizedRangeDistribution(
            entry.GetProperty("groups").GetInt32(), entry.GetProperty("degreesOfFreedom").GetDouble());
    }

    private sealed record Point(double Argument, double Density, double LogDensity, double Lower, double Upper)
    {
        public double SmallerTail => Math.Min(Lower, Upper);
    }
}
