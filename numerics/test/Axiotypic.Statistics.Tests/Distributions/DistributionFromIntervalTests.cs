// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Distributions;

/// <summary>Checks the distributions that are fitted to a range with a known probability.</summary>
public sealed class DistributionFromIntervalTests
{
    private delegate ContinuousDistribution Factory(double lower, double upper, double level);

    private static readonly (string Name, Factory Create)[] s_anyRange =
    [
        ("Normal", NormalDistribution.FromInterval),
        ("StudentT(1)", (lower, upper, level) => StudentTDistribution.FromInterval(1, lower, upper, level)),
        ("StudentT(4.5)", (lower, upper, level) => StudentTDistribution.FromInterval(4.5, lower, upper, level)),
    ];

    private static readonly (string Name, Factory Create)[] s_positive =
    [
        ("LogNormal", LogNormalDistribution.FromInterval),
        ("Gamma", GammaDistribution.FromInterval),
    ];

    private static readonly (string Name, Factory Create)[] s_shares = [("Beta", BetaDistribution.FromInterval)];

    private static readonly double[] s_levels = [0.2, 0.5, 0.8, 0.9, 0.95, 0.999, 1 - 1e-9];

    [Fact]
    public void GetInterval_GivesTheRangeBack()
    {
        var positive = new[] { (1.0, 8.0), (80, 150), (1e-12, 3e-12), (0.5, 0.52), (1e-3, 50), (1e100, 1e101) };
        var shares = new[] { (0.1, 0.4), (0.001, 0.002), (0.02, 0.97), (0.9, 0.999), (0.49, 0.51), (1e-9, 1e-7) };

        CheckAll(s_anyRange, [.. positive, (-3, 8), (-1e-3, 0), (-1e200, 1e180), (1000, 1000.5)]);
        CheckAll(s_positive, positive);
        CheckAll([.. s_positive, .. s_anyRange, .. s_shares], shares);

        static void CheckAll((string, Factory)[] factories, (double, double)[] ranges)
        {
            foreach (var (name, create) in factories)
            {
                foreach (var (lower, upper) in ranges)
                {
                    foreach (var level in s_levels)
                    {
                        // An end can only be as exact as the larger of the two if the center is subtracted from it.
                        var distribution = create(lower, upper, level);
                        var isMoved = distribution is NormalDistribution or StudentTDistribution;
                        var size = isMoved ? Math.Max(Math.Abs(lower), Math.Abs(upper)) : 0.0;
                        var actual = distribution.GetInterval(level);
                        AssertClose(lower, actual.Lower, Math.Max(size, Math.Abs(lower)));
                        AssertClose(upper, actual.Upper, Math.Max(size, Math.Abs(upper)));

                        void AssertClose(double expected, double end, double scale)
                        {
                            Assert.True(
                                Math.Abs(end - expected) <= 1e-12 * scale,
                                $"{name}, {level} between {lower:R} and {upper:R}: got {end:R}.");
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void FromInterval_LeavesOutTheSameProbabilityOnEachSide()
    {
        foreach (var (name, create) in new[] { s_anyRange, s_positive, s_shares }.SelectMany(f => f))
        {
            var distribution = create(0.1, 0.4, 0.9);

            Assert.True(Math.Abs(distribution.CumulativeProbability(0.1) - 0.05) < 1e-14, name);
            Assert.True(Math.Abs(distribution.UpperProbability(0.4) - 0.05) < 1e-14, name);
            Assert.True(Math.Abs(distribution.ProbabilityBetween(0.1, 0.4) - 0.9) < 1e-14, name);
        }
    }

    [Fact]
    public void SymmetricDistributions_AreCenteredOnTheRange()
    {
        var normal = NormalDistribution.FromInterval(1, 8, 0.9);
        Assert.Equal(4.5, normal.Mean);

        // Half the width, over the 95% point of a printed normal table.
        Assert.Equal(3.5 / 1.644853626951473, normal.StandardDeviation, 1e-14);

        // The 95% point for one degree of freedom is tan(0.45π).
        var cauchy = StudentTDistribution.FromInterval(1, 1, 8, 0.9);
        Assert.Equal((1.0, 4.5), (cauchy.DegreesOfFreedom, cauchy.Location));
        Assert.Equal(3.5 / Math.Tan(0.45 * Math.PI), cauchy.Scale, 1e-14);
    }

    [Fact]
    public void LogNormal_HasTheGeometricMeanAsItsMedian()
    {
        var demand = LogNormalDistribution.FromInterval(80, 150, 0.9);

        Assert.Equal(Math.Sqrt(80 * 150), demand.Quantile(0.5), 1e-11);
        Assert.Equal(Math.Log(150.0 / 80) / (2 * 1.644853626951473), demand.LogStandardDeviation, 1e-15);
    }

    [Fact]
    public void Beta_ForTheMirroredRange_SwapsItsShapes()
    {
        var share = BetaDistribution.FromInterval(0.125, 0.375, 0.8);
        var rest = BetaDistribution.FromInterval(0.625, 0.875, 0.8);

        Assert.Equal(share.Alpha, rest.Beta, 1e-13 * share.Alpha);
        Assert.Equal(share.Beta, rest.Alpha, 1e-13 * share.Beta);
    }

    [Fact]
    public void Exponential_IsFoundAsAGamma()
    {
        // The quantiles of an exponential distribution are -ln(1 - p) / rate.
        var gamma = GammaDistribution.FromInterval(-Math.Log(0.95) / 4, -Math.Log(0.05) / 4, 0.9);

        Assert.Equal(1.0, gamma.Shape, 1e-13);
        Assert.Equal(4.0, gamma.Rate, 1e-12);
    }

    [Fact]
    public void FromInterval_DividesBeforeRoundingASubnormalHalfWidth()
    {
        // The width and the level are equal. At this scale the density is constant across the interval,
        // so its peak must be one. The normal peak is 1 / (σ √(2π)) and the Cauchy peak is 1 / (π σ).
        var normal = NormalDistribution.FromInterval(0.0, double.Epsilon, double.Epsilon);
        var cauchy = StudentTDistribution.FromInterval(1.0, 0.0, double.Epsilon, double.Epsilon);

        Assert.Equal(1.0 / Math.Sqrt(2.0 * Math.PI), normal.StandardDeviation, 1e-15);
        Assert.Equal(1.0 / Math.PI, cauchy.Scale, 1e-15);
    }

    [Fact]
    public void RangesAtTheEndsOfADouble_DoNotOverflow()
    {
        var wide = NormalDistribution.FromInterval(-1.7e308, 1.7e308, 0.9);
        Assert.Equal(0.0, wide.Mean);
        Assert.Equal(1.7e308 / 1.644853626951473, wide.StandardDeviation, 1e294);

        var high = NormalDistribution.FromInterval(1.5e308, 1.7e308, 0.9);
        Assert.Equal(1.6e308, high.Mean, 1e293);

        var tiny = LogNormalDistribution.FromInterval(5e-324, 1.7e308, 0.9);
        Assert.Equal(Math.Log(1.7e308) - Math.Log(5e-324), 2 * 1.644853626951473 * tiny.LogStandardDeviation, 1e-11);

        // A level this small needs a scale that is far larger than the range.
        var flat = NormalDistribution.FromInterval(-1, 1, 1e-300);
        Assert.Equal(Math.Sqrt(2 / Math.PI) * 1e300, flat.StandardDeviation, 1e286);
    }

    [Theory]
    [InlineData(1e-9)]
    [InlineData(1e-17)]
    [InlineData(1e-300)]
    public void GetInterval_OfALevelNearZero_GivesTheRangeBack(double level)
    {
        // The width comes from the level itself, because one less the level has lost its digits.
        Check(NormalDistribution.FromInterval(-1, 1, level).GetInterval(level), -1, 1);
        Check(StudentTDistribution.FromInterval(4, -1, 1, level).GetInterval(level), -1, 1);
        Check(LogNormalDistribution.FromInterval(0.5, 8, level).GetInterval(level), 0.5, 8);

        static void Check((double Lower, double Upper) actual, double lower, double upper)
        {
            Assert.Equal(lower, actual.Lower, 1e-14 * Math.Abs(lower));
            Assert.Equal(upper, actual.Upper, 1e-14 * upper);
        }
    }

    [Fact]
    public void RangesOfTheSmallestShape_AreFitted()
    {
        const double Shape = ContinuousDistribution.SmallestShape;

        var (lower, upper) = new GammaDistribution(Shape, 1).GetInterval(0.9);
        var gamma = GammaDistribution.FromInterval(lower, upper, 0.9);
        Assert.Equal(Shape, gamma.Shape, 1e-12 * Shape);
        Assert.Equal(1.0, gamma.Rate, 1e-12);

        // A slightly wider range needs a smaller shape, so the limit is not the answer.
        Assert.Equal("upper", GetParameter(() => GammaDistribution.FromInterval(0.99 * lower, upper, 0.9)));

        (lower, upper) = new BetaDistribution(Shape, 2).GetInterval(0.9);
        var beta = BetaDistribution.FromInterval(lower, upper, 0.9);
        Assert.Equal(Shape, beta.Alpha, 1e-12 * Shape);
        Assert.Equal(2.0, beta.Beta, 1e-11);
        Assert.Equal("upper", GetParameter(() => BetaDistribution.FromInterval(0.99 * lower, upper, 0.9)));
    }

    [Fact]
    public void RangesOfTheLargestShape_AreFitted()
    {
        const double Shape = ContinuousDistribution.LargestShape;

        // The ends are so close together that few digits of the distance between them are left.
        var (lower, upper) = new GammaDistribution(Shape, 1).GetInterval(0.9);
        var gamma = GammaDistribution.FromInterval(lower, upper, 0.9);
        Assert.Equal(Shape, gamma.Shape, 1e-6 * Shape);
        Assert.Equal(1.0, gamma.Rate, 1e-6);

        (lower, upper) = new BetaDistribution(Shape, Shape).GetInterval(0.9);
        var beta = BetaDistribution.FromInterval(lower, upper, 0.9);
        Assert.Equal(Shape, beta.Alpha, 1e-6 * Shape);
        Assert.Equal(Shape, beta.Beta, 1e-6 * Shape);
    }

    [Fact]
    public void EndsThatNoShapeFits_Throw()
    {
        foreach (var create in new Factory[] { GammaDistribution.FromInterval, BetaDistribution.FromInterval })
        {
            // The first needs shapes of about 1e25, and the second a shape of about 0.001 for the smaller end.
            Assert.Equal("upper", GetParameter(() => create(0.5, Math.BitIncrement(0.5), 0.9)));
            Assert.Equal("upper", GetParameter(() => create(1e-300, 0.5, 0.5)));

            // The ratio of the ends needs a shape of about 0.0037, by mpmath, and the smallest is 0.005.
            Assert.Equal("upper", GetParameter(() => create(1e-5, 0.5, 0.02)));

            // Both ends are the median of a level this close to zero.
            Assert.Equal("upper", GetParameter(() => create(0.2, 0.4, 1e-300)));
        }

        Assert.Equal("level", GetParameter(() => NormalDistribution.FromInterval(-1e200, 1e200, 1e-200)));
        Assert.Equal("upper", GetParameter(() => GammaDistribution.FromInterval(1e-320, 2e-320, 0.9)));
    }

    [Fact]
    public void ImpossibleArguments_Throw()
    {
        foreach (var (name, create) in new[] { s_anyRange, s_positive, s_shares }.SelectMany(f => f))
        {
            foreach (var bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            {
                Assert.True(GetParameter(() => create(bad, 0.5, 0.9)) == "lower", $"{name}, {bad}");
                Assert.True(GetParameter(() => create(0.1, bad, 0.9)) == "upper", $"{name}, {bad}");
            }

            foreach (var level in new[] { 0.0, 1.0, -0.5, 90.0, double.NaN })
            {
                Assert.True(GetParameter(() => create(0.1, 0.5, level)) == "level", $"{name}, {level}");
            }

            Assert.True(GetParameter(() => create(0.5, 0.5, 0.9)) == "upper", name);
            Assert.True(GetParameter(() => create(0.5, 0.4, 0.9)) == "upper", name);
        }

        foreach (var (name, create) in new[] { s_positive, s_shares }.SelectMany(f => f))
        {
            Assert.True(GetParameter(() => create(0, 0.5, 0.9)) == "lower", name);
            Assert.True(GetParameter(() => create(-1, 0.5, 0.9)) == "lower", name);
        }

        Assert.Equal("upper", GetParameter(() => BetaDistribution.FromInterval(0.5, 1, 0.9)));
        Assert.Equal("lower", GetParameter(() => BetaDistribution.FromInterval(1, 2, 0.9)));
        Assert.Equal("degreesOfFreedom", GetParameter(() => StudentTDistribution.FromInterval(0, 1, 2, 0.9)));
    }

    private static string? GetParameter(Action action)
    {
        return Assert.Throws<ArgumentOutOfRangeException>(action).ParamName;
    }
}
