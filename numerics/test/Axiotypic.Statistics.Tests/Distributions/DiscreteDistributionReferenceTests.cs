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

    private static readonly (int Population, int Successes, int Draws)[] s_hypergeometric =
    [
        (2, 1, 1), (13, 10, 5), (52, 13, 13), (100, 50, 50), (112, 56, 56), (1000, 3, 500), (1000, 997, 500),
        (int.MaxValue, 2, 1_000_000_000), (150, 75, 40), (151, 75, 75), (1000, 400, 300), (10000, 100, 100),
        (12345, 6789, 9012), (1_000_000, 500, 1000), (1_000_000, 500_000, 500_000), (100_000_000, 10_000, 30_000_000),
        (int.MaxValue, 100_000, 100_000), (int.MaxValue - 1, (1 << 30) - 1, 1 << 30),
        (int.MaxValue, 1_500_000_000, 1_000_000_000),
        (int.MaxValue, int.MaxValue - 1_000_000, int.MaxValue - 1_000_000),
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

    private static readonly (int Population, int Successes, int Draws, int Count)[] s_hypergeometricPoints =
    [
        (5000, 1000, 2000, 250), (5000, 1000, 2000, 560), (40000, 20000, 30000, 14000), (1_000_000, 2000, 3000, 80),
        (1_000_000, 100_000, 100_000, 7000), (1_000_000, 100_000, 100_000, 13500), (3000, 1500, 1500, 1010),
    ];

    private static readonly (double Mean, double Precision)[] s_negativeBinomial =
    [
        (6, 3), (1, 1), (2.5, 1), (6, 2.5), (100, 12.5), (745.2, 30.25), (1000, 1e4), (12345.678, 300), (1e6, 1e5),
        (3.7, 0.5), (3.7, 0.4999), (0.01, 0.7), (100, 0.3), (12345.678, 0.05), (50, 1e-6), (1e-10, 1e-5), (0.02, 1e-300),
        (3e-300, 2), (5e-324, 0.3), (3e-300, 1e12), (30.25, 1e8), (0.3, 1e12), (1e4, 1e20), (745.2, 4e34),
        (745.2, 1e300), (1e6, 2.5), (1.5e9 + (1.0 / 3.0), 0.75), (int.MaxValue, 0.001), (int.MaxValue, 40),
        (1e8 + 0.5, 3e7),
    ];

    private static readonly (double Mean, double Precision, int Count)[] s_negativeBinomialPoints =
    [
        (45556905.021378025, 201.5197463271787, 74557887), (97887.88704722348, 364.2745546160074, 167353),
        (202481179.6209485, 257.4102477356372, 331232815), (2440.3801094639143, 136.8910592741241, 4275),
        (85321.8150656891, 466.12713179657686, 139537), (934.9432979531845, 169.29239543159377, 2104),
        (124.85924890370516, 841.4385559535436, 638), (109.16331207943585, 61292058185.429726, 70),
    ];

    private static readonly (double Mean, double Precision, double Probability, bool Upper)[] s_negativeBinomialCutoffs =
    [
        (1, 1, 0.5, false), (1, 1, 0.5, true), (1, 1, 0.75, false), (1, 1, 0.25, true), (1, 1, 1.0 / (1 << 20), true),
        (3, 1, 0.4375, false), (3, 1, 0.5625, true), (6, 2, 0.15625, false), (6, 2, 0.84375, true),
        (1.5, 0.5, 203.0 / 256.0, false), (1.5, 0.5, 53.0 / 256.0, true), (3.75, 0.25, 769793.0 / (1 << 20), false),
        (3.75, 0.25, 278783.0 / (1 << 20), true), (3.5, 4.5, 215154873.0 / (1 << 29), false),
        (3.5, 4.5, 321716039.0 / (1 << 29), true), (301.5, 100.5, 2.3764139592332235e-59, false),
        (2097149, 3, 2.9273395843116796e-17, false),
        (2, 2, 0.5, false), (3, 3, 0.5, true), (10, 10, 0.5, false), (61, 61, 0.5, true), (501, 501, 0.5, false),
        (501, 501, 0.5, true),
    ];

    private static readonly JsonElement s_reference = ReferenceFile.Load("discrete_distributions.json");

    private static readonly JsonElement[] s_distributions =
        [.. s_reference.GetProperty("distributions").EnumerateArray()];

    // The cases come from this file and not from the reference, so that a case missing there fails.
    public static TheoryData<int> Cases =>
    [
        .. Enumerable.Range(
            0, s_poisson.Length + s_binomial.Length + s_hypergeometric.Length + s_negativeBinomial.Length),
    ];

    [Fact]
    public void TheReferenceHasEveryCaseAndNoOther()
    {
        (string Name, double[] Parameters)[] expected =
        [
            .. s_poisson.Select(m => ("Poisson", new[] { m })),
            .. s_binomial.Select(b => ("Binomial", new[] { b.Trials, b.Probability })),
            .. s_hypergeometric.Select(h => ("Hypergeometric", new double[] { h.Population, h.Successes, h.Draws })),
            .. s_negativeBinomial.Select(n => ("NegativeBinomial", new[] { n.Mean, n.Precision })),
        ];
        Assert.Equal(expected.Select(e => e.Name), s_distributions.Select(d => Parameters(d).Name));
        Assert.Equal(expected.Select(e => e.Parameters), s_distributions.Select(d => Parameters(d).Values));

        // A negative binomial count can be over the largest int with an ordinary mean.
        var omitted = 0;

        for (var i = 0; i < s_distributions.Length; i++)
        {
            // The upper quantiles of the largest mean do not fit in an Int32, apart from the one for a half.
            var distribution = s_distributions[i];
            var (name, parameters) = expected[i];
            var probabilities = name == "Poisson" && parameters[0] == int.MaxValue
                ? s_probabilities.Select(p => (false, p)).Append((true, 0.5))
                : s_probabilities.Select(p => (false, p)).Concat(s_probabilities.Select(p => (true, p)));
            var values = Values(distribution).Select(v => (v.Upper, v.Probability)).ToArray();

            if (name == "NegativeBinomial")
            {
                foreach (var (isUpper, p) in probabilities.Except(values))
                {
                    var count = Create(i);
                    Assert.Throws<OverflowException>(() => isUpper ? count.UpperQuantile(p) : count.Quantile(p));
                    omitted++;
                }

                probabilities = probabilities.Intersect(values);
            }

            Assert.Equal(probabilities, values);

            var (smallest, largest) = name switch
            {
                "Poisson" or "NegativeBinomial" => (0, int.MaxValue),
                "Binomial" => (0, (int)parameters[0]),
                _ => ((HypergeometricDistribution)Create(i)).Support,
            };
            var counts = name is "Poisson" or "NegativeBinomial" ? s_wide : s_wide.Concat([smallest, largest - 1, largest]);
            Assert.Equal(
                counts.Where(k => k >= smallest && k <= largest).Distinct().Order(),
                LogProbabilities(distribution).Select(v => v.Count));
        }

        Assert.Equal(23, omitted);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ProbabilitiesAndTailsMatchTheReference(int index)
    {
        var distribution = Create(index);

        foreach (var value in Values(s_distributions[index]))
        {
            var k = value.Quantile;
            var steps = distribution switch
            {
                HypergeometricDistribution h => CountRoundings.Hypergeometric(h, k),
                NegativeBinomialDistribution n => CountRoundings.NegativeBinomial(n, k),
                _ => 0.0,
            };
            var tailSteps = distribution is NegativeBinomialDistribution b
                ? CountRoundings.NegativeBinomialTail(b, k)
                : steps;
            AssertRelative(value.ProbabilityOfCount, distribution.Probability(k), $"{value}, probability", steps);
            AssertRelative(value.LowerTail, distribution.CumulativeProbability(k), $"{value}, lower", tailSteps);
            AssertRelative(value.UpperTail, distribution.UpperProbability(k), $"{value}, upper", tailSteps);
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
    public void HypergeometricPointsFarFromTheMeanMatchTheReference()
    {
        var points = s_reference.GetProperty("hypergeometricPoints").EnumerateArray().ToArray();
        Assert.Equal(s_hypergeometricPoints, points.Select(p => (
            p.GetProperty("population").GetInt32(),
            p.GetProperty("successes").GetInt32(),
            p.GetProperty("draws").GetInt32(),
            p.GetProperty("count").GetInt32())));

        foreach (var (point, (population, successes, draws, k)) in points.Zip(s_hypergeometricPoints))
        {
            var distribution = new HypergeometricDistribution(population, successes, draws);
            AssertPoint(point, distribution, k, CountRoundings.Hypergeometric(distribution, k));
        }
    }

    [Fact]
    public void NegativeBinomialPointsWhereTheExponentLosesDigitsMatchTheReference()
    {
        var points = s_reference.GetProperty("negativeBinomialPoints").EnumerateArray().ToArray();
        Assert.Equal(s_negativeBinomialPoints, points.Select(p => (
            p.GetProperty("mean").GetDouble(), p.GetProperty("precision").GetDouble(), p.GetProperty("count").GetInt32())));

        foreach (var (point, (mean, precision, k)) in points.Zip(s_negativeBinomialPoints))
        {
            var distribution = new NegativeBinomialDistribution(mean, precision);
            AssertPoint(
                point,
                distribution,
                k,
                CountRoundings.NegativeBinomial(distribution, k),
                CountRoundings.NegativeBinomialTail(distribution, k));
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

    [Fact]
    public void NegativeBinomialQuantilesThatOneRoundingCanMoveMatchTheReference()
    {
        var cutoffs = s_reference.GetProperty("negativeBinomialCutoffs").EnumerateArray().ToArray();
        Assert.Equal(s_negativeBinomialCutoffs, cutoffs.Select(c => (
            c.GetProperty("mean").GetDouble(),
            c.GetProperty("precision").GetDouble(),
            c.GetProperty("probability").GetDouble(),
            c.GetProperty("upper").GetBoolean())));

        foreach (var (cutoff, (mean, precision, probability, isUpper)) in cutoffs.Zip(s_negativeBinomialCutoffs))
        {
            var distribution = new NegativeBinomialDistribution(mean, precision);
            var expected = cutoff.GetProperty("quantile").GetInt32();
            var actual = isUpper ? distribution.UpperQuantile(probability) : distribution.Quantile(probability);
            Assert.True(expected == actual, $"{cutoff}: got {actual}.");
        }
    }

    private static void AssertPoint(
        JsonElement point, DiscreteDistribution distribution, int k, double steps, double? tailSteps = null)
    {
        AssertPart("probability", distribution.Probability(k), steps);
        AssertPart("lowerTail", distribution.CumulativeProbability(k), tailSteps ?? steps);
        AssertPart("upperTail", distribution.UpperProbability(k), tailSteps ?? steps);

        var logProbability = point.GetProperty("logProbability").GetDouble();
        AssertClose(logProbability, distribution.LogProbability(k), steps * Step, $"{point}, logarithm");

        void AssertPart(string name, double actual, double allowed)
        {
            var expected = point.GetProperty(name).GetDouble();
            AssertClose(expected, actual, allowed * Step * expected, $"{point}, {name}");
        }
    }

    private static DiscreteDistribution Create(int index)
    {
        if (index < s_poisson.Length)
        {
            return new PoissonDistribution(s_poisson[index]);
        }

        index -= s_poisson.Length;
        if (index < s_binomial.Length)
        {
            var (trials, probability) = s_binomial[index];
            return new BinomialDistribution(trials, probability);
        }

        index -= s_binomial.Length;
        if (index < s_hypergeometric.Length)
        {
            var (population, successes, draws) = s_hypergeometric[index];
            return new HypergeometricDistribution(population, successes, draws);
        }

        var (mean, precision) = s_negativeBinomial[index - s_hypergeometric.Length];
        return new NegativeBinomialDistribution(mean, precision);
    }

    private static (string Name, double[] Values) Parameters(JsonElement distribution)
    {
        var name = distribution.GetProperty("name").GetString()!.Split(' ');
        return (name[0], [.. name.Skip(1).Select(v => double.Parse(v, CultureInfo.InvariantCulture))]);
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
    /// small probability carries its own rounding, which grows with its logarithm. A distribution can need more steps
    /// where the parts of the exponent are larger than their sum.
    /// </summary>
    private static void AssertRelative(double expected, double actual, string what, double leastSteps)
    {
        // A probability too small for a normal number has fewer digits.
        var steps = expected == 0.0 ? 0.0 : Math.Max(leastSteps, 64.0 + (4.0 * Math.Abs(Math.Log(expected))));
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
