// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Distributions;

/// <summary>Checks the distributions against each other, closed forms, and arguments at their limits.</summary>
public sealed class DistributionTests
{
    private static readonly double[] s_degrees = [0.01, 0.3, 1, 2, 3.7, 24, 119.9, 120, 5_000, 1e8, 1e12, 1e15];

    private static readonly double[] s_fewDegrees = [0.3, 2, 120, 1e12];

    private static readonly double[] s_noncentralities = [-25, 0.6];

    private static readonly double[] s_sumsOfSquares = [3, 5_000];

    private static readonly double[] s_shapes = [0.005, 0.5, 1, 2.6, 59.9, 60, 5e7, 5e14];

    private static readonly double[] s_probabilities =
        [5e-324, 1e-310, 1e-300, 1e-100, 1e-16, 1e-5, 0.02, 0.1, 0.3, 0.49, 0.5, 0.51, 0.7, 0.9, 0.999, 1 - 1e-12];

    /// <summary>Gets a distribution of every type, over the range of its parameters.</summary>
    internal static IEnumerable<(string Name, ContinuousDistribution Distribution)> All =>
    [
        ("Normal", NormalDistribution.Standard),
        ("Normal(100, 15)", new NormalDistribution(100, 15)),
        .. s_degrees.Select(d => ($"ChiSquared({d})", (ContinuousDistribution)new ChiSquaredDistribution(d))),
        .. s_degrees.Select(d => ($"StudentT({d})", (ContinuousDistribution)new StudentTDistribution(d))),
        .. s_degrees.SelectMany(
            d => s_degrees.Select(e => ($"F({d}, {e})", (ContinuousDistribution)new FDistribution(d, e)))),
        ("StudentT(3, 100, 15)", new StudentTDistribution(3, 100, 15)),
        ("StudentT(0.3, -2, 0.001)", new StudentTDistribution(0.3, -2, 0.001)),
        .. s_degrees.SelectMany(
            d => s_noncentralities.Select(
                n => ($"NoncentralStudentT({d}, {n})", (ContinuousDistribution)new NoncentralStudentTDistribution(d, n)))),
        .. s_fewDegrees.SelectMany(
            d => s_fewDegrees.SelectMany(e => s_sumsOfSquares.Select(
                n => ($"NoncentralF({d}, {e}, {n})", (ContinuousDistribution)new NoncentralFDistribution(d, e, n))))),
        ("StudentizedRange(2, 3.7)", new StudentizedRangeDistribution(2, 3.7)),
        ("StudentizedRange(3, 1e15)", new StudentizedRangeDistribution(3, 1e15)),
        ("StudentizedRange(40, 24)", new StudentizedRangeDistribution(40, 24)),
        ("HalfNormal(1)", new HalfNormalDistribution(1)),
        ("HalfNormal(1e-5)", new HalfNormalDistribution(1e-5)),
        .. s_degrees.Select(d => ($"HalfStudentT({d}, 2.5)", (ContinuousDistribution)new HalfStudentTDistribution(d, 2.5))),
        ("Exponential(1)", new ExponentialDistribution(1)),
        ("Exponential(250)", new ExponentialDistribution(250)),
        ("Weibull(0.5, 2)", new WeibullDistribution(0.5, 2)),
        ("Weibull(2.5, 3)", new WeibullDistribution(2.5, 3)),
        .. s_shapes.Select(a => ($"Gamma({a}, 0.02)", (ContinuousDistribution)new GammaDistribution(a, 0.02))),
        .. s_shapes.SelectMany(
            a => s_shapes.Select(b => ($"Beta({a}, {b})", (ContinuousDistribution)new BetaDistribution(a, b)))),
        ("LogNormal(4.6, 0.3)", new LogNormalDistribution(4.6, 0.3)),
        ("LogNormal(0, 5)", new LogNormalDistribution(0, 5)),
        ("Triangular(-1, 0, 3)", new TriangularDistribution(-1, 0, 3)),
        ("Triangular(80, 80, 150)", new TriangularDistribution(80, 80, 150)),
    ];

