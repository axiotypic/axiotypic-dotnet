// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Distributions;

/// <summary>Checks the noncentral F distribution against related distributions, other formulas and its limits.</summary>
public sealed class NoncentralFDistributionTests
{
    private static readonly double[] s_degrees = [0.01, 0.7, 1, 2, 5, 30, 126, 1e4, 1e9, 1e15];

    [Fact]
    public void ZeroNoncentrality_GivesTheCentralDistribution()
    {
        foreach (var numerator in s_degrees)
        {
            foreach (var denominator in s_degrees)
            {
                var central = new FDistribution(numerator, denominator);
                var distribution = new NoncentralFDistribution(numerator, denominator, 0);

                foreach (var x in new[] { 1e-300, 1e-5, 0.3, 1.0, 1.7, 6.0, 1e200 })
                {
                    AssertRelative(central.UpperProbability(x), distribution.UpperProbability(x), 1e-12);
                    AssertRelative(central.CumulativeProbability(x), distribution.CumulativeProbability(x), 1e-12);
                    AssertRelative(central.Density(x), distribution.Density(x), 1e-12);
                }

                AssertRelative(central.UpperQuantile(0.05), distribution.UpperQuantile(0.05), 1e-12);
                AssertRelative(central.Mean, distribution.Mean, 1e-15);
                AssertRelative(central.Variance, distribution.Variance, 1e-14);
            }
        }
    }

    [Fact]
    public void OneDegreeOfFreedomInTheNumerator_GivesTheSquareOfANoncentralT()
    {
        foreach (var denominator in s_degrees)
        {
            foreach (var noncentrality in new[] { 0.01, 0.8, 3.0, 9.0, 20.0, 45.0, 1_000.0 })
            {
                var t = new NoncentralStudentTDistribution(denominator, noncentrality);
                var f = new NoncentralFDistribution(1, denominator, noncentrality * noncentrality);

                foreach (var shift in new[] { -5.0, -1.0, 0.0, 1.5, 6.0 })
                {
                    var root = Math.Max(0.1, noncentrality + shift);
                    var upper = t.UpperProbability(root) + t.CumulativeProbability(-root);
                    var lower = t.ProbabilityBetween(-root, root);
                    AssertRelative(upper, f.UpperProbability(root * root), 2e-11);
                    AssertRelative(lower, f.CumulativeProbability(root * root), 2e-9);
                }
            }
        }
    }

    [Fact]
    public void SpacedTerms_GiveTheSumOfEveryTerm()
    {
        // The sum takes every term until the peak is at 100, and then skips some. The terms add up to the same sum either way.
        foreach (var noncentrality in new[] { 150.0, 198.0, 202.0, 260.0, 1_000.0, 40_000.0 })
        {
            foreach (var (numerator, denominator) in new[] { (1.0, 5.0), (3.0, 1e6), (40.0, 60.0), (900.0, 12.0), (2e4, 3e4) })
            {
                var distribution = new NoncentralFDistribution(numerator, denominator, noncentrality);
                var weights = new PoissonDistribution(0.5 * noncentrality);

                foreach (var multiple in new[] { 0.4, 0.8, 1.0, 1.1, 2.0 })
                {
                    var x = multiple * (1 + (noncentrality / numerator));
                    var (lower, upper) = (0.0, 0.0);
                    var spread = 40 * Math.Sqrt(noncentrality);
                    for (var count = (int)Math.Max(0, (0.5 * noncentrality) - spread); count < (0.5 * noncentrality) + spread; count++)
                    {
                        // A term is a central distribution with two more degrees of freedom for each count.
                        var degrees = numerator + (2.0 * count);
                        var central = new FDistribution(degrees, denominator);
                        lower += weights.Probability(count) * central.CumulativeProbability(x * numerator / degrees);
                        upper += weights.Probability(count) * central.UpperProbability(x * numerator / degrees);
                    }

                    // The rounding of each argument above moves a tail by its density.
                    var smaller = Math.Min(lower, upper);
                    var limit = 1e-12 + (smaller > 0.0 ? 4e-15 * x * distribution.Density(x) / smaller : 0.0);
                    AssertRelative(lower, distribution.CumulativeProbability(x), limit);
                    AssertRelative(upper, distribution.UpperProbability(x), limit);
                }
            }
        }
    }

