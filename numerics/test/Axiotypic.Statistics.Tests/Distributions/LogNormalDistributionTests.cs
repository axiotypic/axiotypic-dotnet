// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

/// <summary>Checks the log-normal distribution against the normal one and at the ends of its range.</summary>
public sealed class LogNormalDistributionTests
{
    private static readonly LogNormalDistribution[] s_all =
    [
        new(0, 1),
        new(4.6, 0.3),
        new(-3, 2),
        new(13.8, 0.05),
        new(20, 1e-9),
        new(5, 1e-14),
        new(600, 0.01),
        new(-600, 0.01),
        new(0, 20),
        new(650, 3),
        new(-650, 3),
        new(0, 1e-200),
        new(1e-12, 1e-13),
    ];

    private static readonly double[] s_probabilities =
    [
        1e-300, 1e-100, 1e-16, 1e-5, 0.02, 0.1, 0.3, 0.49, 0.5, 0.51, 0.7, 0.9, 0.999, 1 - 1e-12, 1 - 1.2e-16,
    ];

    [Fact]
    public void Probabilities_AreTheNormalOnesOfTheLogarithm()
    {
        var distribution = new LogNormalDistribution(logMean: 2, logStandardDeviation: 0.5);
        var normal = new NormalDistribution(2, 0.5);

        Assert.Equal((2.0, 0.5), (distribution.LogMean, distribution.LogStandardDeviation));

        foreach (var x in new[] { 0.01, 1.0, 5.0, 7.0, 7.5, 20.0, 300.0 })
        {
            var logarithm = Math.Log(x);
            AssertRelative(normal.CumulativeProbability(logarithm), distribution.CumulativeProbability(x), 1e-13);
            AssertRelative(normal.UpperProbability(logarithm), distribution.UpperProbability(x), 1e-13);
            AssertRelative(normal.Density(logarithm) / x, distribution.Density(x), 1e-13);
        }

        Assert.Equal(1.0, new LogNormalDistribution(0, 3).Quantile(0.5));
        Assert.Equal(0.5, new LogNormalDistribution(0, 3).CumulativeProbability(1));
    }

    [Theory]
    [InlineData(-19.874538482209015, 9.533630794108406e-10, 2.3366711854426543e-09, -0.06825833025154196, 2e-14)]
    [InlineData(-22.664648931987873, 1.177416667101499e-10, 1.4350533110313306e-10, -0.10394638512628954, 2e-14)]
    [InlineData(-658.3962807089318, 0.059008688228806644, 9.815084840562e-286, 0.029287361405583842, 4e-13)]
    public void LogDensity_WhoseLargePartsCancel_KeepsTheDigitsThatTheReadmeStates(
        double logMean, double logStandardDeviation, double amount, double expected, double limit)
    {
        // Half the square cancels the logarithms of the amount and the spread here. A search found these among the
        // largest errors. The expected values are mpmath's.
        var actual = new LogNormalDistribution(logMean, logStandardDeviation).LogDensity(amount);
        Assert.Equal(expected, actual, limit * (1.0 + Math.Abs(expected)));
    }

    [Fact]
    public void LogDensity_AtTheEndOfTheRange_DoesNotOverflowOnTheWay()
    {
        // With mpmath, the first exact logarithm rounds to the largest number, and the second is out of range. The rounded
        // quotient has a square that is too large in the first case, and just inside the range in the second.
        Assert.Equal(-double.MaxValue, new LogNormalDistribution(0.995, 2.3252262894126332e-154).LogDensity(0.03291));
        Assert.Equal(double.NegativeInfinity, new LogNormalDistribution(-1.33, 2.3020078096199284e-154).LogDensity(20.8));
    }

