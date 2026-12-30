// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

/// <summary>Checks the studentized range distribution against closed forms, related distributions and its limits.</summary>
public sealed class StudentizedRangeDistributionTests
{
    [Fact]
    public void TwoGroups_GiveTheSizeOfATStatistic()
    {
        foreach (var degrees in new[] { 1.0, 2.5, 4.0, 60.0, 1e15 })
        {
            var t = new StudentTDistribution(degrees);
            var range = new StudentizedRangeDistribution(2, degrees);

            foreach (var x in new[] { 1e-10, 0.4, 3.0, 12.0 })
            {
                AssertRelative(2 * t.UpperProbability(x), range.UpperProbability(x * Math.Sqrt(2)), 1e-13);
                AssertRelative(Math.Sqrt(2) * t.Density(x), range.Density(x * Math.Sqrt(2)), 1e-13);
            }

            AssertRelative(Math.Sqrt(2) * t.UpperQuantile(0.025), range.UpperQuantile(0.05), 1e-14);
        }
    }

    [Fact]
    public void ThreeGroups_MatchTheClosedForms()
    {
        // The mean range of three normal values is 3 / √π. The density of a range w near zero is √3 w / π to first order,
        // from the integral of 6 φ(z)³ w. So a probability near zero is √3 q² / (2 π), because the mean of S² is one.
        var range = new StudentizedRangeDistribution(3, 1e15);
        AssertRelative(3 / Math.Sqrt(Math.PI), range.Mean, 1e-14);

        foreach (var x in new[] { 1e-150, 1e-20, 1e-9 })
        {
            foreach (var degrees in new[] { 1.0, 7.0, 1e15 })
            {
                var distribution = new StudentizedRangeDistribution(3, degrees);
                AssertRelative(Math.Sqrt(3) / (2 * Math.PI) * x * x, distribution.CumulativeProbability(x), 1e-12);
                AssertRelative(Math.Sqrt(3) / Math.PI * x, distribution.Density(x), 1e-12);
            }
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void Density_IsTheSlopeOfTheTails()
    {
        // The two tails and the density come from different integrals, and each changes its method along the way.
        foreach (var (groups, degrees) in new[] { (3, 2.0), (4, 12.0), (30, 90.0) })
        {
            var distribution = new StudentizedRangeDistribution(groups, degrees);

            for (var x = 0.2; x < 40.0; x *= 1.2)
            {
                var half = 5e-4 * x;
                var slope = distribution.ProbabilityBetween(x - half, x + half) / (2.0 * half);

                // The curvature of a density close to a power of up to 28, or of exp(-x² / 4), leaves less than this.
                AssertRelative(distribution.Density(x), slope, 1e-3);
                Assert.Equal(1.0, distribution.CumulativeProbability(x) + distribution.UpperProbability(x), 1e-15);
            }
        }
    }

    [Fact]
    public void MoreGroupsOrFewerDegreesOfFreedom_MakeALargeRangeLikelier()
    {
        var last = 0.0;
        foreach (var groups in new[] { 2, 3, 4, 10, 100, 10_000, int.MaxValue })
        {
            var tail = new StudentizedRangeDistribution(groups, 20).UpperProbability(9);
            Assert.True(tail > last && tail < 1.0, $"{groups}: {tail}");
            last = tail;
        }

        last = 0.0;
        foreach (var degrees in new[] { 1e15, 1e6, 500, 30, 4, 1 })
        {
            var tail = new StudentizedRangeDistribution(5, degrees).UpperProbability(6);
            Assert.True(tail > last, $"{degrees}: {tail}");
            last = tail;
        }
    }

    [Fact]
    public void SmallProbabilities_StayBelowTheSumOverPairs()
    {
        // The range is large if some pair is, so its tail is below the sum of the tails of all the pairs. Far out the two
        // are close, because two pairs are then rarely extreme together.
        foreach (var (groups, x) in new[] { (3, 11.0), (6, 14.0), (20, 20.0) })
        {
            const double Degrees = 5_000;
            var pairs = groups * (groups - 1) / 2.0;
            var sum = pairs * new StudentizedRangeDistribution(2, Degrees).UpperProbability(x);
            var tail = new StudentizedRangeDistribution(groups, Degrees).UpperProbability(x);
            Assert.True(tail < sum && tail > 0.999 * sum, $"{groups}: {tail} and {sum}");
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public void ProbabilitiesAtTheEnds_AreExact(int groups)
    {
        var distribution = new StudentizedRangeDistribution(groups, 8);

        Assert.Equal((groups, 8.0), (distribution.Groups, distribution.DegreesOfFreedom));
        Assert.Equal((0.0, double.PositiveInfinity), (distribution.Minimum, distribution.Maximum));
        Assert.Equal(0.0, distribution.CumulativeProbability(-1));
        Assert.Equal(0.0, distribution.CumulativeProbability(0));
        Assert.Equal(1.0, distribution.UpperProbability(0));
        Assert.Equal(1.0, distribution.CumulativeProbability(double.PositiveInfinity));
        Assert.Equal(0.0, distribution.UpperProbability(double.PositiveInfinity));
        Assert.Equal(0.0, distribution.UpperProbability(1e300));
        Assert.Equal(0.0, distribution.Quantile(0));
        Assert.Equal(double.PositiveInfinity, distribution.Quantile(1));
        Assert.Equal(0.0, distribution.Density(-1));
        Assert.Equal(double.NegativeInfinity, distribution.LogDensity(-1));
        Assert.Equal(double.NegativeInfinity, distribution.LogDensity(double.PositiveInfinity));
        Assert.Equal(double.NaN, distribution.Density(double.NaN));
        Assert.Equal(double.NaN, distribution.UpperProbability(double.NaN));
        Assert.Equal(double.NaN, distribution.UpperQuantile(double.NaN));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ExtremeQuantiles_GiveBackTheirProbability()
    {
        foreach (var (groups, degrees) in new[] { (3, 1.0), (3, 1e15), (40, 11.5), (100_000, 300.0) })
        {
            var distribution = new StudentizedRangeDistribution(groups, degrees);
            foreach (var probability in new[] { 1e-250, 1e-30, 0.05, 0.5 })
            {
                AssertRelative(probability, distribution.UpperProbability(distribution.UpperQuantile(probability)), 1e-11);

                // With many groups the lower tail changes by far more than a last digit of the quantile.
                AssertRelative(probability, distribution.CumulativeProbability(distribution.Quantile(probability)), 1e-10);
            }
        }
    }

    [Fact]
    public void Draws_FollowTheDefinition()
    {
        // Compare the share of ranges above the 0.8 quantile with its probability, for ranges built from normal values.
        const int Count = 20_000;
        var distribution = new StudentizedRangeDistribution(4, 6);
        var limit = distribution.Quantile(0.8);
        var chi = new ChiSquaredDistribution(6);
        var rng = new Philox(1613);
        var above = 0;

        for (var i = 0; i < Count; i++)
        {
            var values = NormalDistribution.Standard.Sample(4, rng);
            above += (values.Max() - values.Min()) / Math.Sqrt(chi.Sample(rng) / 6) > limit ? 1 : 0;
        }

        // Four standard errors.
        Assert.Equal(0.2, (double)above / Count, 4 * Math.Sqrt(0.2 * 0.8 / Count));
    }

    [Theory]
    [InlineData(0.99)]
    [InlineData(1.1e15)]
    [InlineData(double.NaN)]
    public void DegreesOfFreedom_OutOfRange_AreRefused(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>("degreesOfFreedom", () => new StudentizedRangeDistribution(3, value));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-3)]
    public void FewerThanTwoGroups_AreRefused(int value)
    {
        Assert.Throws<ArgumentOutOfRangeException>("groups", () => new StudentizedRangeDistribution(value, 5));
    }

    private static void AssertRelative(double expected, double actual, double tolerance)
    {
        Assert.True(
            Math.Abs(actual - expected) <= tolerance * Math.Abs(expected),
            FormattableString.Invariant($"Expected {expected:R}, got {actual:R}."));
    }

    [Theory]
    [InlineData(3, 1.0)]
    [InlineData(10, 1.0)]
    [InlineData(10, 30.0)]
    [InlineData(1_000_000, 5.0)]
    public async Task AValueNextToZeroFollowsAPowerOfTheValue(int groups, double degreesOfFreedom)
    {
        // The smallest double has one binary digit. A search for the peak there once never ended.
        var range = new StudentizedRangeDistribution(groups, degreesOfFreedom);
        var work = Task.Run(() => (range.CumulativeProbability(double.Epsilon), range.UpperProbability(double.Epsilon),
            range.LogDensity(double.Epsilon), range.Density(double.Epsilon)), TestContext.Current.CancellationToken);
        var (lower, upper, logDensity, density) =
            await work.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal(0.0, lower);
        Assert.Equal(1.0, upper);

        // The density of a small range is a constant times the range to the power of the number of groups less two.
        var expected = range.LogDensity(1e-200) + ((groups - 2.0) * (Math.Log(double.Epsilon) - Math.Log(1e-200)));
        Assert.Equal(1.0, logDensity / expected, 1e-13);
        Assert.Equal(Math.Exp(logDensity), density);
    }

    [Theory]
    [InlineData(1e136)]
    [InlineData(1e200)]
    [InlineData(1e300)]
    public void AValueFarOutHasNoDensityWithManyGroupsAndDegreesOfFreedom(double x)
    {
        // The logarithm is about -1e17 or less, where rounding changes it by more than 700.
        var range = new StudentizedRangeDistribution(int.MaxValue, 1e15);

        Assert.InRange(range.LogDensity(x), -1e19, -1e16);
        Assert.Equal(0.0, range.Density(x));
        Assert.Equal(0.0, range.UpperProbability(x));
    }
}