    [Fact]
    public void Quantiles_RiseAndGiveBackTheirProbability()
    {
        foreach (var (name, distribution) in All)
        {
            var last = double.NegativeInfinity;

            foreach (var probability in s_probabilities)
            {
                var lower = distribution.Quantile(probability);
                var upper = distribution.UpperQuantile(probability);

                Assert.True(lower >= last, $"{name} at {probability:R}: {lower:R} follows {last:R}.");
                last = lower;

                AssertGivesBack(probability, lower, distribution.CumulativeProbability, isUpper: false);
                AssertGivesBack(probability, upper, distribution.UpperProbability, isUpper: true);
            }

            void AssertGivesBack(double probability, double value, Func<double, double> getTail, bool isUpper)
            {
                if (value == 0.0 || double.IsInfinity(value))
                {
                    // The true quantile is beyond the smallest normal number or the largest number.
                    var limit = value == 0.0 ? 2.2250738585072014E-308 : Math.CopySign(double.MaxValue, value);
                    var excess = getTail(limit) - probability;
                    var isBelowLimit = value <= 0.0;

                    Assert.True(
                        (isBelowLimit == isUpper ? excess : -excess) <= (1e-12 * probability) + double.Epsilon,
                        $"{name}: the {(isUpper ? "upper" : "lower")} quantile of {probability:R} is {value:R}.");
                    return;
                }

                if (value == distribution.Minimum || value == distribution.Maximum)
                {
                    // The true quantile is closer to the limit than the next number inside it.
                    var isHighest = value == distribution.Maximum;
                    var excess = getTail(isHighest ? Math.BitDecrement(value) : Math.BitIncrement(value)) - probability;
                    Assert.True(
                        (isHighest == isUpper ? excess : -excess) >= -1e-12 * probability,
                        $"{name}: the {(isUpper ? "upper" : "lower")} quantile of {probability:R} is {value:R}.");
                    return;
                }

                // A subnormal probability has few digits.
                if (probability < 1e-307)
                {
                    return;
                }

                // An error of 1e-15 in the quantile changes the probability by its density.
                var rounding = 1e-15 * Math.Abs(value) * distribution.Density(value);
                Assert.Equal(probability, getTail(value), (1e-12 * probability) + rounding);
            }
        }
    }

    [Theory]
    [InlineData(1.0, 1e-12, 3.1415231561563748e-12)]
    [InlineData(1.0, 5.5511151231257827e-17, 1.7439342490043159e-16)]
    [InlineData(10.0, 1e-9, 2.5699781049089891e-9)]
    [InlineData(1e6, 9.9920072216264089e-15, 2.5046254083608641e-14)]
    public void StudentTQuantile_NearTheCenter_KeepsItsDigits(
        double degreesOfFreedom, double fromCenter, double expected)
    {
        // A tail this close to a half can't tell such small values apart. The references are mpmath's, for the
        // probability that the subtraction rounds to.
        var t = new StudentTDistribution(degreesOfFreedom);

        AssertRelative(expected, t.UpperQuantile(0.5 - fromCenter), 1e-14);
        Assert.Equal(-t.UpperQuantile(0.5 - fromCenter), t.Quantile(0.5 - fromCenter));
    }

    [Fact]
    public void CauchyQuantile_NearTheCenter_MatchesItsClosedForm()
    {
        var cauchy = new StudentTDistribution(1);

        foreach (var probability in new[] { Math.BitDecrement(0.5), 0.5 - 1e-13, 0.4999, 0.4, 0.26, 0.24 })
        {
            AssertRelative(Math.Tan(Math.PI * (0.5 - probability)), cauchy.UpperQuantile(probability), 2e-14);
        }
    }

    [Fact]
    public void Quantiles_JustInsideTheRange_AreNotZeroOrInfinite()
    {
        // With two degrees of freedom in the numerator and one in the denominator this is 0.5 / p² - 0.5.
        var f = new FDistribution(2, 1);
        AssertRelative(1.7976931348621107e308, f.UpperQuantile(5.2738433074318e-155), 5e-13);
        Assert.Equal(double.PositiveInfinity, f.UpperQuantile(5.2738433074318e-155 * (1.0 - 1e-10)));
        Assert.Equal(double.PositiveInfinity, f.UpperQuantile(5.27384e-155));

        // With two degrees of freedom this is -2 ln(1 - p).
        var exponential = new ChiSquaredDistribution(2);
        AssertRelative(2.22507385850722e-308, exponential.Quantile(1.11253692925361e-308), 5e-13);
        Assert.Equal(0.0, exponential.Quantile(1.1125e-308));
    }

