// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Distributions;

/// <summary>Checks the noncentral t distribution against closed forms, related distributions and its limits.</summary>
public sealed class NoncentralStudentTDistributionTests
{
    private static readonly double[] s_degrees = [0.01, 0.7, 1, 3.9, 4, 30, 126, 1e4, 1e9, 1e15];

    [Fact]
    public void ZeroNoncentrality_GivesTheCentralDistribution()
    {
        foreach (var degrees in s_degrees)
        {
            var central = new StudentTDistribution(degrees);
            var distribution = new NoncentralStudentTDistribution(degrees, 0);

            foreach (var x in new[] { 1e-200, 0.3, 1.0, 2.2, 6.0, 12.0 })
            {
                AssertRelative(central.UpperProbability(x), distribution.UpperProbability(x), 1e-13);
                AssertRelative(central.CumulativeProbability(-x), distribution.CumulativeProbability(-x), 1e-13);
                AssertRelative(central.Density(x), distribution.Density(x), 1e-13);
                AssertRelative(central.Density(x), distribution.Density(-x), 1e-13);
            }

            AssertRelative(central.UpperQuantile(0.025), distribution.UpperQuantile(0.025), 1e-12);
            Assert.Equal(0.0, distribution.Quantile(0.5));
            Assert.Equal(0.5, distribution.CumulativeProbability(0));
        }
    }

    [Fact]
    public void ManyDegreesOfFreedom_GiveAMovedNormalDistribution()
    {
        var normal = new NormalDistribution(3, 1);
        var distribution = new NoncentralStudentTDistribution(1e15, 3);

        foreach (var x in new[] { -2.0, 0.0, 1.0, 3.0, 3.5, 8.0 })
        {
            // The scale differs from one by about 2e-8 and averages to one, so the difference is far smaller.
            AssertRelative(normal.CumulativeProbability(x), distribution.CumulativeProbability(x), 1e-12);
            AssertRelative(normal.UpperProbability(x), distribution.UpperProbability(x), 1e-12);
        }
    }

    [Fact]
    public void OppositeNoncentrality_MirrorsTheDistribution()
    {
        foreach (var degrees in s_degrees)
        {
            var right = new NoncentralStudentTDistribution(degrees, 2.3);
            var left = new NoncentralStudentTDistribution(degrees, -2.3);

            foreach (var x in new[] { -4.0, -0.2, 0.0, 1.0, 2.3, 50.0 })
            {
                Assert.Equal(right.UpperProbability(x), left.CumulativeProbability(-x));
                Assert.Equal(right.Density(x), left.Density(-x));
            }

            Assert.Equal(right.UpperQuantile(0.1), -left.Quantile(0.1));
            Assert.Equal(right.Variance, left.Variance);
            Assert.Equal(right.Mean, -left.Mean);
        }
    }

    [Fact]
    public void Quantiles_CloseToZero_AreOnTheRightSide()
    {
        // A value is negative with the probability that a standard normal one is below -2.
        var distribution = new NoncentralStudentTDistribution(7, 2);
        var below = NormalDistribution.Standard.CumulativeProbability(-2);

        Assert.Equal(0.0, distribution.Quantile(below), 1e-14);
        foreach (var change in new[] { 1e-3, 1e-8, 1e-12 })
        {
            var density = distribution.Density(0);
            var expected = below * change / density;
            Assert.Equal(expected, distribution.Quantile(below * (1 + change)), (0.01 * expected) + 1e-15);
            Assert.Equal(-expected, distribution.Quantile(below * (1 - change)), (0.01 * expected) + 1e-15);
        }
    }

    [Fact]
    public void ProbabilitiesAtTheEnds_AreExact()
    {
        var distribution = new NoncentralStudentTDistribution(5, 2);

        Assert.Equal(0.0, distribution.CumulativeProbability(double.NegativeInfinity));
        Assert.Equal(1.0, distribution.CumulativeProbability(double.PositiveInfinity));
        Assert.Equal(0.0, distribution.UpperProbability(double.PositiveInfinity));
        Assert.Equal(double.NegativeInfinity, distribution.Quantile(0));
        Assert.Equal(double.PositiveInfinity, distribution.Quantile(1));
        Assert.Equal(0.0, distribution.Density(double.NegativeInfinity));
        Assert.Equal(double.NaN, distribution.Density(double.NaN));
        Assert.Equal(double.NegativeInfinity, distribution.Minimum);
        Assert.Equal(double.PositiveInfinity, distribution.Maximum);
    }