    [Fact]
    public void Quantiles_RiseAndGiveBackTheirProbability()
    {
        foreach (var distribution in s_all)
        {
            var name = GetName(distribution);
            var last = 0.0;

            foreach (var probability in s_probabilities)
            {
                var lower = distribution.Quantile(probability);
                Assert.True(lower >= last, $"{name}: {lower:R} follows {last:R}.");
                last = lower;

                AssertGivesBack(probability, lower, distribution.CumulativeProbability, isUpper: false);
                AssertGivesBack(
                    probability,
                    distribution.UpperQuantile(probability),
                    distribution.UpperProbability,
                    isUpper: true);
            }

            void AssertGivesBack(double probability, double value, Func<double, double> getTail, bool isUpper)
            {
                if (value < 2.2250738585072014E-308 || double.IsInfinity(value))
                {
                    // The true quantile is beyond the smallest normal number or the largest number.
                    var isSmall = value < 1.0;
                    var tail = getTail(isSmall ? 2.2250738585072014E-308 : double.MaxValue);
                    Assert.True(
                        isSmall == isUpper ? tail < probability : tail > probability,
                        $"{name}: the {(isUpper ? "upper" : "lower")} quantile of {probability:R} is {value:R}.");
                    return;
                }

                // Two units in the last place of the quantile, and a relative 1e-12 for the normal quantile and tail.
                var before = getTail(value * (1.0 - 4.5e-16));
                var after = getTail(value * (1.0 + 4.5e-16));
                var allowed = 1e-12 * probability;

                Assert.True(
                    probability >= Math.Min(before, after) - allowed
                        && probability <= Math.Max(before, after) + allowed,
                    $"{name}: the probability at {value:R} is {getTail(value):R} and not {probability:R}.");
            }
        }
    }

    [Fact]
    public void ATinySpreadAroundOne_KeepsTheDigitsOfTheLogarithm()
    {
        for (var i = 1; i <= 20; i++)
        {
            var distance = Math.ScaleB(i, -20);

            // Four terms of the series for ln(1 + d) are exact to 16 digits here, so this x is the median. An error in
            // its logarithm as small as the rounding of ln(2) would move it by several standard deviations.
            foreach (var d in new[] { -distance, distance })
            {
                var median = d * (1 - (d * (0.5 - (d * ((1.0 / 3.0) - (d / 4.0))))));
                var distribution = new LogNormalDistribution(median, 1e-17);
                Assert.Equal(0.5, distribution.CumulativeProbability(1 + d), 1e-3);
            }
        }
    }

    [Fact]
    public void AtItsEnds_NothingIsLikely()
    {
        foreach (var distribution in s_all)
        {
            foreach (var x in new[] { double.NegativeInfinity, -1.0, -double.Epsilon, -0.0, 0.0 })
            {
                Assert.Equal(0.0, distribution.Density(x));
                Assert.Equal(double.NegativeInfinity, distribution.LogDensity(x));
                Assert.Equal(0.0, distribution.CumulativeProbability(x));
                Assert.Equal(1.0, distribution.UpperProbability(x));
            }

            Assert.Equal(0.0, distribution.Density(double.PositiveInfinity));
            Assert.Equal(double.NegativeInfinity, distribution.LogDensity(double.PositiveInfinity));
            Assert.Equal(1.0, distribution.CumulativeProbability(double.PositiveInfinity));
            Assert.Equal(0.0, distribution.UpperProbability(double.PositiveInfinity));

            Assert.Equal(0.0, distribution.Quantile(0));
            Assert.Equal(0.0, distribution.UpperQuantile(1));
            Assert.Equal(double.PositiveInfinity, distribution.Quantile(1));
            Assert.Equal(double.PositiveInfinity, distribution.UpperQuantile(0));
        }
    }

    [Fact]
    public void Moments_OutOfRange_AreInfiniteOrZero()
    {
        Assert.Equal((double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity), Moments(800, 1));
        Assert.Equal((0.0, 0.0, 0.0), Moments(-800, 1));

        // Only the variance is too large, then only the variance and the standard deviation.
        var (mean, variance, deviation) = Moments(400, 0.5);
        AssertRelative(Math.Exp(200) * Math.Exp(200.125), mean, 1e-13);
        Assert.Equal(double.PositiveInfinity, variance);
        AssertRelative(mean * Math.Sqrt(Math.Exp(0.25) - 1), deviation, 1e-13);

        (mean, variance, deviation) = Moments(0, 30);
        AssertRelative(Math.Exp(450), mean, 1e-13);
        Assert.Equal((double.PositiveInfinity, double.PositiveInfinity), (variance, deviation));

        // The hyperbolic sine of half this square, 800, is too large for a double. The result is exp(1600 - 1500).
        (mean, variance, deviation) = Moments(-1500, 40);
        AssertRelative(Math.Exp(-700), mean, 1e-13);
        AssertRelative(Math.Exp(200), variance, 1e-13);
        AssertRelative(Math.Exp(100), deviation, 1e-13);

        // The mean is too large, and so is the root of the exponential. The spread brings the result back into range.
        (mean, variance, deviation) = Moments(1420, 1e-310);
        Assert.Equal((double.PositiveInfinity, double.PositiveInfinity), (mean, variance));
        AssertRelative(4.990732615237903e306, deviation, 1e-14);

        // The square of the spread is too small for a double.
        (mean, _, deviation) = Moments(0, 1e-200);
        Assert.Equal((1.0, 1e-200), (mean, deviation));

        static (double Mean, double Variance, double StandardDeviation) Moments(double logMean, double deviation)
        {
            var distribution = new LogNormalDistribution(logMean, deviation);
            return (distribution.Mean, distribution.Variance, distribution.StandardDeviation);
        }
    }