    [Fact]
    public void Quantiles_OfSubnormalProbabilities_AreNotAcceptedEarly()
    {
        // Many values have a tail that rounds to the same one of these.
        var exponential = new ChiSquaredDistribution(2);
        var f = new FDistribution(2, 10);

        foreach (var probability in new[] { double.Epsilon, 1e-323, 1e-320, 1e-310 })
        {
            AssertRelative(-2 * Math.Log(probability), exponential.UpperQuantile(probability));
            AssertRelative(5 * Math.Exp(-Math.Log(probability) / 5), f.UpperQuantile(probability), 5e-13);
        }

        // These are mpmath's. They cover the expansion for a large shape, and both methods for t.
        AssertRelative(9858.55841934983552, new ChiSquaredDistribution(5_000).UpperQuantile(1e-320));
        AssertRelative(2080.2014128282441, new ChiSquaredDistribution(5_000).Quantile(1e-320));
        AssertRelative(2402.24768133365596, new ChiSquaredDistribution(300).UpperQuantile(double.Epsilon));
        AssertRelative(6.06576197793985826e107, new StudentTDistribution(3).UpperQuantile(double.Epsilon));
        AssertRelative(43.4557594459184148, new StudentTDistribution(3_000).UpperQuantile(1e-320));
        AssertRelative(3.18800464686122152e-17, new FDistribution(40, 60).Quantile(1e-320));
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(1e15, 5.8e14)]
    [InlineData(1e14, 1e15)]
    [InlineData(1e9, 3e8)]
    public void FTails_AtAdjacentArguments_DoNotCross(double d1, double d2)
    {
        var f = new FDistribution(d1, d2);

        foreach (var start in new[] { 1.0 - 2e-8, 1.0 - 2e-15, 1.0 + 3e-8 })
        {
            var x = start;

            for (var i = 0; i < 24; i++)
            {
                var next = Math.BitIncrement(x);
                Assert.True(f.CumulativeProbability(next) >= f.CumulativeProbability(x), $"Lower, after {x:R}.");
                Assert.True(f.UpperProbability(next) <= f.UpperProbability(x), $"Upper, after {x:R}.");
                x = next;
            }
        }
    }

    [Fact]
    public void SmallTails_BelowOneDegreeOfFreedom_AreNotSubtractedFromOne()
    {
        // Each of these tails is a few thousandths, close to where the method changes. The references are mpmath's.
        AssertRelative(
            0.0016976083209815562,
            new FDistribution(7.063765882156273, 0.010406191464004545).CumulativeProbability(0.005105754083014258));
        AssertRelative(
            0.0020464333870381158,
            new FDistribution(0.013850395568138543, 49.54545630757764).UpperProbability(124.57391897101071));
        AssertRelative(
            0.0016787857438392452,
            new ChiSquaredDistribution(0.011553783858563982).UpperProbability(1.6799577673181831));
    }

    [Theory]
    [InlineData(61_308_567.26, 24.977, 1.6446e-300)]
    [InlineData(59, 14.127, 6.2898e-284)]
    [InlineData(3.7e12, 6.6359, 3.2523e-249)]
    public void UpperQuantile_WhereTheDensityUnderflows_GivesBackItsProbability(
        double d1, double d2, double probability)
    {
        var distribution = new FDistribution(d1, d2);
        var value = distribution.UpperQuantile(probability);

        Assert.True(distribution.Density(value) < 1e-307);
        AssertRelative(probability, distribution.UpperProbability(value), 1e-12);
    }

    [Fact]
    public void Tails_AddUpToOne_AndTheDensityIsNotNegative()
    {
        foreach (var (name, distribution) in All)
        {
            foreach (var x in new[] { -1e300, -3.0, -0.1, 0.0, 1e-300, 0.1, 0.9, 1.0, 1.1, 7.0, 1e5, 1e300 })
            {
                var sum = distribution.CumulativeProbability(x) + distribution.UpperProbability(x);

                Assert.True(Math.Abs(sum - 1.0) <= 1e-15, $"{name} at {x:R}: the tails add up to {sum:R}.");
                Assert.True(distribution.CumulativeProbability(x) is >= 0.0 and <= 1.0, $"{name} at {x:R}");
                Assert.True(distribution.Density(x) >= 0.0, $"{name} at {x:R}: density {distribution.Density(x)}.");
            }
        }
    }

