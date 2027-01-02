// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

/// <summary>The log gamma and digamma functions against closed forms, and the gamma draws against their moments.</summary>
public sealed class LogGammaTests
{
    private const double EulerGamma = 0.57721566490153286;
    private const double Unit = 16.0 / (1L << 52);

    // mpmath 1.4.1, at the exact binary inputs, with 80 digits or, for powers of ten, 700. Check the small terms
    // themselves. An accurate log gamma or digamma can hide a large relative error in the part left after subtracting the
    // leading terms.
    internal static readonly (double Z, double Stirling, double Digamma, double Remainder)[] Corrections =
    [
        (1e-100, 114.21031611649761, 1e100, -229.68129363450305),
        (1e-10, 10.593986934110418, 9999999977.551365, -22.448635265203418),
        (0.125, 0.44568924621918515, 6.309051121616019, -1.690948878383981),
        (0.49999999999999994, 0.15342640972002736, 1.2703628454614784, -0.7296371545385218),
        (0.5, 0.15342640972002736, 1.2703628454614782, -0.7296371545385218),
        (0.5000000000000001, 0.15342640972002733, 1.270362845461478, -0.7296371545385217),
        (0.8125, 0.09862405937509909, 0.7289669492849393, -0.5018022814842914),
        (1, 0.08106146679532726, 0.5772156649015329, -0.42278433509846713),
        (2.25, 0.03680530330914852, 0.23838374959259417, -0.20606069485185027),
        (5, 0.016644691189821193, 0.1033202440022999, -0.0966797559977001),
        (8.625, 0.00965752288702587, 0.059089730987460794, -0.05685229799804645),
        (10.25, 0.008127508823306, 0.049572914897693214, -0.04798806071206288),
        (11.999999999999998, 0.006942840107209531, 0.0422449698121883, -0.04108836352114505),
        (12, 0.00694284010720953, 0.042244969812188296, -0.04108836352114504),
        (12.000000000000002, 0.006942840107209529, 0.04224496981218829, -0.04108836352114503),
        (1e3, 8.333333055555635e-05, 0.000500083333325, -0.000499916666675),
        (1e100, 8.333333333333332e-102, 5e-101, -5e-101),
    ];

    public static TheoryData<double, double, double, double> CorrectionCases => [.. Corrections];

    [Theory]
    [MemberData(nameof(CorrectionCases))]
    public void CorrectionsKeepTheirRelativeAccuracy(double z, double stirling, double digamma, double remainder)
    {
        // Allow four roundings for evaluation and scaling, and extra for the recurrence below one half.
        var tolerance = z < 0.5 ? Unit : Unit / 4;
        Assert.Equal(stirling, GammaFunctions.StirlingError(z), tolerance * stirling);
        Assert.Equal(digamma, GammaFunctions.DigammaError(z), tolerance * digamma);
        Assert.Equal(remainder, GammaFunctions.DigammaRemainder(z), tolerance * -remainder);
    }

    [Fact]
    public void ExpMinusOneKeepsTheLastBitWhenHalfTheArgumentIsSubnormal()
    {
        // For these x, the terms after x in exp(x) - 1 add up to less than half the smallest positive double.
        foreach (var x in new[] { double.Epsilon, 3 * double.Epsilon, Math.BitIncrement(DoubleConstants.SmallestNormal) })
        {
            Assert.Equal(x, GammaFunctions.ExpMinusOne(x));
            Assert.Equal(-x, GammaFunctions.ExpMinusOne(-x));
        }
    }

    [Fact]
    public void OnlyThePoleOverflowsForTheSmallestArgument()
    {
        const double Z = double.Epsilon;
        Assert.Equal(double.NegativeInfinity, GammaFunctions.Digamma(Z));
        Assert.Equal(Math.Log(Z) + EulerGamma, GammaFunctions.DigammaRemainder(Z), Unit * -Math.Log(Z));
    }