    [Theory]
    [InlineData(1.7e308, 1.7e308)]
    [InlineData(-1.7e308, 1.7e308)]
    [InlineData(1.7e308, double.Epsilon)]
    [InlineData(-1.7e308, double.Epsilon)]
    [InlineData(-1.7e308, 1e155)]
    [InlineData(0, 1.7e308)]
    [InlineData(0, double.Epsilon)]
    public void ExtremeParameters_NeverGiveNaN(double logMean, double logStandardDeviation)
    {
        var distribution = new LogNormalDistribution(logMean, logStandardDeviation);

        Assert.True(distribution.Mean >= 0.0);
        Assert.True(distribution.Variance >= 0.0);
        Assert.True(distribution.StandardDeviation >= 0.0);

        foreach (var x in new[] { double.Epsilon, 1e-300, 0.5, 1.0, 2.0, 1e300, double.MaxValue })
        {
            Assert.True(distribution.Density(x) >= 0.0, $"Density at {x:R}.");
            Assert.False(double.IsNaN(distribution.LogDensity(x)), $"Log density at {x:R}.");
            var (lower, upper) = (distribution.CumulativeProbability(x), distribution.UpperProbability(x));
            Assert.Equal(1.0, lower + upper, 1e-15);
        }

        foreach (var probability in s_probabilities)
        {
            Assert.True(distribution.Quantile(probability) >= 0.0, $"Quantile of {probability:R}.");
            Assert.True(distribution.UpperQuantile(probability) >= 0.0, $"Upper quantile of {probability:R}.");
        }
    }

    [Fact]
    public void HugeParametersThatCancel_KeepTheMeanAndQuantilesPositive()
    {
        // Half the squares are 500000010000000050 and 500000006000000018. A double near them is a multiple of 64.
        AssertRelative(Math.Exp(-14), new LogNormalDistribution(-500000010000000064, 1000000010).Mean, 1e-15);
        AssertRelative(Math.Exp(18), new LogNormalDistribution(-500000006000000000, 1000000006).Mean, 1e-15);

        // One standard deviation above the mean, the logarithm is about zero.
        foreach (var size in new[] { 1e16, 1e17, 1e18 })
        {
            var distribution = new LogNormalDistribution(-size, size);
            var probability = NormalDistribution.Standard.CumulativeProbability(1) - 2e-13;
            var last = 0.0;

            for (var i = 0; i < 4000; i++)
            {
                probability = Math.BitIncrement(probability);
                var quantile = distribution.Quantile(probability);
                Assert.True(quantile >= last, $"{size:R}: {quantile:R} at {probability:R} follows {last:R}.");
                last = quantile;
            }

            Assert.Equal(double.PositiveInfinity, last);
        }
    }

    [Fact]
    public void NaN_GivesNaN()
    {
        var distribution = new LogNormalDistribution(0, 1);

        Assert.Equal(double.NaN, distribution.Density(double.NaN));
        Assert.Equal(double.NaN, distribution.LogDensity(double.NaN));
        Assert.Equal(double.NaN, distribution.CumulativeProbability(double.NaN));
        Assert.Equal(double.NaN, distribution.UpperProbability(double.NaN));
        Assert.Equal(double.NaN, distribution.Quantile(double.NaN));
        Assert.Equal(double.NaN, distribution.UpperQuantile(double.NaN));
    }