    [Fact]
    public void ClosedForms_AreMatched()
    {
        var exponential = new ChiSquaredDistribution(2);
        var cauchy = new StudentTDistribution(1);
        var two = new StudentTDistribution(2);
        var ratio = new FDistribution(2, 2);

        foreach (var x in new[] { 1e-8, 0.1, 0.7, 1.0, 1.3, 4.0, 25.0, 300.0 })
        {
            AssertRelative(Math.Exp(-x / 2), exponential.UpperProbability(x));
            AssertRelative(Math.Exp(-x / 2) / 2, exponential.Density(x));
            AssertRelative(Math.Atan(1 / x) / Math.PI, cauchy.UpperProbability(x));
            AssertRelative(1 / (Math.PI * (1 + (x * x))), cauchy.Density(x));
            AssertRelative(1 / (2 + (x * x) + (x * Math.Sqrt(2 + (x * x)))), two.UpperProbability(x));
            AssertRelative(1 / (1 + x), ratio.UpperProbability(x));
            AssertRelative(x / (1 + x), ratio.CumulativeProbability(x));
            AssertRelative(1 / ((1 + x) * (1 + x)), ratio.Density(x));
        }
    }

    [Fact]
    public void RelatedDistributions_Agree()
    {
        foreach (var x in new[] { 1e-6, 0.2, 0.9, 1.0, 1.7, 3.0, 12.0 })
        {
            AssertRelative(
                2 * NormalDistribution.Standard.UpperProbability(x),
                new ChiSquaredDistribution(1).UpperProbability(x * x));

            foreach (var d in new[] { 0.5, 1.0, 4.0, 33.0, 2_500.0 })
            {
                // The square of t is F with one degree of freedom in the numerator.
                AssertRelative(
                    2 * new StudentTDistribution(d).UpperProbability(x),
                    new FDistribution(1, d).UpperProbability(x * x));

                foreach (var e in new[] { 0.5, 3.0, 80.0 })
                {
                    // The inverse of F swaps its degrees of freedom.
                    AssertRelative(
                        new FDistribution(d, e).UpperProbability(x),
                        new FDistribution(e, d).CumulativeProbability(1 / x));
                }
            }
        }
    }

    [Fact]
    public void Density_NearZero_DoesNotUnderflowOnTheWay()
    {
        // The density is a multiple of x, but is calculated from its square.
        AssertRelative(1e-200 / 4, new ChiSquaredDistribution(4).Density(1e-200), 5e-13);
        AssertRelative(6e-200, new FDistribution(4, 4).Density(1e-200), 5e-13);

        // The density is 1 / √(2πx).
        AssertRelative(1 / Math.Sqrt(2 * Math.PI * 1e-307), new ChiSquaredDistribution(1).Density(1e-307));
    }

    [Fact]
    public void LogDensity_IsTheLogarithmOfTheDensity()
    {
        var compared = 0;

        foreach (var (name, distribution) in All)
        {
            foreach (var x in new[] { -1e300, -3.0, -0.1, 1e-300, 1e-9, 0.1, 0.9, 1.0, 1.1, 7.0, 90.0, 1e5, 1e300 })
            {
                var density = distribution.Density(x);
                var logDensity = distribution.LogDensity(x);

                if (double.IsNormal(density))
                {
                    // The density's own error is up to about 6e-13.
                    var expected = Math.Log(density);
                    Assert.Equal(expected, logDensity, 1e-12 * (1.0 + Math.Abs(expected)));
                    compared++;
                }
                else
                {
                    Assert.True(
                        density >= 0.0 && (density < 1e-300 ? logDensity < -700.0 : logDensity > 700.0),
                        $"{name} at {x:R}");
                }
            }
        }

        Assert.True(compared > 1_000, $"Only {compared} densities are in range.");
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(-39.0)]
    [InlineData(1e6)]
    [InlineData(1.5e154)]
    public void NormalLogDensity_MatchesItsClosedForm(double z)
    {
        const double LogSqrtTwoPi = 0.91893853320467274;
        var expected = (-0.5 * z * z) - LogSqrtTwoPi;

        AssertLogarithm(expected, NormalDistribution.Standard.LogDensity(z));
        AssertLogarithm(expected - Math.Log(15), new NormalDistribution(0, 15).LogDensity(15 * z));

        // A tiny spread makes the density large, and a wide one makes it small.
        AssertLogarithm(-LogSqrtTwoPi - Math.Log(1e-320), new NormalDistribution(z, 1e-320).LogDensity(z));
        AssertLogarithm(-LogSqrtTwoPi - Math.Log(1e308), new NormalDistribution(z, 1e308).LogDensity(z));
    }

