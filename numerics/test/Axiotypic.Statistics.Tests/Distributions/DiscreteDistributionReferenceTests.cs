// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// Compares the distributions of counts with values that <c>ReferenceValues/discrete_distributions.py</c> calculates
/// with 80 digits, for probabilities from 1e-300 up in each tail. A step is half the gap between 1 and the next double,
/// the bound on relative error when rounding a normal result to nearest.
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

    private static readonly (int Trials, double Probability)[] s_binomial =
    [
        (1, 0.3), (2, 0.5), (10, 0.1), (10, 0.9), (10, 1e-300), (10, 1 - (1.0 / (1L << 53))), (20, 0.5), (61, 0.01),
        (100, 0.37), (1000, 0.001), (1000, 0.999), (12345, 0.6789), (1_000_000, 1e-6), (1_000_000, 0.3),
        (1_000_000, 0.5), (100_000_000, 0.25), (int.MaxValue, 5e-324), (int.MaxValue, 3e-310), (int.MaxValue, 1e-300),
        (int.MaxValue, 1e-17), (int.MaxValue, 1e-9), (int.MaxValue, 1.0 / 3.0), (int.MaxValue, 1 - 1e-9),
        (int.MaxValue, 1 - (1.0 / (1L << 53))), (1_687_310_042, 0.5),
    ];

    private static readonly int[] s_wide =
        [0, 1, 2, 10, 58, 59, 60, 1000, 1_000_000, 1_000_000_000, int.MaxValue];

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

    private static readonly (int Trials, double Probability, int Count)[] s_binomialPoints =
    [
        (72378, 0.1, 4793), (5001, 0.7, 2312), (38563, 0.1, 2207), (33120, 0.7582862448415943, 27833),
        (40543, 0.2, 5314), (3195, 0.7564388642564496, 1504), (9551, 0.4939558447895311, 6435),
        (79499, 0.8959446695225791, 74003), (3120, 0.9357176611191482, 2989),
    ];

    private static readonly (int Trials, double SuccessProbability, double Probability, bool Upper)[] s_binomialCutoffs =
    [
        (1, 0.3, 0.3, true), (1, 0.3, 0.7, false), (1, 1e-20, 1e-20, true), (2, 0.5, 0.25, false), (2, 0.5, 0.25, true),
        (2, 0.5, 0.75, false), (3, 0.5, 0.5, false), (3, 0.5, 0.5, true), (3, 0.5, 0.125, true),
        (10, 0.5, 1.0 / 1024.0, true), (10, 0.5, 1.0 / 1024.0, false), (1001, 0.5, 0.5, false), (1001, 0.5, 0.5, true),
        (4, 0.5, 0.3125, false), (4, 0.5, 0.3125, true), (2, 0.25, 0.4375, true), (1, 0.32, 0.68, false),
        (13, Math.BitDecrement(0.5), 0.5, false), (13, Math.BitDecrement(0.5), 0.5, true),
        (13, Math.BitIncrement(0.5), 0.5, false), (13, Math.BitIncrement(0.5), 0.5, true),
        (1001, Math.BitDecrement(0.5), 0.5, false), (1001, Math.BitIncrement(0.5), 0.5, true),
    ];

    private static readonly JsonElement s_reference = ReferenceFile.Load("discrete_distributions.json");

    private static readonly JsonElement[] s_distributions =
        [.. s_reference.GetProperty("distributions").EnumerateArray()];

    // The cases come from this file and not from the reference, so that a case missing there fails.
    public static TheoryData<int> Cases => [.. Enumerable.Range(0, s_poisson.Length + s_binomial.Length)];

    [Fact]
    public void TheReferenceHasEveryCaseAndNoOther()
    {
        var expectedNames = s_poisson.Select(m => ("Poisson", 0, m))
            .Concat(s_binomial.Select(b => ("Binomial", b.Trials, b.Probability)));
        Assert.Equal(expectedNames, s_distributions.Select(Parameters));

        foreach (var distribution in s_distributions)
        {
            // The upper quantiles of the largest mean do not fit in an Int32, apart from the one for a half.
            var (name, trials, parameter) = Parameters(distribution);
            var expected = name == "Poisson" && parameter == int.MaxValue
                ? s_probabilities.Select(p => (false, p)).Append((true, 0.5))
                : s_probabilities.Select(p => (false, p)).Concat(s_probabilities.Select(p => (true, p)));
            Assert.Equal(expected, Values(distribution).Select(v => (v.Upper, v.Probability)));

            IEnumerable<int> counts = name == "Poisson"
                ? s_wide
                : s_wide.Where(k => k <= trials).Concat([trials - 1, trials]).Distinct().Order();
            Assert.Equal(counts, LogProbabilities(distribution).Select(v => v.Count));
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ProbabilitiesAndTailsMatchTheReference(int index)
    {
        var distribution = Create(index);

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
        var distribution = Create(index);
        var wide = LogProbabilities(s_distributions[index]);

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
        var distribution = Create(index);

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

        foreach (var (point, (mean, k)) in points.Zip(s_poissonPoints))
        {
            // The exponent is (mean - k) - k ln(mean / k). Each of these two parts rounds about twice, and what they
            // lose does not cancel when they do.
            var parts = Math.Abs(mean - k) + (k * Math.Abs(Math.Log(mean / k)));
            AssertPoint(point, new PoissonDistribution(mean), k, 64.0 + (2.0 * parts));
        }
    }

    [Fact]
    public void BinomialPointsWhereTheExponentLosesDigitsMatchTheReference()
    {
        var points = s_reference.GetProperty("binomialPoints").EnumerateArray().ToArray();
        Assert.Equal(s_binomialPoints, points.Select(p => (
            p.GetProperty("trials").GetInt32(),
            p.GetProperty("successProbability").GetDouble(),
            p.GetProperty("count").GetInt32())));

        foreach (var (point, (trials, probability, k)) in points.Zip(s_binomialPoints))
        {
            // The exponent has the two parts of the Poisson one for the successes, and again for the failures.
            var successes = trials * probability;
            var parts = (2.0 * Math.Abs(successes - k))
                + (k * Math.Abs(Math.Log(successes / k)))
                + ((trials - k) * Math.Abs(Math.Log((trials - successes) / (trials - k))));
            AssertPoint(point, new BinomialDistribution(trials, probability), k, 64.0 + (2.0 * parts));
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

    [Fact]
    public void BinomialQuantilesThatOneRoundingCanMoveMatchTheReference()
    {
        var cutoffs = s_reference.GetProperty("binomialCutoffs").EnumerateArray().ToArray();
        Assert.Equal(s_binomialCutoffs, cutoffs.Select(c => (
            c.GetProperty("trials").GetInt32(),
            c.GetProperty("successProbability").GetDouble(),
            c.GetProperty("probability").GetDouble(),
            c.GetProperty("upper").GetBoolean())));

        foreach (var (cutoff, (trials, success, probability, isUpper)) in cutoffs.Zip(s_binomialCutoffs))
        {
            var distribution = new BinomialDistribution(trials, success);
            var expected = cutoff.GetProperty("quantile").GetInt32();
            var actual = isUpper ? distribution.UpperQuantile(probability) : distribution.Quantile(probability);
            Assert.True(expected == actual, $"{cutoff}: got {actual}.");
        }
    }

    private static void AssertPoint(JsonElement point, DiscreteDistribution distribution, int k, double steps)
    {
        AssertPart("probability", distribution.Probability(k));
        AssertPart("lowerTail", distribution.CumulativeProbability(k));
        AssertPart("upperTail", distribution.UpperProbability(k));

        var logProbability = point.GetProperty("logProbability").GetDouble();
        AssertClose(logProbability, distribution.LogProbability(k), steps * Step, $"{point}, logarithm");

        void AssertPart(string name, double actual)
        {
            var expected = point.GetProperty(name).GetDouble();
            AssertClose(expected, actual, steps * Step * expected, $"{point}, {name}");
        }
    }

    private static DiscreteDistribution Create(int index)
    {
        if (index < s_poisson.Length)
        {
            return new PoissonDistribution(s_poisson[index]);
        }

        var (trials, probability) = s_binomial[index - s_poisson.Length];
        return new BinomialDistribution(trials, probability);
    }

    private static (string Name, int Trials, double Parameter) Parameters(JsonElement distribution)
    {
        var name = distribution.GetProperty("name").GetString()!.Split(' ');
        var trials = name.Length == 3 ? int.Parse(name[1], CultureInfo.InvariantCulture) : 0;
        return (name[0], trials, double.Parse(name[^1], CultureInfo.InvariantCulture));
    }

    private static IEnumerable<(int Count, double Expected)> LogProbabilities(JsonElement distribution)
    {
        return distribution.GetProperty("logProbabilities").EnumerateArray()
            .Select(v => (v.GetProperty("count").GetInt32(), v.GetProperty("logProbability").GetDouble()));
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