    [Fact]
    public void Tails_AreRight_AtEveryStepOfADenseSweep()
    {
        // The sums behind a tail can agree by chance before they are close to it. That happens in narrow ranges of the
        // argument, which a few separate points miss.
        foreach (var degrees in new[] { 2.5, 3.0, 3.9 })
        {
            var central = new StudentTDistribution(degrees);
            var distribution = new NoncentralStudentTDistribution(degrees, 0);

            for (var i = 1; i <= 20_000; i++)
            {
                var x = i / 4_000.0;
                AssertRelative(central.UpperProbability(x), distribution.UpperProbability(x), 1e-13);
            }
        }
    }

    [Theory]
    [InlineData(2.0, 0.0, 0.908919, 0.770332854784995473)]
    [InlineData(2.0, 0.016285, 1.010676, 0.786392923543966475)]
    [InlineData(2.5536395116378654, 0.07305585647609823, -0.8578348422049858, 0.211401585032384439)]
    [InlineData(3.0, 3.0, -0.1564148434, 0.000849166199927678331)]
    [InlineData(2.0, 2.7, -0.2927248339, 0.00167060438456805189)]
    [InlineData(1.0, 1.0, -0.7591374076, 0.070038235988477743)]
    [InlineData(4.0, 5.74573004762963, 2.7764451052, 0.0140900502445692805)]
    public void CumulativeProbability_IsRight_WhereEarlySumsAgreeByChance(
        double degrees, double noncentrality, double x, double expected)
    {
        // The values are integrals with 25 digits from mpmath. In the last four cases the first two sums agree to about 10
        // digits, but both are wrong from about the fifth.
        AssertRelative(expected, new NoncentralStudentTDistribution(degrees, noncentrality).CumulativeProbability(x), 1e-14);
    }

    [Theory]
    [InlineData(40.0, 13.4349362380133258)]
    [InlineData(59.9, 9.04001306655990912)]
    [InlineData(60.0, 9.02575168100125069)]
    public void Variance_KeepsItsDigits_WhereTwoTermsNearlyCancel(double degrees, double expected)
    {
        // The values are closed forms with 40 digits from mpmath.
        AssertRelative(expected, new NoncentralStudentTDistribution(degrees, 30).Variance, 5e-14);
    }

    [Theory]
    [InlineData(1.00000001, 79788457.5171922787)]
    [InlineData(1.0001, 7979.79760577798739)]
    public void Mean_KeepsItsDigits_NearOneDegreeOfFreedom(double degrees, double expected)
    {
        // The values are closed forms with 40 digits from mpmath.
        AssertRelative(expected, new NoncentralStudentTDistribution(degrees, 1).Mean, 2e-15);
    }

    [Fact]
    public void PartialMean_MatchesASum()
    {
        foreach (var (degrees, noncentrality, x) in new[] { (1.0, 0.7, 12.7), (9.0, -1.0, 2.0), (126.0, 2.8, 1.98), (1e6, 0.1, 1.96) })
        {
            var distribution = new NoncentralStudentTDistribution(degrees, noncentrality);
            var chi = new ChiSquaredDistribution(degrees);

            // Average over equally likely values of the scale. At a scale s, the mean over the values above x is
            // δ Φ(δ - x s) + φ(x s - δ).
            const int Count = 20_000;
            var expected = 0.0;
            for (var i = 0; i < Count; i++)
            {
                var scale = Math.Sqrt(chi.Quantile((i + 0.5) / Count) / degrees);
                var normal = (x * scale) - noncentrality;
                expected += (noncentrality * NormalDistribution.Standard.UpperProbability(normal))
                    + NormalDistribution.Standard.Density(normal);
            }

            AssertRelative(expected / Count, distribution.GetPartialMean(x), 1e-4);
        }
    }

    [Theory]
    [InlineData(0.0099)]
    [InlineData(1.1e15)]
    [InlineData(double.NaN)]
    public void DegreesOfFreedom_OutOfRange_AreRefused(double value)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => new NoncentralStudentTDistribution(value, 1));
        Assert.Equal("degreesOfFreedom", error.ParamName);
    }

    [Theory]
    [InlineData(1.1e15)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.NaN)]
    public void Noncentrality_OutOfRange_IsRefused(double value)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => new NoncentralStudentTDistribution(5, value));
        Assert.Equal("noncentrality", error.ParamName);
    }

    private static void AssertRelative(double expected, double actual, double tolerance)
    {
        Assert.True(
            Math.Abs(actual - expected) <= tolerance * Math.Abs(expected), $"Expected {expected:R}, got {actual:R}.");
    }
}
