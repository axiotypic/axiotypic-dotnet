// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics;

/// <summary>
/// Compares the triangular and log-normal distributions with values that
/// <c>ReferenceValues/triangular_log_normal.py</c> calculates with 700 digits and checks against SciPy. A step is half
/// the gap between 1 and the next double, which is the most that rounding once can change a result.
/// </summary>
public sealed class TriangularAndLogNormalReferenceTests
{
    private const double Step = 1.0 / (1L << 53);

    /// <summary>What rounding to a number that is too small to be normal can change, twice.</summary>
    private const double SmallestError = 2.0 * double.Epsilon;

    /// <summary>
    /// The steps to allow for the triangular distribution. Its longest calculation rounds nine times, and nothing in
    /// it magnifies an error.
    /// </summary>
    private const double TriangularSteps = 10.0;

    private static readonly double[] s_probabilities =
        [1e-300, 1e-100, 1e-20, 1e-8, 0.001, 0.025, 0.2, 0.4, 0.4999999, 0.5];

    private static readonly double[][] s_triangular =
    [
        [0, 1, 2], [80, 100, 150], [0, 0, 1], [0, 1, 1], [-3, 1, 2], [-1, 0, 0], [-7.5, -7, 0],
        [1e9, 1e9 + 0.25, 1e9 + 1],
        [-1e15 - 3, -1e15 - 1, -1e15],
        [1, 1 + (2 * Step), 1 + (8 * Step)],
        [0, 1e-12, 1], [0, 1 - (8192 * Step), 1], [0, 1e-300, 1e300],
        [-1e308, 3e307, 1.7e308],
        [1e-310, 2e-310, 4e-310],
    ];

    private static readonly double[][] s_logNormal =
    [
        [0, 1], [0, 0.25], [4.6, 0.3], [-3, 2], [13.8, 0.05], [0, 1e-3], [1.5, 0.7],
        [0.5, 1e-6], [20, 1e-9], [5, 1e-12], [600, 0.01], [-600, 0.01],
        [0, 20], [700, 1], [-700, 1], [-735, 0.5], [709.9, 0.01], [-400, 25], [-300, 25.3],
    ];

    private static readonly JsonElement s_distributions =
        ReferenceFile.Load("triangular_log_normal.json").GetProperty("distributions");

    // The cases come from this file and not from the reference, so that a case missing there fails.
    public static TheoryData<int> TriangularCases => [.. Enumerable.Range(0, s_triangular.Length)];

    public static TheoryData<int> LogNormalCases => [.. Enumerable.Range(0, s_logNormal.Length)];

    [Fact]
    public void TheReference_HasEveryCaseAndNoOther()
    {
        Assert.Equal(s_triangular.Length + s_logNormal.Length, s_distributions.GetArrayLength());

        var expected = s_probabilities.Select(p => (false, p)).Concat(s_probabilities.Select(p => (true, p))).ToArray();
        var entries = Enumerable.Range(0, s_triangular.Length).Select(FindTriangular)
            .Concat(Enumerable.Range(0, s_logNormal.Length).Select(FindLogNormal));

        foreach (var entry in entries)
        {
            Assert.Equal(expected, Values(entry).Select(v => (v.Upper, v.Probability)));
        }
    }

    [Theory]
    [MemberData(nameof(TriangularCases))]
    public void Triangular_MatchesTheReference(int index)
    {
        var distribution = CreateTriangular(index);

        foreach (var value in Values(FindTriangular(index)))
        {
            AssertTailsAndDensity(value, distribution, TriangularSteps);

            // The rounding of the quantile, which can fall the other way, and the steps of its distance from the end.
            var distance = Math.Abs(value.Quantile - (value.Upper ? distribution.High : distribution.Low));
            var actual = value.Upper
                ? distribution.UpperQuantile(value.Probability)
                : distribution.Quantile(value.Probability);
            var allowed = (2.0 * Math.Abs(value.Quantile)) + (TriangularSteps * distance);
            AssertClose(value.Quantile, actual, (allowed * Step) + SmallestError, $"{value}, quantile");
        }
    }

    [Theory]
    [MemberData(nameof(TriangularCases))]
    public void TriangularMoments_MatchTheReference(int index)
    {
        var distribution = CreateTriangular(index);
        var entry = FindTriangular(index);

        // A width that is too large for a double has a third that is not.
        var mean = Number(entry.GetProperty("mean"));
        var allowed = (2.0 * Math.Abs(mean)) + (TriangularSteps * ((distribution.High / 3) - (distribution.Low / 3)));
        AssertClose(mean, distribution.Mean, (allowed * Step) + SmallestError, "mean");
        AssertRelative(Number(entry.GetProperty("variance")), distribution.Variance, TriangularSteps, "variance");
        AssertRelative(
            Number(entry.GetProperty("standardDeviation")),
            distribution.StandardDeviation,
            TriangularSteps,
            "standard deviation");
    }

