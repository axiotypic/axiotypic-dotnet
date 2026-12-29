// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// Compares the distributions with values that <c>ReferenceValues/distributions.py</c> calculates with at least 50
/// digits, for probabilities from 1e-300 up in each tail.
/// </summary>
public sealed class DistributionReferenceTests
{
    private const double Step = 1.0 / (1L << 53);

    private static readonly JsonElement s_reference = ReferenceFile.Load("distributions.json");

    private static readonly JsonElement s_distributions = s_reference.GetProperty("distributions");

    private static readonly JsonElement s_fits = s_reference.GetProperty("fits");

    public static TheoryData<string> Names => ReferenceFile.Names(s_distributions);

    public static TheoryData<string> FitNames => ReferenceFile.Names(s_fits);

    [Theory]
    [MemberData(nameof(Names))]
    public void Tails_MatchTheReference(string name)
    {
        var distribution = Create(name);

        foreach (var point in Points(name))
        {
            var limit = Limit(distribution, point.SmallerTail) + Condition(distribution, point);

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
            var limit = Limit(distribution, point.SmallerTail) + Condition(distribution, point);
            AssertClose(point.Density, distribution.Density(point.Argument), limit, $"{point}, density");
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void LogDensity_MatchesTheReference(string name)
    {
        var distribution = Create(name);
        var wide = ReferenceFile.Find(s_distributions, name).GetProperty("logDensities").EnumerateArray()
            .Select(p => (p.GetProperty("argument").GetDouble(), p.GetProperty("logDensity").GetDouble()))
            .ToArray();

        // These arguments run from the smallest number to near the largest, so that the density is out of range at some.
        // A share has only those below one.
        Assert.True(
            wide.Length >= (distribution is BetaDistribution ? 11 : 17),
            $"{name} has {wide.Length} arguments for the log density alone.");

        foreach (var (x, expected) in Points(name).Select(p => (p.Argument, p.LogDensity)).Concat(wide))
        {
            var actual = distribution.LogDensity(x);
            var error = Math.Abs(actual - expected);

            // An error here is a relative error in the density. The parts that the logarithm adds up are not much larger
            // than the result, or than one, and each carries a few roundings. The limit must stay finite for the largest
            // logarithms, or an infinite error would pass.
            var limit = 32.0 * Step * (1.0 + Math.Abs(expected));
            Assert.True(
                double.IsFinite(limit) && error <= limit,
                $"{name} at {x:R}: expected {expected:R}, got {actual:R}, {error / Step:F1} steps out.");
        }
    }

    [Theory]
    [MemberData(nameof(FitNames))]
    public void FromInterval_MatchesTheReference(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var fit = ReferenceFile.Find(s_fits, name);
        var (lower, upper) = (fit.GetProperty("lower").GetDouble(), fit.GetProperty("upper").GetDouble());
        var level = fit.GetProperty("level").GetDouble();
        var expected = ReferenceFile.Doubles(fit.GetProperty("parameters"));
        var sensitivity = ReferenceFile.Doubles(fit.GetProperty("sensitivity"));
        var densities = ReferenceFile.Doubles(fit.GetProperty("densities"));

        ContinuousDistribution distribution = name.StartsWith("Gamma", StringComparison.Ordinal)
            ? GammaDistribution.FromInterval(lower, upper, level)
            : BetaDistribution.FromInterval(lower, upper, level);

        double[] actual = distribution switch
        {
            GammaDistribution gamma => [gamma.Shape, gamma.Rate],
            BetaDistribution beta => [beta.Alpha, beta.Beta],
            _ => [],
        };

        Assert.Equal(expected.Length, actual.Length);

        // The ends have their own rounding, as the arguments of the tails do.
        var tail = 0.5 * (1.0 - level);
        var condition = 2.0 * Math.Max(lower * densities[0], upper * densities[1]) / tail;

        for (var i = 0; i < expected.Length; i++)
        {
            // The sensitivity is how far a relative error in the tails moves a parameter.
            var limit = 16.0 + (sensitivity[i] * (Limit(distribution, tail) + condition));
            Assert.True(limit < 1e8, $"The limit is {limit}.");
            AssertClose(expected[i], actual[i], limit, $"parameter {i}");
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Quantiles_MatchTheReference(string name)
    {
        var distribution = Create(name);

        foreach (var entry in ReferenceFile.Find(s_distributions, name).GetProperty("quantiles").EnumerateArray())
        {
            var probability = entry.GetProperty("probability").GetDouble();
            var upper = entry.GetProperty("upper").GetBoolean();
            var expected = entry.GetProperty("value").GetDouble();
            var actual = upper ? distribution.UpperQuantile(probability) : distribution.Quantile(probability);

            var slope = entry.GetProperty("slope").GetDouble();

            if (probability > 0.25 && distribution is NormalDistribution or StudentTDistribution)
            {
                // Near the center the quantile comes from the probability between it and zero, on both sides.
                slope *= 2.0 * probability / (1.0 - (2.0 * probability));
            }

            // An error in the probability moves the quantile by the inverse of the slope.
            var limit = (Limit(distribution, probability) / slope) + 16.0;

            Assert.True(limit < 1e5, $"The limit at {probability:R} is {limit}.");
            AssertClose(expected, actual, limit, $"{(upper ? "upper" : "lower")} quantile of {probability:R}");
        }
    }

    [Fact]
    public void NormalDistribution_IsAccurateToTheLastDigits()
    {
        var normal = NormalDistribution.Standard;

        foreach (var point in Points("Normal"))
        {
            AssertClose(point.Lower, normal.CumulativeProbability(point.Argument), 6.0, $"{point}, lower");
            AssertClose(point.Upper, normal.UpperProbability(point.Argument), 6.0, $"{point}, upper");
            AssertClose(point.Density, normal.Density(point.Argument), 6.0, $"{point}, density");
        }
    }

    [Theory]
    [InlineData("Normal", 0.975, 1.960)]
    [InlineData("Normal", 0.995, 2.576)]
    [InlineData("StudentT 1", 0.975, 12.706)]
    [InlineData("StudentT 10", 0.975, 2.228)]
    [InlineData("StudentT 30", 0.95, 1.697)]
    [InlineData("ChiSquared 1", 0.95, 3.841)]
    [InlineData("ChiSquared 10", 0.95, 18.307)]
    [InlineData("F 1 10", 0.95, 4.965)]
    [InlineData("F 12 30", 0.95, 2.092)]
    public void Quantiles_MatchPrintedTables(string name, double probability, double expected)
    {
        Assert.Equal(expected, Create(name).Quantile(probability), 0.00051);
    }

    /// <summary>
    /// Gets the steps of rounding to allow. The exponent of a small probability carries its own rounding, which grows
    /// with its logarithm. Below one degree of freedom, or a shape of a half, a tail of a few hundredths can be one less the other tail,
    /// which loses a digit or two.
    /// </summary>
    private static double Limit(ContinuousDistribution distribution, double probability)
    {
        var isSubtracted = distribution is ChiSquaredDistribution { DegreesOfFreedom: < 1.0 }
            or FDistribution { NumeratorDegreesOfFreedom: < 1.0 }
            or FDistribution { DenominatorDegreesOfFreedom: < 1.0 }
            or GammaDistribution { Shape: < 0.5 }
            or BetaDistribution { Alpha: < 0.5 }
            or BetaDistribution { Beta: < 0.5 };

        return (isSubtracted ? 200.0 : 64.0) + (4.0 * Math.Abs(Math.Log(probability)));
    }

    /// <summary>Gets how many times a relative change in the argument is magnified in the smaller tail.</summary>
    private static double Condition(ContinuousDistribution distribution, Point point)
    {
        // The distance from a location has its own rounding.
        var location = distribution is StudentTDistribution t ? t.Location : 0.0;
        var size = Math.Max(Math.Abs(point.Argument), Math.Abs(point.Argument - location));
        return 2.0 * size * point.Density / point.SmallerTail;
    }

    private static void AssertClose(double expected, double actual, double steps, string what)
    {
        var error = Math.Abs(actual - expected);
        var limit = steps * Step * Math.Abs(expected);

        Assert.True(
            double.IsFinite(limit) && error <= limit,
            $"{what}: expected {expected:R}, got {actual:R}, {error / Math.Abs(expected) / Step:F1} steps out.");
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

    private static ContinuousDistribution Create(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var parts = name.Split(' ');
        var parameters = parts.Skip(1).Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray();

        return parts[0] switch
        {
            "Normal" => NormalDistribution.Standard,
            "ChiSquared" => new ChiSquaredDistribution(parameters[0]),
            "StudentT" => new StudentTDistribution(parameters[0]),
            "MovedStudentT" => new StudentTDistribution(parameters[0], parameters[1], parameters[2]),
            "HalfStudentT" => new HalfStudentTDistribution(parameters[0], parameters[1]),
            "HalfNormal" => new HalfNormalDistribution(parameters[0]),
            "Exponential" => new ExponentialDistribution(parameters[0]),
            "Gamma" => new GammaDistribution(parameters[0], parameters[1]),
            "Beta" => new BetaDistribution(parameters[0], parameters[1]),
            "F" => new FDistribution(parameters[0], parameters[1]),
            _ => throw new ArgumentException($"There is no distribution for {name}.", nameof(name)),
        };
    }

    private sealed record Point(double Argument, double Density, double LogDensity, double Lower, double Upper)
    {
        public double SmallerTail => Math.Min(Lower, Upper);
    }
}