    [Theory]
    [InlineData(-3.865875368807589e-11, 3.0401493067592935e-10, 1.931812284597105e-09, -0.009878369246181816, 2e-14)]
    [InlineData(0.0, 1.470991855595513e-253, -5.015125241039642e-252, 0.06597707823424347, 4e-13)]
    [InlineData(
        -1.6194438537459607e-273, 1.240543816758757e-271, 4.376889977690521e-270, -0.005291577624120111, 4e-13)]
    public void NormalLogDensity_WhoseLargePartsCancel_KeepsTheDigitsThatTheReadmeStates(
        double mean, double standardDeviation, double x, double expected, double limit)
    {
        // Half the square cancels the logarithm of the spread here. A search found these among the largest errors. The
        // expected values are mpmath's.
        var actual = new NormalDistribution(mean, standardDeviation).LogDensity(x);
        Assert.Equal(expected, actual, limit * (1.0 + Math.Abs(expected)));
    }

    [Fact]
    public void LogDensity_BelowTheRangeOfADouble_IsMinusInfinity()
    {
        // Half the square of the first is just inside the range, although the square is not.
        Assert.Equal(-1.7e308, NormalDistribution.Standard.LogDensity(Math.Sqrt(2.0) * Math.Sqrt(1.7e308)), 1e294);
        Assert.Equal(double.NegativeInfinity, NormalDistribution.Standard.LogDensity(1e155));
    }

    [Fact]
    public void NormalLogDensity_AtTheEndOfTheRange_DoesNotOverflowOnTheWay()
    {
        // The rounded quotient has a square that is too large, but the exact logarithm rounds to the largest number. With
        // a mean of zero the exact logarithm is out of range.
        const double Deviation = 5.273843307431499e-139;
        Assert.Equal(-double.MaxValue, new NormalDistribution(1, Deviation).LogDensity(1e16));
        Assert.Equal(-double.MaxValue, new NormalDistribution(-1, Deviation).LogDensity(-1e16));
        Assert.Equal(double.NegativeInfinity, new NormalDistribution(0, Deviation).LogDensity(1e16));

        // The difference from the mean overflows here too. In the second case the rounded steps stay just inside the range,
        // but the exact logarithm does not.
        Assert.Equal(
            -double.MaxValue,
            new NormalDistribution(-1.6859203942674795e+308, 1.5419610696256306e+154).LogDensity(1.2378696763491732e+308));
        Assert.Equal(
            double.NegativeInfinity,
            new NormalDistribution(-1.5518775261241738e+308, 1.710358371027452e+154).LogDensity(1.69121915180963e+308));
        Assert.Equal(double.NegativeInfinity, new NormalDistribution(-double.MaxValue, 1.0).LogDensity(double.MaxValue));
    }

    [Fact]
    public void LogDensity_NearZeroWithTwoDegreesOfFreedom_DoesNotCancel()
    {
        // The density is a half, and one, but the logarithm of x is about -700.
        foreach (var x in new[] { double.Epsilon, 1e-300, 1e-100, 1e-20 })
        {
            Assert.Equal(-Math.Log(2.0), new ChiSquaredDistribution(2).LogDensity(x), 1e-15);

            foreach (var d in new[] { 0.01, 1.0, 9.0, 1e6, 1e15 })
            {
                Assert.Equal(0.0, new FDistribution(2, d).LogDensity(x), 1e-14);
            }
        }
    }

    [Fact]
    public void LogLikelihood_OfAValueFarOut_IsFinite()
    {
        // The README has this example. The values are mpmath's.
        double[] changes = [0.1, -0.4, 0.7, 45];

        var normal = changes.Sum(NormalDistribution.Standard.LogDensity);
        var t = changes.Sum(new StudentTDistribution(degreesOfFreedom: 3).LogDensity);

        AssertLogarithm(-1016.5057541328187, normal);
        AssertLogarithm(-17.449095503719192, t);
        Assert.Equal(double.NegativeInfinity, changes.Sum(x => Math.Log(NormalDistribution.Standard.Density(x))));
    }