    [Fact]
    public void ManyDegreesOfFreedom_InTheDenominator_GiveSumsOfSquares()
    {
        // The square of a normal value with mean δ is above x² with this probability.
        var distribution = new NoncentralFDistribution(1, 1e15, 9);
        foreach (var root in new[] { 0.5, 2.0, 3.0, 4.5, 6.0 })
        {
            var expected = NormalDistribution.Standard.UpperProbability(root - 3)
                + NormalDistribution.Standard.CumulativeProbability(-root - 3);
            AssertRelative(expected, distribution.UpperProbability(root * root), 1e-12);
        }
    }

    [Fact]
    public void SimulatedValues_FollowTheDistribution()
    {
        // Three squares of normal values, whose squared means add up to 5, over an average of seven squares.
        double[] means = [2.0, 1.0, 0.0];
        var distribution = new NoncentralFDistribution(3, 7, 5);
        var random = new Axiotypic.Numerics.RandomNumbers.Pcg64Dxsm(17);
        const int Count = 100_000;
        var values = new double[Count];
        var buffer = new double[7];

        for (var i = 0; i < Count; i++)
        {
            NormalDistribution.Standard.Sample(buffer, random);
            var denominator = buffer.Sum(value => value * value) / 7;
            NormalDistribution.Standard.Sample(buffer.AsSpan(0, 3), random);
            values[i] = means.Select((mean, j) => (mean + buffer[j]) * (mean + buffer[j])).Sum() / 3 / denominator;
        }

        foreach (var x in new[] { 0.5, 1.5, 2.5, 4.35, 8.0 })
        {
            var probability = distribution.UpperProbability(x);
            var error = Math.Sqrt(probability * (1 - probability) / Count);
            Assert.InRange(values.Count(value => value > x) / (double)Count, probability - (4 * error), probability + (4 * error));
        }
    }

    [Fact]
    public void Probability_RisesWithTheNoncentrality_AndWithTheArgument()
    {
        // A step in the sum must not leave a step in the result, so follow it closely where the spacing changes.
        var last = 0.0;
        for (var noncentrality = 190.0; noncentrality < 215.0; noncentrality += 0.01)
        {
            var upper = new NoncentralFDistribution(4, 50, noncentrality).UpperProbability(55);
            Assert.True(upper > last, $"The probability falls at {noncentrality}.");
            last = upper;
        }

        var distribution = new NoncentralFDistribution(4, 50, 400);
        last = 0.0;
        for (var x = 40.0; x < 200.0; x += 0.05)
        {
            var lower = distribution.CumulativeProbability(x);
            Assert.True(lower > last, $"The probability falls at {x}.");
            last = lower;
        }
    }

    [Fact]
    public void Density_IsTheSlopeOfTheProbability()
    {
        foreach (var (numerator, denominator, noncentrality) in new[] { (0.5, 3.0, 2.0), (4.0, 9.0, 30.0), (25.0, 1e5, 900.0) })
        {
            var distribution = new NoncentralFDistribution(numerator, denominator, noncentrality);
            foreach (var probability in new[] { 0.02, 0.4, 0.7, 0.99 })
            {
                var x = distribution.Quantile(probability);
                var step = 1e-5 * x;
                var slope = distribution.ProbabilityBetween(x - step, x + step) / (2 * step);
                AssertRelative(slope, distribution.Density(x), 1e-6);
                Assert.Equal(Math.Log(distribution.Density(x)), distribution.LogDensity(x), 1e-12);
            }
        }
    }

