// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Distributions;

/// <summary>Checks the gamma, exponential and beta distributions against closed forms and related distributions.</summary>
public sealed class GammaAndBetaDistributionTests
{
    private static readonly double[] s_values = [1e-9, 0.02, 0.4, 1.0, 1.7, 6.0, 40.0];

    [Fact]
    public void Gamma_WithARateOfOneHalf_IsChiSquared()
    {
        foreach (var degreesOfFreedom in new[] { 0.3, 1.0, 5.0, 150.0 })
        {
            var gamma = new GammaDistribution(degreesOfFreedom / 2, 0.5);
            var chiSquared = new ChiSquaredDistribution(degreesOfFreedom);

            foreach (var x in s_values)
            {
                Assert.Equal(chiSquared.Density(x), gamma.Density(x));
                AssertRelative(chiSquared.LogDensity(x), gamma.LogDensity(x), 2e-15);
                Assert.Equal(chiSquared.CumulativeProbability(x), gamma.CumulativeProbability(x));
                Assert.Equal(chiSquared.UpperProbability(x), gamma.UpperProbability(x));
            }

            AssertRelative(chiSquared.Quantile(0.2), gamma.Quantile(0.2));
            AssertRelative(chiSquared.UpperQuantile(1e-9), gamma.UpperQuantile(1e-9));
        }
    }

    [Fact]
    public void Gamma_WithAWholeShape_IsTheTimeUntilThatManyEvents()
    {
        // The third event is later than x if no more than two came before it, which is a Poisson probability.
        var gamma = new GammaDistribution(shape: 3, rate: 2);

        foreach (var x in s_values)
        {
            var events = 2 * x;
            var expected = Math.Exp(-events) * (1 + events + (events * events / 2));
            AssertRelative(expected, gamma.UpperProbability(x));
            AssertRelative(4 * x * x * Math.Exp(-events), gamma.Density(x));
        }

        Assert.Equal((3.0, 2.0), (gamma.Shape, gamma.Rate));
        Assert.Equal((1.5, 0.75), (gamma.Mean, gamma.Variance));
        AssertRelative(Math.Sqrt(0.75), gamma.StandardDeviation);
    }

    [Fact]
    public void Exponential_IsAGammaWithAShapeOfOne()
    {
        var exponential = new ExponentialDistribution(rate: 0.2);
        var gamma = new GammaDistribution(1, 0.2);

        foreach (var x in s_values)
        {
            AssertRelative(Math.Exp(-x / 5) / 5, exponential.Density(x));
            AssertRelative(gamma.Density(x), exponential.Density(x));
            Assert.Equal(gamma.LogDensity(x), exponential.LogDensity(x), 1e-14 * (1 + x));
            AssertRelative(gamma.CumulativeProbability(x), exponential.CumulativeProbability(x));
            AssertRelative(gamma.UpperProbability(x), exponential.UpperProbability(x));
        }

        AssertRelative(1.7833747196936618, exponential.Quantile(0.3));
        AssertRelative(-5 * Math.Log(1e-300), exponential.UpperQuantile(1e-300));
        AssertRelative(5e-300, exponential.Quantile(1e-300));
        Assert.Equal((0.2, 5.0, 25.0, 5.0),
            (exponential.Rate, exponential.Mean, exponential.Variance, exponential.StandardDeviation));
    }

    [Fact]
    public void Exponential_KeepsTheSmallestPositiveProbability()
    {
        // The next term in 1 - exp(-x) is -x² / 2, too small to change even the last bit.
        var exponential = new ExponentialDistribution(1);
        Assert.Equal(double.Epsilon, exponential.CumulativeProbability(double.Epsilon));
        Assert.Equal(3 * double.Epsilon, exponential.CumulativeProbability(3 * double.Epsilon));
    }

    [Fact]
    public void Exponential_FarOut_CorrectsTheRoundingOfTheProduct()
    {
        // 0.1 times 7001 rounds, and the exponential multiplies the error by 700. The reference is mpmath's, for the
        // exact values of both doubles.
        var exponential = new ExponentialDistribution(0.1);
        Assert.Equal(8.921404266524959e-305, exponential.UpperProbability(7001), 1e-319);
    }