    [Theory]
    [InlineData(double.NaN, 1, "logMean")]
    [InlineData(double.PositiveInfinity, 1, "logMean")]
    [InlineData(double.NegativeInfinity, 1, "logMean")]
    [InlineData(0, 0, "logStandardDeviation")]
    [InlineData(0, -1, "logStandardDeviation")]
    [InlineData(0, double.NaN, "logStandardDeviation")]
    [InlineData(0, double.PositiveInfinity, "logStandardDeviation")]
    public void ImpossibleParameters_AreNamed(double logMean, double logStandardDeviation, string parameter)
    {
        Assert.Equal(
            parameter,
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new LogNormalDistribution(logMean, logStandardDeviation)).ParamName);
    }

    [Fact]
    public void TheFormulaInTheReadme_GivesTheRangeItStartsFrom()
    {
        // Limits that hold the amount in 90% of cases, with 5% below and 5% above.
        const double Low = 80;
        const double High = 150;
        var z = NormalDistribution.Standard.Quantile(0.95);
        var fromLimits = new LogNormalDistribution(
            (Math.Log(Low) + Math.Log(High)) / 2, (Math.Log(High) - Math.Log(Low)) / (2 * z));

        AssertRelative(Low, fromLimits.Quantile(0.05), 1e-14);
        AssertRelative(High, fromLimits.UpperQuantile(0.05), 1e-14);
    }

    [Theory]
    [InlineData(0, 1, "mean")]
    [InlineData(-1, 1, "mean")]
    [InlineData(double.NaN, 1, "mean")]
    [InlineData(double.PositiveInfinity, 1, "mean")]
    [InlineData(1, 0, "standardDeviation")]
    [InlineData(1, -1, "standardDeviation")]
    [InlineData(1, double.NaN, "standardDeviation")]
    [InlineData(1, double.PositiveInfinity, "standardDeviation")]
    [InlineData(1e200, 1e-200, "standardDeviation")]
    public void ImpossibleMoments_AreNamed(double mean, double standardDeviation, string parameter)
    {
        Assert.Equal(
            parameter,
            Assert.Throws<ArgumentOutOfRangeException>(
                () => LogNormalDistribution.FromMeanAndStandardDeviation(mean, standardDeviation)).ParamName);
    }

    [Fact]
    public void Draws_AreTheQuantilesOfUniformDraws()
    {
        var distribution = new LogNormalDistribution(4.6, 0.3);
        var uniforms = new Pcg64Dxsm(238);
        var rng = new Pcg64Dxsm(238);
        var draws = distribution.Sample(20_000, rng);

        Assert.All(draws, draw => Assert.Equal(distribution.Quantile(uniforms.NextOpenDouble()), draw));
        Assert.Equal(uniforms.NextUInt64(), rng.NextUInt64());
        Assert.All(draws, draw => Assert.True(draw > 0.0));
        Assert.Equal(
            distribution.Mean,
            Stats.Mean(draws),
            5 * distribution.StandardDeviation / Math.Sqrt(draws.Length));
    }

    [Fact]
    public void Calls_AllocateNoMoreThanTheNormalDistribution()
    {
        // A debug build allocates when it reads a table of coefficients. Both distributions do that equally often if there
        // are few draws. For more, the normal distribution reads a table once for many of them.
        var normal = new NormalDistribution(4.6, 0.3);
        var logNormal = new LogNormalDistribution(4.6, 0.3);
        var allocated = CountBytes(logNormal, Math.Exp(4.5), Math.Exp(4.8), count: 8);
        Assert.Equal(CountBytes(normal, 4.5, 4.8, count: 8), allocated);
#if !DEBUG
        Assert.Equal(0, allocated);
        Assert.Equal(0, CountBytes(normal, 4.5, 4.8, count: 300));
        Assert.Equal(0, CountBytes(logNormal, Math.Exp(4.5), Math.Exp(4.8), count: 300));
#endif

        static long CountBytes(ContinuousDistribution distribution, double below, double above, int count)
        {
            var rng = new Pcg64Dxsm(238);
            var draws = new double[count];
            Run();

            var before = AllocationCounter.Start();
            var sum = Run();
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.True(double.IsFinite(sum));
            return bytes;

            double Run()
            {
                distribution.Sample(draws, rng);
                return draws[0] + distribution.Density(below) + distribution.CumulativeProbability(below)
                    + distribution.UpperProbability(above) + distribution.Quantile(0.1)
                    + distribution.UpperQuantile(0.1) + distribution.Mean + distribution.Variance
                    + distribution.StandardDeviation;
            }
        }
    }

    private static void AssertRelative(double expected, double actual, double tolerance)
    {
        Assert.True(double.IsFinite(expected), "An infinite expected value would accept anything.");
        Assert.Equal(expected, actual, tolerance * expected);
    }

    private static string GetName(LogNormalDistribution distribution)
    {
        return FormattableString.Invariant(
            $"LogNormal({distribution.LogMean:R}, {distribution.LogStandardDeviation:R})");
    }
}