    [Fact]
    public void ValuesAtTheEnds_AreExact()
    {
        var distribution = new NoncentralFDistribution(5, 8, 2);
        Assert.Equal(0.0, distribution.CumulativeProbability(0));
        Assert.Equal(1.0, distribution.UpperProbability(-1));
        Assert.Equal(0.0, distribution.UpperProbability(double.PositiveInfinity));
        Assert.Equal(0.0, distribution.Quantile(0));
        Assert.Equal(double.PositiveInfinity, distribution.Quantile(1));
        Assert.Equal(double.NaN, distribution.Density(double.NaN));

        // With two degrees of freedom the density at zero is the weight of the first term. With fewer it has no limit.
        Assert.Equal(0.0, distribution.Density(0));
        AssertRelative(Math.Exp(-1), new NoncentralFDistribution(2, 8, 2).Density(0), 1e-15);
        Assert.Equal(-500.0, new NoncentralFDistribution(2, 8, 1_000).LogDensity(0));
        Assert.Equal(double.PositiveInfinity, new NoncentralFDistribution(1.9, 8, 2).Density(0));
    }

    [Fact]
    public void LogDensity_IsFinite_WhereTheDensityIsTooSmall()
    {
        // The first case is a central distribution to the last digit, and the second has all its weight on far larger values.
        var tiny = new NoncentralFDistribution(40, 60, 1e-30);
        Assert.Equal(0.0, tiny.Density(1e-30));
        AssertRelative(new FDistribution(40, 60).LogDensity(1e-30), tiny.LogDensity(1e-30), 1e-14);

        var far = new NoncentralFDistribution(2, 1e6, 1e4);
        Assert.Equal(0.0, far.Density(0.01));
        Assert.InRange(far.LogDensity(0.01), -5_000, -4_800);
    }

    [Theory]
    [InlineData(0.01, 1488.0, 1.193626841514697e-36)]
    [InlineData(0.01, 1492.0, 0.4273672709334875)]
    public void Quantile_AllowsWeightsBelowTheRangeOfADouble(double numerator, double noncentrality, double expected)
    {
        // With two degrees of freedom in the denominator the series adds up to z^a exp(-λ (1 - z) / 2), where a is half of the
        // numerator and z = a x / (1 + a x). At its smallest a double has one digit, so the expected value solves this for the
        // logarithm of double.Epsilon.
        var distribution = new NoncentralFDistribution(numerator, 2, noncentrality);
        AssertRelative(expected, distribution.Quantile(double.Epsilon), 1e-10);
    }

    [Fact]
    public void LowerTail_AddsTermsBelowTheRangeOfADouble()
    {
        foreach (var noncentrality in new[] { 1e3, 1e6, 1e10, 1e14 })
        {
            foreach (var exponent in new[] { 600.0, 690.0, 700.0, 706.0, 720.0, 730.0 })
            {
                var x = (noncentrality / exponent) - 2.0;
                if (x <= 0.0)
                {
                    continue;
                }

                // The same closed form for one degree of freedom in the numerator. A subnormal number has fewer digits.
                var expected = Math.Exp((0.5 * Math.Log(x / (x + 2.0))) - (noncentrality / (x + 2.0)));
                var actual = new NoncentralFDistribution(1, 2, noncentrality).CumulativeProbability(x);
                Assert.True(
                    Math.Abs(actual - expected) <= (1e-11 * expected) + (2.0 * double.Epsilon),
                    $"λ {noncentrality}, x {x:R}: expected {expected:R}, got {actual:R}.");
            }
        }
    }

    [Theory]
    [InlineData(0.0099, 5, "numeratorDegreesOfFreedom")]
    [InlineData(double.NaN, 5, "numeratorDegreesOfFreedom")]
    [InlineData(5, 1.1e15, "denominatorDegreesOfFreedom")]
    [InlineData(5, 0, "denominatorDegreesOfFreedom")]
    public void DegreesOfFreedom_OutOfRange_AreRefused(double numerator, double denominator, string name)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => new NoncentralFDistribution(numerator, denominator, 1));
        Assert.Equal(name, error.ParamName);
    }

    [Theory]
    [InlineData(-1e-300)]
    [InlineData(1.1e15)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public void Noncentrality_OutOfRange_IsRefused(double value)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => new NoncentralFDistribution(5, 5, value));
        Assert.Equal("noncentrality", error.ParamName);
    }

    private static void AssertRelative(double expected, double actual, double tolerance)
    {
        Assert.True(
            expected.Equals(actual) || Math.Abs(actual - expected) <= tolerance * Math.Abs(expected),
            $"Expected {expected:R}, got {actual:R}.");
    }
}