    [Fact]
    public void Exponential_WithALargeRate_HasADensityInRange()
    {
        // The rounding of a product this large is itself large.
        Assert.Equal(0.0, new ExponentialDistribution(1e200).Density(0.1));
        Assert.Equal(0.0, new ExponentialDistribution(1e200).UpperProbability(0.1));

        // The reference is mpmath's. The largest rate leaves no room to multiply it before the exponential.
        var fastest = new ExponentialDistribution(Math.BitDecrement(double.MaxValue));
        AssertRelative(9.1924676354220598e-5, fastest.Density(4e-306), 1e-15);
    }

    [Fact]
    public void Gamma_WithAShapeOfOne_HasAFiniteDensityEvenAtTheLargestRate()
    {
        // At this scale exp(-rate × x) rounds to 1 - rate × x.
        const double Rate = double.MaxValue;
        var gamma = new GammaDistribution(1, Rate);
        AssertRelative(Rate * (1 - (Rate * double.Epsilon)), gamma.Density(double.Epsilon), 1e-15);
    }

    [Fact]
    public void Gamma_WithARateOrAValueAtTheEndsOfADouble_IsInRange()
    {
        // The product of the rate and the value can be out of range on the way. The references are mpmath's.
        var fast = new GammaDistribution(0.5, 1e300);
        AssertRelative(1.1283791670578982e-05, fast.CumulativeProbability(1e-310), 1e-12);
        AssertRelative(701.7160884201593, fast.LogDensity(1e-310));

        AssertRelative(0.9954268216058799, new GammaDistribution(0.01, 1.5e308).CumulativeProbability(4e-309));

        var slow = new GammaDistribution(0.01, 1e-300);
        AssertRelative(0.0006345579205489966, slow.CumulativeProbability(1e-20));
        AssertRelative(34.083949684257945, slow.LogDensity(1e-20));
        AssertRelative(1e-20, slow.Quantile(0.0006345579205489966), 1e-11);

        Assert.Equal(1.0, new GammaDistribution(2, 1e300).CumulativeProbability(1e300));
        Assert.Equal(0.0, new GammaDistribution(2, 1e300).Density(1e300));
    }

    [Fact]
    public void Beta_WithOneShapeOfOne_IsAPower()
    {
        var rising = new BetaDistribution(alpha: 3, beta: 1);
        var falling = new BetaDistribution(1, 3);

        Assert.Equal((3.0, 1.0), (rising.Alpha, rising.Beta));

        foreach (var x in new[] { 1e-90, 0.01, 0.3, 0.5, 0.77, 0.999 })
        {
            AssertRelative(x * x * x, rising.CumulativeProbability(x), 2e-13);
            AssertRelative(3 * x * x, rising.Density(x), 2e-13);

            // With x and 1 - x swapped, the other distribution has the same values.
            var y = 1 - x;
            AssertRelative(y * y * y, falling.UpperProbability(x));
            AssertRelative(3 * y * y, falling.Density(x));
        }

        foreach (var probability in new[] { 1e-60, 0.02, 0.5, 0.8 })
        {
            AssertRelative(Math.Cbrt(probability), rising.Quantile(probability));
            AssertRelative(1 - Math.Cbrt(probability), falling.UpperQuantile(probability));
        }
    }

    [Fact]
    public void Beta_OfTwoAndEight_HasTheExpectedInterval()
    {
        // SciPy gives these values.
        var prior = new BetaDistribution(alpha: 2, beta: 8);
        var (low, high) = prior.GetInterval(0.9);

        Assert.Equal(0.17962, prior.Quantile(0.5), 5e-6);
        Assert.Equal(0.04102, low, 5e-6);
        Assert.Equal(0.42914, high, 5e-6);

        // The probability of at most one success in nine trials with a rate of 1/2, which is 10 / 512.
        AssertRelative(10.0 / 512.0, prior.UpperProbability(0.5));
    }