    [Fact]
    public void ManyDegreesOfFreedom_ApproachTheLimit()
    {
        // At 1e15 degrees of freedom the tails still differ from the limit by a few parts in 1e13.
        const double Tolerance = 1e-12;

        foreach (var x in new[] { 0.3, 1.0, 2.5, 6.0 })
        {
            AssertRelative(
                NormalDistribution.Standard.UpperProbability(x),
                new StudentTDistribution(1e15).UpperProbability(x),
                Tolerance);

            foreach (var d in new[] { 0.3, 1.0, 5.0 })
            {
                AssertRelative(
                    new ChiSquaredDistribution(d).UpperProbability(x * d),
                    new FDistribution(d, 1e15).UpperProbability(x),
                    Tolerance);
            }
        }
    }

    [Fact]
    public void NormalDistribution_IsShiftedAndScaled()
    {
        var normal = new NormalDistribution(100, 15);

        Assert.Equal(NormalDistribution.Standard.UpperProbability(2), normal.UpperProbability(130));
        Assert.Equal(NormalDistribution.Standard.Density(-1) / 15, normal.Density(85), 1e-17);
        Assert.Equal(129.39945976810, normal.Quantile(0.975), 1e-10);
        Assert.Equal(0.5, normal.CumulativeProbability(100));
        Assert.Equal((100.0, 225.0, 15.0), (normal.Mean, normal.Variance, normal.StandardDeviation));
    }

    [Fact]
    public void SymmetricDistributions_AreMirrored()
    {
        foreach (var distribution in new ContinuousDistribution[]
        {
            NormalDistribution.Standard, new StudentTDistribution(0.4), new StudentTDistribution(17),
        })
        {
            Assert.Equal(0.0, distribution.Quantile(0.5));
            Assert.Equal(0.5, distribution.CumulativeProbability(0.0));

            foreach (var x in new[] { 1e-9, 0.4, 2.2, 30.0, 1e200 })
            {
                Assert.Equal(distribution.UpperProbability(x), distribution.CumulativeProbability(-x));
                Assert.Equal(distribution.Density(x), distribution.Density(-x));
                Assert.Equal(distribution.LogDensity(x), distribution.LogDensity(-x));
            }

            foreach (var probability in new[] { 1e-200, 0.001, 0.3 })
            {
                Assert.Equal(distribution.UpperQuantile(probability), -distribution.Quantile(probability));
            }
        }
    }

    [Fact]
    public void StudentT_FarFromZero_DoesNotOverflow()
    {
        // Far from zero the Cauchy tail approaches 1 / (πx). Squaring these arguments would overflow.
        var cauchy = new StudentTDistribution(1);

        AssertRelative(1 / Math.PI / 1e200, cauchy.UpperProbability(1e200));
        AssertRelative(1 / Math.PI / 1e300, cauchy.CumulativeProbability(-1e300));
        AssertRelative(1e300 / Math.PI, cauchy.UpperQuantile(1e-300));
    }

    [Fact]
    public void ChiSquared_AtTheEndsOfTheRange_IsInRange()
    {
        // Halving the smallest number gives zero. Dividing the largest by a small shape gives infinity.
        AssertRelative(1.7948069285245254e161, new ChiSquaredDistribution(1).Density(double.Epsilon), 5e-13);
        AssertRelative(2.5566693402183834e307, new ChiSquaredDistribution(0.09).Density(double.Epsilon), 5e-13);
        Assert.Equal(0.5, new ChiSquaredDistribution(2).Density(double.Epsilon), 1e-12);
        Assert.Equal(0.0, new ChiSquaredDistribution(1).Density(-double.Epsilon));

        // Even the square root of the exponential is too small for a normal number here.
        AssertRelative(2.6412756832920452e-305, new ChiSquaredDistribution(3.9).Density(1e-320), 5e-13);

        var small = new ChiSquaredDistribution(0.01);
        AssertRelative(0.0241661948617129, small.CumulativeProbability(double.Epsilon));

        foreach (var x in new[] { 1e308, double.MaxValue })
        {
            Assert.Equal(
                (0.0, 1.0, 0.0), (small.Density(x), small.CumulativeProbability(x), small.UpperProbability(x)));
        }
    }