    [Fact]
    public void RepeatedCorrectionsDoNotAllocate()
    {
        _ = GammaFunctions.StirlingError(0.5) + GammaFunctions.DigammaRemainder(0.5);
        var before = AllocationCounter.Start();
        var sum = 0.0;
        for (var i = 1; i <= 24; i++)
        {
            sum += GammaFunctions.StirlingError(i / 2.0) + GammaFunctions.DigammaRemainder(i / 2.0);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(double.IsFinite(sum));
    }

    [Fact]
    public void WholeAndHalfArgumentsMatchTheirProductsAndSums()
    {
        double logWhole = 0, whole = -EulerGamma;
        double logHalf = 0.5 * Math.Log(Math.PI), half = -EulerGamma - (2 * Math.Log(2));
        for (var n = 1; n <= 60; n++)
        {
            Check(n, logWhole, whole);
            Check(n - 0.5, logHalf, half);
            logWhole += Math.Log(n);
            whole += 1.0 / n;
            logHalf += Math.Log(n - 0.5);
            half += 1 / (n - 0.5);
        }

        static void Check(double z, double logGamma, double digamma)
        {
            // The value can lose the rounding of z ln(z), and the sums lose one rounding per term.
            var log = Math.Abs(Math.Log(z));
            Assert.Equal(logGamma, GammaFunctions.LogGamma(z), Unit * (1 + ((1 + z) * log) + z));
            Assert.Equal(digamma, GammaFunctions.Digamma(z), Unit * (1 + log + (1 / z)));
        }
    }

    [Theory]
    [InlineData(1e-300)]
    [InlineData(1e-9)]
    public void SmallArgumentsFollowTheirLimits(double z)
    {
        Assert.Equal(-Math.Log(z) - (EulerGamma * z), GammaFunctions.LogGamma(z), Unit * -Math.Log(z));
        Assert.Equal(1, GammaFunctions.Digamma(z) * -z, 1e-8);
    }

    [Theory]
    [InlineData(1e-307)]
    [InlineData(1e-310)]
    [InlineData(double.Epsilon)]
    public void TheSmallestArgumentsHaveAFiniteLogGamma(double z)
    {
        Assert.Equal(-Math.Log(z), GammaFunctions.LogGamma(z), Unit * -Math.Log(z));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.5)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public void OtherArgumentsHaveNoValue(double z)
    {
        Assert.True(double.IsNaN(GammaFunctions.LogGamma(z)));
        Assert.True(double.IsNaN(GammaFunctions.Digamma(z)));
    }

    [Theory]
    [InlineData(1e-3)]
    [InlineData(0.4)]
    [InlineData(1)]
    [InlineData(3.7)]
    [InlineData(5000)]
    public void LogGammaDrawsHaveTheExpectedMeanAndVariance(double shape)
    {
        var rng = new Philox(71);
        var draws = Enumerable.Range(0, 100_000).Select(_ => Next()).ToArray();
        // The cumulants of the logarithm are the derivatives of the log gamma function.
        var mean = GammaFunctions.Digamma(shape);
        double variance = 0, fourthCumulant = 0;
        const int terms = 20_000;
        for (var k = terms - 1; k >= 0; k--)
        {
            var r = 1 / (shape + k);
            variance += r * r;
            fourthCumulant += 6 * r * r * r * r;
        }

        // The rest of each sum, from the Euler-Maclaurin formula.
        var end = 1 / (shape + terms);
        variance += end + (0.5 * end * end);
        fourthCumulant += (2 * end * end * end) + (3 * end * end * end * end);

        // Five standard errors on each side.
        Assert.InRange(Math.Abs(draws.Average(x => x - mean)), 0, 5 * Math.Sqrt(variance / draws.Length));
        Assert.InRange(
            Math.Abs(draws.Average(x => (x - mean) * (x - mean)) - variance),
            0,
            5 * Math.Sqrt((fourthCumulant + (2 * variance * variance)) / draws.Length));

        double Next()
        {
            var (center, deviation) = rng.NextLogGamma(shape);
            return Math.Log(center) + deviation;
        }
    }
}