    [Fact]
    public void Beta_WithTwoShapesOfOneHalf_IsAnArcSine()
    {
        var beta = new BetaDistribution(0.5, 0.5);

        foreach (var probability in new[] { 1e-12, 0.1, 0.3, 0.5, 0.85 })
        {
            var sine = Math.Sin(Math.PI * probability / 2);
            AssertRelative(sine * sine, beta.Quantile(probability));
        }

        foreach (var x in new[] { 1e-300, 0.1, 0.5, 0.9 })
        {
            AssertRelative(2 / Math.PI * Math.Asin(Math.Sqrt(x)), beta.CumulativeProbability(x));
            AssertRelative(1 / (Math.PI * Math.Sqrt(x * (1 - x))), beta.Density(x), 1e-12);
        }
    }

    [Fact]
    public void Beta_IsAShareOfTheVariancesInF()
    {
        // If X has an F distribution, d1 X / (d1 X + d2) has a beta one.
        foreach (var (d1, d2) in new[] { (0.4, 7.0), (5.0, 5.0), (300.0, 40.0) })
        {
            var f = new FDistribution(d1, d2);
            var beta = new BetaDistribution(d1 / 2, d2 / 2);

            foreach (var x in new[] { 0.01, 0.6, 1.0, 1.4, 9.0 })
            {
                var share = d1 * x / ((d1 * x) + d2);
                AssertRelative(f.CumulativeProbability(x), beta.CumulativeProbability(share), 1e-12);
                AssertRelative(f.UpperProbability(x), beta.UpperProbability(share), 1e-12);
            }
        }
    }

    [Fact]
    public void BetaAndF_WithLargeEqualShapes_KeepBothTailsAtTheCenter()
    {
        // Symmetry puts half the mass on each side. The continued fraction can lose more than 1e-13 here.
        var beta = new BetaDistribution(5e14, 5e14);
        var f = new FDistribution(1e15, 1e15);
        Assert.Equal(0.5, beta.CumulativeProbability(0.5), 2e-15);
        Assert.Equal(0.5, beta.UpperProbability(0.5), 2e-15);
        Assert.Equal(0.5, f.CumulativeProbability(1), 2e-15);
        Assert.Equal(0.5, f.UpperProbability(1), 2e-15);
    }

    [Fact]
    public void Beta_WithLargeUnequalShapes_KeepsTheSmallerTailOnEitherSide()
    {
        // mpmath integrated the density at 65 digits, in standard deviations from the mean out to ±20.
        // The arguments are the exact values of the doubles. Even 0.4 lies a little above the mean.
        var beta = new BetaDistribution(2e14, 3e14);
        AssertRelative(0.18065521425639885, beta.CumulativeProbability(0.39999998), 5e-15);
        AssertRelative(0.49999999716779046, beta.UpperProbability(0.4), 5e-15);
        AssertRelative(0.18065521385615208, beta.UpperProbability(0.40000002), 5e-15);
        AssertRelative(2.5051674057226134e-6, beta.UpperProbability(0.4000001), 2e-14);
    }

    [Fact]
    public void Beta_CloseToEitherEnd_KeepsItsDigits()
    {
        // The references are mpmath's.
        var small = new BetaDistribution(0.01, 3);
        AssertRelative(0.0010150499999999998, small.CumulativeProbability(1e-300));
        AssertRelative(679.2775403056077, small.LogDensity(1e-300));
        AssertRelative(1e-300, small.Quantile(0.0010150499999999998), 1e-11);

        // The sum of the shapes divided by the first is 1.5, so scaling double.Epsilon rounds to 2 * double.Epsilon.
        var steep = new BetaDistribution(0.5, 0.25);
        AssertRelative(8.477154690394119e-163, steep.CumulativeProbability(double.Epsilon), 5e-13);
        AssertRelative(8.578976054852034e+160, steep.Density(double.Epsilon), 5e-13);
        AssertRelative(370.56292944449916, steep.LogDensity(double.Epsilon));

        var narrow = new BetaDistribution(2, 5e14);
        AssertRelative(-623.0842694695123, narrow.LogDensity(1e-300));
        AssertRelative(1.2500000000000024e-271, narrow.CumulativeProbability(1e-150), 1e-12);

        // Nearly all of this is closer to 1 than a double can be.
        var close = new BetaDistribution(2, 0.005);
        Assert.Equal(1.0, close.Quantile(0.5));
        Assert.Equal(1.0, close.UpperQuantile(0.1));
        Assert.True(close.UpperProbability(Math.BitDecrement(1.0)) > 0.8);
    }