    [Fact]
    public void F_AtTheEndsOfTheRange_IsInRange()
    {
        // With two degrees of freedom on one side, the tails have a closed form.
        var large = new FDistribution(2, 0.02);
        var small = new FDistribution(0.02, 2);

        foreach (var x in new[] { 1e280, 1e289, 1e291, 1e306, 1e308, double.MaxValue })
        {
            // This is (1 + 100x) to the power -0.01.
            var expected = Math.Exp(-0.01 * (Math.Log(100) + Math.Log(x)));
            AssertRelative(expected, large.UpperProbability(x));
            Assert.Equal(0.01 * expected / x, large.Density(x), 1e-12 * (expected / x));
            AssertRelative(expected, small.CumulativeProbability(1 / x));
        }

        AssertRelative(4.155418430082996e306, large.UpperQuantile(0.00082), 5e-13);
        AssertRelative(2.4064965221324946e-307, small.Quantile(0.00082), 5e-13);
        AssertRelative(0.0008174689566705722, new FDistribution(0.02, 1e15).CumulativeProbability(1e-307));
        Assert.Equal(1.0, new FDistribution(2, 1e15).Density(double.Epsilon), 1e-12);
        AssertRelative(3.9583213790472932e-307, new FDistribution(3.9, 4).Density(double.Epsilon), 5e-13);
    }

    [Fact]
    public void Normal_AtTheEndsOfTheRange_IsInRange()
    {
        Assert.Equal(1e200, new NormalDistribution(0, 1e200).StandardDeviation);
        Assert.Equal(1e-200, new NormalDistribution(0, 1e-200).StandardDeviation);
        AssertRelative(1.4632702508383808e-48, new NormalDistribution(0, 1e-300).Density(4e-299), 5e-13);
        AssertRelative(1.1923534138593848e-300, new NormalDistribution(0, 1e-322).Density(5.287e-321));

        // The difference from the mean does not fit in a double, nor does the distance to the quantile.
        var wide = new NormalDistribution(-1e308, 1e308);
        Assert.Equal(5.3990966513188051e-310, wide.Density(1e308), 1e-322);
        AssertRelative(0.02275013194817921, wide.UpperProbability(1e308));
        AssertRelative(9.599639845400541e307, wide.UpperQuantile(0.025));
    }

    [Fact]
    public void MomentsThatDoNotExist_AreNaNOrInfinite()
    {
        Assert.Equal((7.0, 14.0), Moments(new ChiSquaredDistribution(7)));
        Assert.Equal((double.NaN, double.NaN), Moments(new StudentTDistribution(1)));
        Assert.Equal((0.0, double.PositiveInfinity), Moments(new StudentTDistribution(2)));
        Assert.Equal((0.0, 1.25), Moments(new StudentTDistribution(10)));
        Assert.Equal((double.NaN, double.NaN), Moments(new FDistribution(3, 2)));
        Assert.Equal((2.0, double.PositiveInfinity), Moments(new FDistribution(3, 4)));

        var (mean, variance) = Moments(new FDistribution(5, 10));
        Assert.Equal(1.25, mean);
        Assert.Equal(1.3541666666666667, variance, 1e-15);

        static (double Mean, double Variance) Moments(ContinuousDistribution distribution)
        {
            return (distribution.Mean, distribution.Variance);
        }
    }

    [Fact]
    public void Limits_AreExact()
    {
        foreach (var (name, distribution) in All)
        {
            var (lowest, highest) = distribution switch
            {
                NormalDistribution or StudentTDistribution or NoncentralStudentTDistribution =>
                    (double.NegativeInfinity, double.PositiveInfinity),
                BetaDistribution => (0.0, 1.0),
                TriangularDistribution triangular => (triangular.Low, triangular.High),
                _ => (0.0, double.PositiveInfinity),
            };

            Assert.True((lowest, highest) == (distribution.Minimum, distribution.Maximum), name);
            Assert.Equal(0.0, distribution.CumulativeProbability(double.NegativeInfinity));
            Assert.Equal(1.0, distribution.UpperProbability(double.NegativeInfinity));
            Assert.Equal(1.0, distribution.CumulativeProbability(double.PositiveInfinity));
            Assert.Equal(0.0, distribution.UpperProbability(double.PositiveInfinity));
            Assert.True(distribution.Density(double.NegativeInfinity) == 0.0, name);
            Assert.True(distribution.Density(double.PositiveInfinity) == 0.0, name);
            Assert.True(distribution.LogDensity(double.NegativeInfinity) == double.NegativeInfinity, name);
            Assert.True(distribution.LogDensity(double.PositiveInfinity) == double.NegativeInfinity, name);
            Assert.True(distribution.Quantile(0.0) == lowest, name);
            Assert.True(distribution.UpperQuantile(1.0) == lowest, name);
            Assert.True(distribution.Quantile(1.0) == highest, name);
            Assert.True(distribution.UpperQuantile(0.0) == highest, name);
        }
    }