    [Theory]
    [MemberData(nameof(LogNormalCases))]
    public void LogNormal_MatchesTheReference(int index)
    {
        var distribution = CreateLogNormal(index);

        foreach (var value in Values(FindLogNormal(index)))
        {
            // The limits that DistributionReferenceTests uses for the other distributions. The first part is for the
            // method, and the second for a change of the argument by one unit in its last place.
            var smallerTail = Math.Min(value.LowerTail, value.UpperTail);
            var limit = GetLimit(smallerTail) + (2.0 * GetSlope(smallerTail) / distribution.LogStandardDeviation);
            Assert.True(limit * Step < 0.01, $"The limit of {value} is {limit}.");
            AssertTailsAndDensity(value, distribution, limit);

            var actual = value.Upper
                ? distribution.UpperQuantile(value.Probability)
                : distribution.Quantile(value.Probability);
            var slope = GetSlope(value.Probability) / distribution.LogStandardDeviation;
            AssertRelative(
                value.Quantile, actual, (GetLimit(value.Probability) / slope) + 16.0, $"{value}, quantile");
        }
    }

    [Theory]
    [MemberData(nameof(LogNormalCases))]
    public void LogNormalMoments_MatchTheReference(int index)
    {
        var distribution = CreateLogNormal(index);
        var entry = FindLogNormal(index);

        // The variance squares the standard deviation, which squares an exponential.
        AssertRelative(Number(entry.GetProperty("mean")), distribution.Mean, 8.0, "mean");
        AssertRelative(
            Number(entry.GetProperty("standardDeviation")),
            distribution.StandardDeviation,
            16.0,
            "standard deviation");
        AssertRelative(Number(entry.GetProperty("variance")), distribution.Variance, 40.0, "variance");
    }

    private static double GetLimit(double probability)
    {
        return 64.0 + (4.0 * Math.Abs(Math.Log(probability)));
    }

    /// <summary>
    /// Gets how fast the logarithm of a normal tail changes with the value. Over the standard deviation of the
    /// logarithm, this is how many times a relative change in an amount is magnified in its tail.
    /// </summary>
    private static double GetSlope(double tail)
    {
        var normal = NormalDistribution.Standard;
        return normal.Density(normal.UpperQuantile(tail)) / tail;
    }

    private static void AssertTailsAndDensity(Value value, ContinuousDistribution distribution, double steps)
    {
        AssertRelative(
            value.LowerTail, distribution.CumulativeProbability(value.Argument), steps, $"{value}, lower tail");
        AssertRelative(
            value.UpperTail, distribution.UpperProbability(value.Argument), steps, $"{value}, upper tail");
        AssertRelative(value.Density, distribution.Density(value.Argument), steps, $"{value}, density");
    }

    private static void AssertRelative(double expected, double actual, double steps, string what)
    {
        AssertClose(expected, actual, (steps * Step * Math.Abs(expected)) + SmallestError, what);
    }

    private static void AssertClose(double expected, double actual, double allowed, string what)
    {
        if (double.IsInfinity(expected))
        {
            Assert.True(actual == expected, $"{what}: expected {expected:R}, got {actual:R}.");
            return;
        }

        Assert.True(
            Math.Abs(actual - expected) <= allowed,
            $"{what}: expected {expected:R}, got {actual:R}, "
                + $"{Math.Abs(actual - expected) / Math.Abs(expected) / Step:F1} steps out.");
    }

    private static TriangularDistribution CreateTriangular(int index)
    {
        return new TriangularDistribution(s_triangular[index][0], s_triangular[index][1], s_triangular[index][2]);
    }

    private static LogNormalDistribution CreateLogNormal(int index)
    {
        return new LogNormalDistribution(s_logNormal[index][0], s_logNormal[index][1]);
    }

    private static JsonElement FindTriangular(int index)
    {
        return Find("Triangular", s_triangular[index]);
    }

    private static JsonElement FindLogNormal(int index)
    {
        return Find("LogNormal", s_logNormal[index]);
    }

    private static JsonElement Find(string kind, double[] parameters)
    {
        // Compare the numbers, because Python and .NET write some of them differently.
        return s_distributions.EnumerateArray().Single(entry =>
        {
            var parts = entry.GetProperty("name").GetString()!.Split(' ');
            return parts[0] == kind
                && parts.Skip(1).Select(p => double.Parse(p, CultureInfo.InvariantCulture)).SequenceEqual(parameters);
        });
    }

    private static IEnumerable<Value> Values(JsonElement entry)
    {
        return entry.GetProperty("values").EnumerateArray().Select(v => new Value(
            v.GetProperty("probability").GetDouble(),
            v.GetProperty("upper").GetBoolean(),
            Number(v.GetProperty("quantile")),
            v.GetProperty("argument").GetDouble(),
            Number(v.GetProperty("density")),
            v.GetProperty("lowerTail").GetDouble(),
            v.GetProperty("upperTail").GetDouble()));
    }

    /// <summary>Reads a number, or null for one that is too large for a double.</summary>
    private static double Number(JsonElement element)
    {
        return element.ValueKind == JsonValueKind.Null ? double.PositiveInfinity : element.GetDouble();
    }

    private sealed record Value(
        double Probability,
        bool Upper,
        double Quantile,
        double Argument,
        double Density,
        double LowerTail,
        double UpperTail);
}
