// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Distributions;

/// <summary>
/// Compares the distributions of counts with values that <c>ReferenceValues/discrete_distributions.py</c> calculates
/// with 80 digits, for probabilities from 1e-300 up in each tail. A step is half the gap between 1 and the next double,
/// which is the most that rounding once can change a result.
/// </summary>
public sealed class DiscreteDistributionReferenceTests
{
    private const double Step = 1.0 / (1L << 53);

    private static readonly double[] s_probabilities = [1e-300, 1e-100, 1e-20, 1e-8, 0.001, 0.025, 0.2, 0.4, 0.5];

    private static readonly double[] s_poisson =
    [
        5e-324, 3e-300, 3e-100, 3e-10, 0.01, 0.5, 1, 3.7, 9.99, 10, 30.25, 59, 60.5, 100, 745.2, 1000, 12345.678, 1e6,
        1e8 + 0.5, 1.5e9 + (1.0 / 3.0), int.MaxValue,
    ];

    private static readonly (double Mean, int Count)[] s_poissonPoints =
    [
        (30.999999999999996, 62), (91.50001025491473, 60), (174.8707405291187, 113), (601.5289189211927, 1671),
        (979.3562605531002, 2269), (7654.381733217595, 5016), (9972.857996081651, 6611), (10803.45623407956, 7192),
    ];

    private static readonly (double Mean, double Probability, bool Upper, int Count)[] s_poissonCutoffs =
    [
        (1e-15, 1e-15, true, 0), (0.6931471805599455, 0.5, false, 0), (0.6931471805599455, 0.5, true, 0),
        (94, double.Epsilon, true, 669),
    ];

    private static readonly JsonElement s_reference = ReferenceFile.Load("discrete_distributions.json");

    private static readonly JsonElement[] s_distributions =
        [.. s_reference.GetProperty("distributions").EnumerateArray()];

    // The cases come from this file and not from the reference, so that a case missing there fails.
    public static TheoryData<int> Cases => [.. Enumerable.Range(0, s_poisson.Length)];