    [Fact]
    public void Beta_HasTheMomentsOfAShare()
    {
        var beta = new BetaDistribution(2, 6);
        Assert.Equal(0.25, beta.Mean);
        AssertRelative(1.0 / 48, beta.Variance);

        // Two shapes of one give a uniform distribution on [0, 1].
        Assert.Equal(0.5, new BetaDistribution(1, 1).Mean);
        AssertRelative(1.0 / 12, new BetaDistribution(1, 1).Variance);
        AssertRelative(1 / (4 * 1e15), new BetaDistribution(5e14, 5e14).Variance);
    }

    [Fact]
    public void Gamma_WithALargeShape_KeepsTheRoundingOfTheProductInBothTails()
    {
        // At one standard deviation on either side of the mean, rounding the rate times x moves the probability
        // by about 2e-10. mpmath integrated the density in standard deviations out to ±20 at 65 digits, using
        // the exact value of the double nearest 2/3.
        const double Shape = 1L << 48;
        var gamma = new GammaDistribution(Shape, 2.0 / 3.0);
        var lower = 1.5 * (Shape - Math.Sqrt(Shape));
        var upper = 1.5 * (Shape + Math.Sqrt(Shape));

        AssertRelative(0.15865525370610411, gamma.CumulativeProbability(lower), 4e-15);
        AssertRelative(0.15865525415680971, gamma.UpperProbability(upper), 4e-15);
        AssertRelative(9.615053093784793e-9, gamma.Density(lower), 4e-15);
        AssertRelative(9.615052347558489e-9, gamma.Density(upper), 4e-15);
    }

    [Fact]
    public void LogDensity_OfALargeGammaShape_CorrectsForTheRoundingOfTheProduct()
    {
        // The rounding of the rate times the value moves the logarithm by 2e-8 here.
        var gamma = new GammaDistribution(5e14, 0.02);
        AssertRelative(-477.94273516876540936, gamma.LogDensity(24999966229134244), 1e-14);
    }

    [Fact]
    public void LogDensity_WhereTheRateTimesTheValueOverflows_IsNegativeInfinity()
    {
        Assert.Equal(double.NegativeInfinity, new GammaDistribution(0.5, 10).LogDensity(1e308));
        Assert.Equal(double.NegativeInfinity, new GammaDistribution(2.5, 10).LogDensity(1e308));
        Assert.Equal(double.NegativeInfinity, new ExponentialDistribution(10).LogDensity(1e308));
    }

    [Fact]
    public void LogDensity_OfABetaShapeNearOne_KeepsDigitsNearZero()
    {
        // The logarithm of the value is -690. It almost cancels.
        AssertRelative(1.0979233464729209328, new BetaDistribution(1.000001, 3).LogDensity(1e-300), 4e-15);
        AssertRelative(1.0986122886661096914, new BetaDistribution(1, 3).LogDensity(1e-12), 4e-15);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(0.0049)]
    [InlineData(5.1e14)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public void Shapes_OutOfRange_Throw(double value)
    {
        Assert.Equal("shape", GetParameter(() => new GammaDistribution(value, 1)));
        Assert.Equal("alpha", GetParameter(() => new BetaDistribution(value, 1)));
        Assert.Equal("beta", GetParameter(() => new BetaDistribution(1, value)));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public void Rates_ThatAreNotPositive_Throw(double value)
    {
        Assert.Equal("rate", GetParameter(() => new GammaDistribution(1, value)));
        Assert.Equal("rate", GetParameter(() => new ExponentialDistribution(value)));
    }

    private static string? GetParameter(Func<object> action)
    {
        return Assert.Throws<ArgumentOutOfRangeException>(action).ParamName;
    }

    private static void AssertRelative(double expected, double actual, double tolerance = 5e-14)
    {
        Assert.Equal(expected, actual, tolerance * Math.Abs(expected));
    }
}