    [Theory]
    [InlineData(1.0, double.PositiveInfinity)]
    [InlineData(2.0, 0.5)]
    [InlineData(3.0, 0.0)]
    public void DensityAtZero_DependsOnTheDegreesOfFreedom(double degreesOfFreedom, double expected)
    {
        Assert.Equal(expected, new ChiSquaredDistribution(degreesOfFreedom).Density(0.0));

        // F has the same shape there, but a density of one for two degrees of freedom.
        var ratio = new FDistribution(degreesOfFreedom, 9);
        Assert.Equal(degreesOfFreedom == 2.0 ? 1.0 : expected, ratio.Density(0.0));

        Assert.Equal(Math.Log(expected), new ChiSquaredDistribution(degreesOfFreedom).LogDensity(0.0), 1e-15);
        Assert.Equal(degreesOfFreedom == 2.0 ? 0.0 : Math.Log(expected), ratio.LogDensity(0.0));

        // Neither can be negative.
        Assert.Equal(double.NegativeInfinity, new ChiSquaredDistribution(degreesOfFreedom).LogDensity(-1e-300));
        Assert.Equal(double.NegativeInfinity, ratio.LogDensity(-1e-300));
    }

    [Fact]
    public void NaN_GivesNaN()
    {
        foreach (var (_, distribution) in All)
        {
            Assert.Equal(double.NaN, distribution.Density(double.NaN));
            Assert.Equal(double.NaN, distribution.LogDensity(double.NaN));
            Assert.Equal(double.NaN, distribution.CumulativeProbability(double.NaN));
            Assert.Equal(double.NaN, distribution.UpperProbability(double.NaN));
            Assert.Equal(double.NaN, distribution.Quantile(double.NaN));
            Assert.Equal(double.NaN, distribution.UpperQuantile(double.NaN));
        }
    }

    [Theory]
    [InlineData(-1e-300)]
    [InlineData(1.0000000000000002)]
    [InlineData(double.PositiveInfinity)]
    public void Quantile_OfAnImpossibleProbability_Throws(double probability)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => NormalDistribution.Standard.Quantile(probability));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => NormalDistribution.Standard.UpperQuantile(probability));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(0.0099)]
    [InlineData(1.1e15)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public void DegreesOfFreedom_OutOfRange_Throw(double value)
    {
        Assert.Equal(
            "degreesOfFreedom",
            Assert.Throws<ArgumentOutOfRangeException>(() => new ChiSquaredDistribution(value)).ParamName);
        Assert.Equal(
            "degreesOfFreedom",
            Assert.Throws<ArgumentOutOfRangeException>(() => new StudentTDistribution(value)).ParamName);
        Assert.Equal(
            "numeratorDegreesOfFreedom",
            Assert.Throws<ArgumentOutOfRangeException>(() => new FDistribution(value, 3)).ParamName);
        Assert.Equal(
            "denominatorDegreesOfFreedom",
            Assert.Throws<ArgumentOutOfRangeException>(() => new FDistribution(3, value)).ParamName);
    }

    [Theory]
    [InlineData(double.NaN, 1.0)]
    [InlineData(double.PositiveInfinity, 1.0)]
    [InlineData(0.0, 0.0)]
    [InlineData(0.0, -1.0)]
    [InlineData(0.0, double.NaN)]
    [InlineData(0.0, double.PositiveInfinity)]
    public void NormalParameters_ThatAreImpossible_Throw(double mean, double standardDeviation)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new NormalDistribution(mean, standardDeviation));
    }

    /// <summary>Allows 32 roundings of the logarithm, or of one if that is larger.</summary>
    private static void AssertLogarithm(double expected, double actual)
    {
        Assert.Equal(expected, actual, 3.6e-15 * (1.0 + Math.Abs(expected)));
    }

    private static void AssertRelative(double expected, double actual, double tolerance = 5e-14)
    {
        Assert.Equal(expected, actual, tolerance * expected);
    }
}
