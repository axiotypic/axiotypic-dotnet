// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// Compares the noncentral F distribution with values that <c>ReferenceValues/noncentral_f.py</c> calculates with more digits
/// and in other ways, for probabilities from 1e-290 up in each tail.
/// </summary>
public sealed class NoncentralFReferenceTests
{
    private const double Step = 1.0 / (1L << 53);

    private static readonly JsonElement s_reference = ReferenceFile.Load("noncentral_f.json");

    private static readonly JsonElement s_distributions = s_reference.GetProperty("distributions");

    public static TheoryData<string> Names => ReferenceFile.Names(s_distributions);

    [Theory]
    [MemberData(nameof(Names))]
    public void Tails_MatchTheReference(string name)
    {
        var distribution = Create(name);

        foreach (var point in Points(name))
        {
            var limit = Limit(distribution, point);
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
            var limit = Limit(distribution, point);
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
            var change = Math.Abs(point.Argument) * point.Density / point.SmallerTail;
            if (change < 1e-3)
            {
                continue;
            }

            var actual = point.Lower < point.Upper
                ? distribution.Quantile(point.Lower)
                : distribution.UpperQuantile(point.Upper);
            AssertClose(point.Argument, actual, 16.0 + (Limit(distribution, point) / change), $"{point}, quantile");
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
            AssertClose(mean.GetDouble(), distribution.Mean, 32.0, "mean");
        }

        if (variance.ValueKind == JsonValueKind.Null)
        {
            Assert.Equal(distribution.DenominatorDegreesOfFreedom > 2.0 ? double.PositiveInfinity : double.NaN, distribution.Variance);
        }
        else
        {
            AssertClose(variance.GetDouble(), distribution.Variance, 32.0, "variance");
        }
    }

    /// <summary>
    /// Gets the steps of rounding to allow. The exponent of a small probability carries its own rounding, which grows with
    /// its logarithm. A change of the argument or the noncentrality in its last digit moves a tail by its density.
    /// </summary>
    private static double Limit(NoncentralFDistribution distribution, Point point)
    {
        var limit = 64.0 + (4.0 * Math.Abs(Math.Log(point.SmallerTail)))
            + (2.0 * point.Argument * point.Density / point.SmallerTail);

        // Only a noncentrality in the millions, which loses digits in the argument itself, can come near this.
        Assert.True(limit < (distribution.Noncentrality < 1e6 ? 1e5 : 1e7), $"The limit is {limit}.");
        return limit;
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

    private static NoncentralFDistribution Create(string name) =>
        Create(ReferenceFile.Find(s_distributions, name));

    private static NoncentralFDistribution Create(JsonElement entry)
    {
        return new NoncentralFDistribution(
            entry.GetProperty("numeratorDegreesOfFreedom").GetDouble(),
            entry.GetProperty("denominatorDegreesOfFreedom").GetDouble(),
            entry.GetProperty("noncentrality").GetDouble());
    }

    private sealed record Point(double Argument, double Density, double LogDensity, double Lower, double Upper)
    {
        public double SmallerTail => Math.Min(Lower, Upper);
    }
}
