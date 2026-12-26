// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Distributions;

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

    /// <summary>
    /// The steps to allow for the tails and the density of the log-normal distribution. The normal distribution is
    /// allowed six, and the rest is for the logarithm, the spread and the density's division by the amount.
    /// </summary>
    private const double LogNormalSteps = 16.0;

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

    private static readonly (double LogMean, double LogStandardDeviation, double Amount)[] s_points =
    [
        (26.48, 0.88, 0.00244140625),
        (11.339881717130854, 0.9722207545852847, 7.342644440914026e-10),
        (0.22314355131420976, 1e-18, 1.25),
        (-3.058703606449067, 1.3095540373611366e-16, 0.04694851954330157),
        (6.103380913635056, 1.2731087896193816e-16, 447.36772777665743),
        (-Step, 1e-32, 1 - Step),
        (0, 1e308, 4),
        (1e-322, 1e-323, 1),
        (100 * double.Epsilon, 7 * double.Epsilon, 1),
        (0, 1e308, 1e-300),
        (-744.4, 0.01, double.Epsilon),
        (709.7, 0.01, double.MaxValue),
        (-744.4, 1e-3, double.Epsilon),
        (-600, 2.5, 1e-300),
        (600, 3, 1e300),
    ];

    private static readonly (double Mean, double StandardDeviation)[] s_moments =
    [
        (200, 50), (1e8, 1), (1e16, 1), (1, 1e-300), (1e250, 1e-50), (3, 3), (1, 7e7), (1, 2e8), (1e-250, 1e-90),
        (1e-300, 1e300), (double.Epsilon, 1e308), (double.MaxValue, 1e300), (3e-308, 1e-315),
    ];

    private static readonly JsonElement s_reference = ReferenceFile.Load("triangular_log_normal.json");

    private static readonly JsonElement s_distributions = s_reference.GetProperty("distributions");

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
            Assert.True(entry.GetProperty("logDensities").GetArrayLength() >= 7);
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
            // Each term is scaled first, because the sum of the widest ones does not fit in a double.
            var end = value.Upper ? distribution.High : distribution.Low;
            var distance = Math.Abs((Step * value.Quantile) - (Step * end));
            var allowed = (2.0 * Step * Math.Abs(value.Quantile)) + (TriangularSteps * distance) + SmallestError;
            var actual = value.Upper
                ? distribution.UpperQuantile(value.Probability)
                : distribution.Quantile(value.Probability);
            AssertClose(value.Quantile, actual, allowed, $"{value}, quantile");
        }
    }

    [Theory]
    [MemberData(nameof(TriangularCases))]
    public void TriangularLogDensity_MatchesTheReference(int index)
    {
        var distribution = CreateTriangular(index);

        foreach (var (x, expected) in LogDensities(FindTriangular(index)))
        {
            // An error in the density is an absolute one in its logarithm.
            var allowed = Step * TriangularSteps * (1.0 + Math.Abs(expected));
            AssertLogDensity(expected, distribution.LogDensity(x), allowed, FormattableString.Invariant($"At {x:R}"));
        }
    }

    [Theory]
    [MemberData(nameof(TriangularCases))]
    public void TriangularMoments_MatchTheReference(int index)
    {
        var distribution = CreateTriangular(index);
        var entry = FindTriangular(index);

        AssertRelative(Number(entry.GetProperty("mean")), distribution.Mean, 4.0, "mean");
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
            AssertTailsAndDensity(value, distribution, LogNormalSteps);

            var actual = value.Upper
                ? distribution.UpperQuantile(value.Probability)
                : distribution.Quantile(value.Probability);

            // An error in the normal quantile, as DistributionReferenceTests allows it, moves this one by the spread.
            var slope = GetSlope(value.Probability) / distribution.LogStandardDeviation;
            var steps = (GetLimit(value.Probability) / slope) + 16.0;
            Assert.True(steps * Step < 1e-12, $"The limit of {value} is {steps} steps.");
            AssertRelative(value.Quantile, actual, steps, $"{value}, quantile");
        }
    }

    [Theory]
    [MemberData(nameof(LogNormalCases))]
    public void LogNormalLogDensity_MatchesTheReference(int index)
    {
        var distribution = CreateLogNormal(index);

        foreach (var (x, expected) in LogDensities(FindLogNormal(index)))
        {
            var allowed = GetAllowedInLogDensity(distribution, x, expected, LogNormalSteps);
            AssertLogDensity(expected, distribution.LogDensity(x), allowed, FormattableString.Invariant($"At {x:R}"));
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

    [Fact]
    public void LogNormalPoints_WhereAStepCouldSpoilTheResult_MatchTheReference()
    {
        var points = s_reference.GetProperty("logNormalPoints").EnumerateArray().ToArray();
        Assert.Equal(s_points, points.Select(p => (
            p.GetProperty("logMean").GetDouble(),
            p.GetProperty("logStandardDeviation").GetDouble(),
            p.GetProperty("argument").GetDouble())));

        foreach (var point in points)
        {
            var distribution = new LogNormalDistribution(
                point.GetProperty("logMean").GetDouble(), point.GetProperty("logStandardDeviation").GetDouble());
            var amount = point.GetProperty("argument").GetDouble();
            var what = FormattableString.Invariant(
                $"LogNormal({distribution.LogMean:R}, {distribution.LogStandardDeviation:R}) at {amount:R}");

            // Below a spread of about 1e-16 the logarithm needs more digits than two doubles hold.
            var steps = distribution.LogStandardDeviation is < 1e-16 and > 1e-40 ? 256.0 : 32.0;

            AssertRelative(
                point.GetProperty("lowerTail").GetDouble(), distribution.CumulativeProbability(amount), steps, what);
            AssertRelative(
                point.GetProperty("upperTail").GetDouble(), distribution.UpperProbability(amount), steps, what);
            AssertRelative(Number(point.GetProperty("density")), distribution.Density(amount), steps, what);

            var logDensity = Logarithm(point.GetProperty("logDensity"));
            var allowed = GetAllowedInLogDensity(distribution, amount, logDensity, steps);
            AssertLogDensity(logDensity, distribution.LogDensity(amount), allowed, what);
        }
    }

    [Fact]
    public void LogNormalFromMeanAndStandardDeviation_MatchesTheReference()
    {
        var entries = s_reference.GetProperty("logNormalMoments").EnumerateArray().ToArray();
        Assert.Equal(s_moments, entries.Select(e => (
            e.GetProperty("mean").GetDouble(), e.GetProperty("standardDeviation").GetDouble())));

        foreach (var entry in entries)
        {
            var mean = entry.GetProperty("mean").GetDouble();
            var deviation = entry.GetProperty("standardDeviation").GetDouble();
            var distribution = LogNormalDistribution.FromMeanAndStandardDeviation(mean, deviation);
            var what = FormattableString.Invariant($"A mean of {mean:R} and a standard deviation of {deviation:R}");
            var logDeviation = entry.GetProperty("logStandardDeviation").GetDouble();
            var square = logDeviation * logDeviation;

            AssertRelative(logDeviation, distribution.LogStandardDeviation, 8.0, what);

            // The square of the spread carries its rounding into the mean of the logarithm.
            var logMean = entry.GetProperty("logMean").GetDouble();
            AssertClose(logMean, distribution.LogMean, Step * ((4.0 * Math.Abs(logMean)) + (8.0 * square)), what);

            // The exponential magnifies the rounding of each parameter by its size.
            var steps = 8.0 + Math.Abs(logMean);
            AssertRelative(mean, distribution.Mean, steps, $"{what}, mean");
            AssertRelative(
                deviation, distribution.StandardDeviation, steps + (8.0 * square), $"{what}, standard deviation");
        }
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

    /// <summary>
    /// Gets the error to allow in a log-normal log density. It takes the logarithms of the amount and of the spread from
    /// half the square of the standardized value, so it rounds in proportion to the size of all three.
    /// </summary>
    private static double GetAllowedInLogDensity(
        LogNormalDistribution distribution, double amount, double expected, double steps)
    {
        var logOfAmount = Math.Log(amount);
        var logOfSpread = Math.Log(distribution.LogStandardDeviation);
        var halfSquare = Math.Abs(expected + logOfAmount + logOfSpread);
        return Step * steps * (1.0 + Math.Abs(logOfAmount) + Math.Abs(logOfSpread) + halfSquare);
    }

    private static void AssertLogDensity(double expected, double actual, double allowed, string what)
    {
        Assert.True(
            double.IsInfinity(expected) ? actual == expected : Math.Abs(actual - expected) <= allowed,
            $"{what}: expected a log density of {expected:R}, got {actual:R}, {(actual - expected) / Step:F1} steps out.");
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

        Assert.True(double.IsFinite(allowed), $"{what}: the tolerance is {allowed}, which accepts anything.");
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

    /// <summary>Reads every log density of a case, at its quantiles and at the arguments for it alone.</summary>
    private static IEnumerable<(double Argument, double LogDensity)> LogDensities(JsonElement entry)
    {
        return entry.GetProperty("values").EnumerateArray().Concat(entry.GetProperty("logDensities").EnumerateArray())
            .Select(v => (v.GetProperty("argument").GetDouble(), Logarithm(v.GetProperty("logDensity"))));
    }

    /// <summary>Reads a logarithm, or null for that of zero.</summary>
    private static double Logarithm(JsonElement element)
    {
        return element.ValueKind == JsonValueKind.Null ? double.NegativeInfinity : element.GetDouble();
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