    [Fact]
    public void TheReferenceHasEveryCaseAndNoOther()
    {
        Assert.Equal(s_poisson, s_distributions.Select(d => Mean(d)));

        foreach (var distribution in s_distributions)
        {
            // The upper quantiles of the largest mean do not fit in an Int32, apart from the one for a half.
            var expected = Mean(distribution) == int.MaxValue
                ? s_probabilities.Select(p => (false, p)).Append((true, 0.5))
                : s_probabilities.Select(p => (false, p)).Concat(s_probabilities.Select(p => (true, p)));
            Assert.Equal(expected, Values(distribution).Select(v => (v.Upper, v.Probability)));
            Assert.Equal(11, distribution.GetProperty("logProbabilities").GetArrayLength());
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ProbabilitiesAndTailsMatchTheReference(int index)
    {
        var distribution = new PoissonDistribution(s_poisson[index]);

        foreach (var value in Values(s_distributions[index]))
        {
            var k = value.Quantile;
            AssertRelative(value.ProbabilityOfCount, distribution.Probability(k), $"{value}, probability");
            AssertRelative(value.LowerTail, distribution.CumulativeProbability(k), $"{value}, lower");
            AssertRelative(value.UpperTail, distribution.UpperProbability(k), $"{value}, upper");
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void LogProbabilitiesMatchTheReference(int index)
    {
        var distribution = new PoissonDistribution(s_poisson[index]);
        var wide = s_distributions[index].GetProperty("logProbabilities").EnumerateArray()
            .Select(v => (v.GetProperty("count").GetInt32(), v.GetProperty("logProbability").GetDouble()));

        foreach (var (k, expected) in Values(s_distributions[index]).Select(v => (v.Quantile, v.LogProbability)).Concat(wide))
        {
            // An error here is a relative error in the probability. The logarithm adds a few parts of the same sign,
            // and each carries a few roundings.
            var actual = distribution.LogProbability(k);
            AssertClose(expected, actual, 32.0 * Step * (1.0 + Math.Abs(expected)), $"The logarithm at {k}");
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void QuantilesMatchTheReference(int index)
    {
        var distribution = new PoissonDistribution(s_poisson[index]);

        foreach (var value in Values(s_distributions[index]))
        {
            var actual = value.Upper
                ? distribution.UpperQuantile(value.Probability)
                : distribution.Quantile(value.Probability);
            Assert.True(value.Quantile == actual, $"{value}: got {actual}.");
        }
    }

    [Fact]
    public void PoissonPointsWhereTheExponentLosesDigitsMatchTheReference()
    {
        var points = s_reference.GetProperty("poissonPoints").EnumerateArray().ToArray();
        Assert.Equal(
            s_poissonPoints, points.Select(p => (p.GetProperty("mean").GetDouble(), p.GetProperty("count").GetInt32())));

        foreach (var point in points)
        {
            var mean = point.GetProperty("mean").GetDouble();
            var k = point.GetProperty("count").GetInt32();
            var distribution = new PoissonDistribution(mean);
            var what = FormattableString.Invariant($"Poisson({mean:R}) at {k}");

            // The exponent is (mean - k) - k ln(mean / k). Each of these two parts rounds about twice, and what they
            // lose does not cancel when they do.
            var steps = 64.0 + (2.0 * (Math.Abs(mean - k) + (k * Math.Abs(Math.Log(mean / k)))));
            AssertPoint("probability", distribution.Probability(k));
            AssertPoint("lowerTail", distribution.CumulativeProbability(k));
            AssertPoint("upperTail", distribution.UpperProbability(k));

            var logProbability = point.GetProperty("logProbability").GetDouble();
            AssertClose(logProbability, distribution.LogProbability(k), steps * Step, $"{what}, logarithm");

            void AssertPoint(string name, double actual)
            {
                var expected = point.GetProperty(name).GetDouble();
                AssertClose(expected, actual, steps * Step * expected, $"{what}, {name}");
            }
        }
    }

    [Fact]
    public void PoissonQuantilesThatOneRoundingCanMoveMatchTheReference()
    {
        var cutoffs = s_reference.GetProperty("poissonCutoffs").EnumerateArray().ToArray();
        Assert.Equal(s_poissonCutoffs, cutoffs.Select(c => (
            c.GetProperty("mean").GetDouble(),
            c.GetProperty("probability").GetDouble(),
            c.GetProperty("upper").GetBoolean(),
            c.GetProperty("count").GetInt32())));

        foreach (var (cutoff, (mean, probability, isUpper, k)) in cutoffs.Zip(s_poissonCutoffs))
        {
            var distribution = new PoissonDistribution(mean);
            Assert.Equal(cutoff.GetProperty("upperTail").GetDouble(), distribution.UpperProbability(k));
            Assert.Equal(
                cutoff.GetProperty("quantile").GetInt32(),
                isUpper ? distribution.UpperQuantile(probability) : distribution.Quantile(probability));
        }
    }

    private static double Mean(JsonElement distribution)
    {
        var name = distribution.GetProperty("name").GetString()!.Split(' ');
        Assert.Equal("Poisson", name[0]);
        return double.Parse(name[1], CultureInfo.InvariantCulture);
    }

    private static IEnumerable<Value> Values(JsonElement distribution)
    {
        return distribution.GetProperty("values").EnumerateArray().Select(v => new Value(
            v.GetProperty("probability").GetDouble(),
            v.GetProperty("upper").GetBoolean(),
            v.GetProperty("quantile").GetInt32(),
            v.GetProperty("probabilityOfCount").GetDouble(),
            v.GetProperty("logProbability").GetDouble(),
            v.GetProperty("lowerTail").GetDouble(),
            v.GetProperty("upperTail").GetDouble()));
    }

    /// <summary>
    /// Allows the steps that <see cref="DistributionReferenceTests"/> allows a continuous distribution. The exponent of a
    /// small probability carries its own rounding, which grows with its logarithm.
    /// </summary>
    private static void AssertRelative(double expected, double actual, string what)
    {
        // A probability too small for a normal number has fewer digits.
        var steps = expected == 0.0 ? 0.0 : 64.0 + (4.0 * Math.Abs(Math.Log(expected)));
        AssertClose(expected, actual, (steps * Step * expected) + (2.0 * double.Epsilon), what);
    }

    private static void AssertClose(double expected, double actual, double allowed, string what)
    {
        Assert.True(double.IsFinite(allowed), $"{what}: the tolerance is {allowed}, which accepts anything.");
        Assert.True(
            Math.Abs(actual - expected) <= allowed,
            FormattableString.Invariant($"{what}: expected {expected:R}, got {actual:R}, and {allowed:R} is allowed."));
    }

    private sealed record Value(
        double Probability,
        bool Upper,
        int Quantile,
        double ProbabilityOfCount,
        double LogProbability,
        double LowerTail,
        double UpperTail);
}
