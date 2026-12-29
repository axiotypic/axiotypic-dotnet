// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Distributions;

/// <summary>Checks the half-normal, the half-t and the t distribution with a location and a scale.</summary>
public sealed class HalfAndMovedDistributionTests
{
    [Fact]
    public void HalfNormal_LogDensityNearTheEndOfTheRange_IsThatOfTheNormal()
    {
        foreach (var scale in new[] { 0.7, 1.1, 3.0, 7.0 })
        {
            var half = new HalfNormalDistribution(scale);
            var normal = new NormalDistribution(0, scale);

            // Half the square of this over the scale is just below the largest double. The logarithm of two is too small to
            // change it.
            var x = scale * 1.896150381621835e154;

            for (var i = 0; i < 12; i++)
            {
                Assert.Equal(normal.LogDensity(x), half.LogDensity(x));
                x = Math.BitIncrement(x);
            }
        }
    }

    private static readonly double[] s_values = [1e-12, 0.03, 0.6, 0.7, 0.8, 1.0, 2.5, 9.0, 30.0];

    [Fact]
    public void HalfNormal_IsTheSizeOfANormalValue()
    {
        var half = new HalfNormalDistribution(scale: 2);
        var normal = new NormalDistribution(0, 2);

        Assert.Equal(2.0, half.Scale);

        foreach (var x in s_values)
        {
            AssertRelative(2 * normal.Density(x), half.Density(x));
            AssertRelative(2 * normal.UpperProbability(x), half.UpperProbability(x));

            // The square of a standard normal value is chi-squared, which keeps the digits near zero.
            AssertRelative(
                new ChiSquaredDistribution(1).CumulativeProbability(x * x / 4), half.CumulativeProbability(x));
        }

        foreach (var probability in new[] { 1e-300, 1e-6, 0.2, 0.5 })
        {
            AssertRelative(
                2 * Math.Sqrt(new ChiSquaredDistribution(1).UpperQuantile(probability)),
                half.UpperQuantile(probability));
        }

        AssertRelative(Math.Sqrt(2 * Math.PI) * 1e-300, half.Quantile(1e-300));
    }

    [Fact]
    public void HalfNormal_HasItsOwnMoments()
    {
        // The references are mpmath's.
        var half = new HalfNormalDistribution(2);
        AssertRelative(1.5957691216057308, half.Mean, 1e-15);
        AssertRelative(1.4535209105296747, half.Variance, 1e-15);
        AssertRelative(1.205620549978174, half.StandardDeviation, 1e-15);
        AssertRelative(1.205620549978174e-200 / 2, new HalfNormalDistribution(1e-200).StandardDeviation, 1e-15);
    }

    [Fact]
    public void HalfNormal_OfASubnormalProbability_KeepsItsDigits()
    {
        // Half of the smallest number would round to zero, and the quantile of zero is infinite.
        var quantile = new HalfNormalDistribution(1).UpperQuantile(double.Epsilon);
        Assert.Equal(38.48540833556734, quantile, 1e-12);
    }

    [Fact]
    public void HalfNormal_UpperProbability_RoundsAfterCombiningBothTails()
    {
        // At x = 38.49, the bounds x / (1 + x²) and 1 / x for the normal tail over its density put
        // the sum of the two tails between 0.83 and 0.85 times the smallest positive double.
        Assert.Equal(double.Epsilon, new HalfNormalDistribution(1).UpperProbability(38.49));
    }

    [Fact]
    public void HalfDistributions_RoundTheDensityAfterCombiningBothSides()
    {
        // At 38.59 the half-normal density, √(2 / π) exp(-x² / 2), is about 0.68 times double.Epsilon.
        Assert.Equal(double.Epsilon, new HalfNormalDistribution(1).Density(38.59));

        // At 4e161 the half-Cauchy density, 2 / (π (1 + x²)), is about 0.81 times double.Epsilon.
        Assert.Equal(double.Epsilon, new HalfStudentTDistribution(1, 1).Density(4e161));
    }

    [Fact]
    public void HalfStudentT_IsTheSizeOfAStudentTValue()
    {
        foreach (var degreesOfFreedom in new[] { 0.4, 1.0, 3.0, 50.0 })
        {
            var half = new HalfStudentTDistribution(degreesOfFreedom, scale: 2);
            var whole = new StudentTDistribution(degreesOfFreedom, 0, 2);

            Assert.Equal((degreesOfFreedom, 2.0), (half.DegreesOfFreedom, half.Scale));

            foreach (var x in s_values)
            {
                AssertRelative(2 * whole.Density(x), half.Density(x));
                AssertRelative(2 * whole.UpperProbability(x), half.UpperProbability(x));
                AssertRelative(
                    new FDistribution(1, degreesOfFreedom).CumulativeProbability(x * x / 4),
                    half.CumulativeProbability(x),
                    2e-13);
            }

            foreach (var probability in new[] { 1e-100, 1e-6, 0.2, 0.5 })
            {
                AssertRelative(whole.UpperQuantile(probability / 2), half.UpperQuantile(probability), 1e-12);
            }
        }
    }

    [Fact]
    public void HalfStudentT_WithOneDegreeOfFreedom_IsHalfCauchy()
    {
        var half = new HalfStudentTDistribution(1, 25);

        foreach (var x in new[] { 1e-200, 1e-11, 0.4, 25.0, 1e5, 1e250 })
        {
            AssertRelative(2 / Math.PI * Math.Atan(x / 25), half.CumulativeProbability(x));
            AssertRelative(2 / Math.PI * Math.Atan(25 / x), half.UpperProbability(x));
        }

        // The method changes at 1e-10.
        foreach (var probability in new[] { 1e-300, 0.99e-10, 1.01e-10, 0.1, 0.5 })
        {
            AssertRelative(25 * Math.Tan(Math.PI / 2 * probability), half.Quantile(probability));
        }

        Assert.Equal((double.NaN, double.NaN, double.NaN), (half.Mean, half.Variance, half.StandardDeviation));
    }

    [Theory]
    [InlineData(4, 3, 3.0, 9.0)]
    [InlineData(3, 1, 1.1026577908435842, 1.7841457962919467)]
    [InlineData(30, 0.5, 0.409274674028377, 0.10035138405610862)]
    [InlineData(2, 1, 1.4142135623730951, double.PositiveInfinity)]
    public void HalfStudentT_HasItsOwnMoments(double degreesOfFreedom, double scale, double mean, double variance)
    {
        // The references are mpmath's.
        var half = new HalfStudentTDistribution(degreesOfFreedom, scale);
        AssertRelative(mean, half.Mean, 5e-15);
        Assert.Equal(variance, half.Variance, 2e-14);
        Assert.Equal(Math.Sqrt(variance), half.StandardDeviation, 2e-14);
    }

    [Fact]
    public void StudentT_WithALocationAndAScale_IsMovedAndStretched()
    {
        var standard = new StudentTDistribution(4);
        var moved = new StudentTDistribution(degreesOfFreedom: 4, location: 100, scale: 8);

        Assert.Equal((4.0, 100.0, 8.0), (moved.DegreesOfFreedom, moved.Location, moved.Scale));
        Assert.Equal((0.0, 1.0), (standard.Location, standard.Scale));
        Assert.Equal((100.0, 128.0), (moved.Mean, moved.Variance));
        AssertRelative(Math.Sqrt(128), moved.StandardDeviation);

        foreach (var t in new[] { -20.0, -1.5, 0.0, 0.25, 3.0 })
        {
            var x = 100 + (8 * t);
            Assert.Equal(standard.CumulativeProbability(t), moved.CumulativeProbability(x));
            Assert.Equal(standard.UpperProbability(t), moved.UpperProbability(x));
            Assert.Equal(standard.Density(t) / 8, moved.Density(x));
            Assert.Equal(standard.LogDensity(t) - Math.Log(8), moved.LogDensity(x), 1e-14);
        }

        foreach (var probability in new[] { 1e-9, 0.1, 0.4, 0.5, 0.9 })
        {
            Assert.Equal(100 + (8 * standard.Quantile(probability)), moved.Quantile(probability), 1e-13 * 1e4);
        }

        Assert.Equal(double.NaN, new StudentTDistribution(1, 5, 2).Mean);
        Assert.Equal(double.PositiveInfinity, new StudentTDistribution(2, 5, 2).Variance);
        Assert.Equal(1e-200, new StudentTDistribution(4, 0, 1e-200).StandardDeviation / Math.Sqrt(2), 1e-214);
    }

    [Fact]
    public void StudentT_FarFromTheCenterAtASubnormalDistance_HasAFiniteDensity()
    {
        // At 2^40 scales the Cauchy density is 1 / (π scale (1 + 2^80)). The one rounds away.
        var distance = Math.ScaleB(double.Epsilon, 40);
        var expected = Math.ScaleB(1.0 / Math.PI, 1074 - 80);
        AssertRelative(expected, new StudentTDistribution(1, 0, double.Epsilon).Density(distance));
        AssertRelative(2 * expected, new HalfStudentTDistribution(1, double.Epsilon).Density(distance));

        // With a thinner tail the density underflows even after scaling.
        Assert.Equal(0.0, new StudentTDistribution(100, 0, double.Epsilon).Density(distance));
    }

    [Fact]
    public void StudentT_WithATinyScale_DoesNotOverflow()
    {
        // With so few degrees of freedom the tail is not small even here. The references are mpmath's. The first value is
        // more scales from zero than a double can hold, and so is the distance itself for the second.
        AssertRelative(0.0006412205469150822, new HalfStudentTDistribution(0.01, 1e-10).UpperProbability(1e308), 1e-13);
        AssertRelative(
            0.0003740822783612856, new StudentTDistribution(0.01, -1e308, 1e-3).UpperProbability(1e308), 1e-13);
        Assert.Equal(1.0, new StudentTDistribution(5, -1e308, double.Epsilon).CumulativeProbability(1e308));
        Assert.Equal(0.0, new StudentTDistribution(5, -1e308, double.Epsilon).Density(1e308));
    }

    [Fact]
    public void StudentT_WithAnOverflowingDistanceAndFiniteRatio_MatchesTheCauchy()
    {
        var distribution = new StudentTDistribution(1, -1e308, 1e308);
        AssertRelative(Math.Atan(0.5) / Math.PI, distribution.UpperProbability(1e308));
        Assert.Equal((0.2 / Math.PI) / 1e308, distribution.Density(1e308), 2 * double.Epsilon);
        Assert.Equal(-Math.Log(5 * Math.PI) - Math.Log(1e308), distribution.LogDensity(1e308), 1e-12);
    }

    [Fact]
    public void StudentT_WithAnOverflowingDistance_KeepsTheSubnormalScale()
    {
        foreach (var scale in new[] { double.Epsilon, 3 * double.Epsilon })
        {
            // Here the tail is proportional to scale^0.01 to well beyond double precision. Rescale the
            // mpmath reference at scale 1e-3 from StudentT_WithATinyScale_DoesNotOverflow.
            var expected = 0.0003740822783612856 * Math.Pow(scale * 1000, 0.01);
            var right = new StudentTDistribution(0.01, -1e308, scale);
            var left = new StudentTDistribution(0.01, 1e308, scale);
            AssertRelative(expected, right.UpperProbability(1e308), 1e-13);
            AssertRelative(expected, left.CumulativeProbability(-1e308), 1e-13);
            AssertRelative(1e308, right.UpperQuantile(expected), 1e-12);

            // Differentiating the power law gives density = 0.01 times the tail over the distance.
            Assert.Equal(0.005 * expected / 1e308, right.Density(1e308), 2 * double.Epsilon);
            Assert.Equal(Math.Log(0.005 * expected) - Math.Log(1e308), right.LogDensity(1e308), 1e-11);
        }
    }

    [Fact]
    public void HalfNormal_OfASubnormalProbability_AndALargeScale_KeepsItsDigits()
    {
        // The density is flat near zero, so the quantile is the probability times the scale times √(π / 2).
        AssertRelative(6.19219458694747e-16, new HalfNormalDistribution(1e308).Quantile(double.Epsilon));
        AssertRelative(1.2533141373155003e-2, new HalfNormalDistribution(1e308).Quantile(1e-310), 1e-13);

        // With one degree of freedom it is the probability times the scale times π / 2.
        AssertRelative(7.760765016829784e-16, new HalfStudentTDistribution(1, 1e308).Quantile(double.Epsilon));
    }

    [Fact]
    public void HalfStudentT_WithATinyScale_HasOrderedQuantiles()
    {
        // These are subnormal, so they have fewer digits.
        var tiny = new HalfStudentTDistribution(1, 1e-310);

        foreach (var probability in new[] { 0.1, 0.25, 0.49, 0.5, 0.51, 0.75, 0.9, 0.999 })
        {
            // The tangent has few digits close to a quarter turn, so use the angle that is left.
            var expected = probability < 0.5
                ? 1e-310 * Math.Tan(0.5 * Math.PI * probability)
                : 1e-310 / Math.Tan(0.5 * Math.PI * (1.0 - probability));
            Assert.Equal(expected, tiny.Quantile(probability), 1e-14 * expected + 1e-323);
        }

        var (lower, upper) = tiny.GetInterval(0.5);
        Assert.Equal(4.142135623731e-311, lower, 1e-322);
        Assert.Equal(2.4142135623731e-310, upper, 1e-322);
    }

    [Fact]
    public void StudentT_WhoseQuantileForAScaleOfOneOverflows_IsFinite()
    {
        // The references are mpmath's. A scale of one would put this quantile at 2.46e308.
        const double Quantile = 2.4645879480553887e306;
        var narrow = new StudentTDistribution(0.01, 0, 0.01);

        AssertRelative(Quantile, narrow.UpperQuantile(0.0004), 1e-12);
        AssertRelative(-Quantile, narrow.Quantile(0.0004), 1e-12);
        AssertRelative(Quantile, new HalfStudentTDistribution(0.01, 0.01).UpperQuantile(0.0008), 1e-12);

        // 1 - 0.9992 is not exactly 0.0008, and with so few degrees of freedom the difference shows.
        var (lower, upper) = narrow.GetInterval(0.9992);
        Assert.Equal(-upper, lower);
        AssertRelative(2.464587948048341e306, upper, 1e-12);

        var fitted = StudentTDistribution.FromInterval(0.01, lower, upper, 0.9992);
        Assert.Equal(0.0, fitted.Location);
        AssertRelative(0.01, fitted.Scale, 1e-12);
    }

    [Fact]
    public void StudentT_WhoseDistanceOverflows_CanHaveAFiniteQuantile()
    {
        // The distance is 2.4645879480553887e308, from the same mpmath reference as the narrow case.
        var right = new StudentTDistribution(0.01, -1e308, 1);
        var left = new StudentTDistribution(0.01, 1e308, 1);
        AssertRelative(1.4645879480553887e308, right.UpperQuantile(0.0004), 1e-12);
        AssertRelative(-1.4645879480553887e308, left.Quantile(0.0004), 1e-12);
        AssertRelative(1.464587948048341e308, right.GetInterval(0.9992).Upper, 1e-12);
        AssertRelative(-1.464587948048341e308, left.GetInterval(0.9992).Lower, 1e-12);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public void Scales_ThatAreNotPositive_Throw(double scale)
    {
        Assert.Equal("scale", GetParameter(() => new HalfNormalDistribution(scale)));
        Assert.Equal("scale", GetParameter(() => new HalfStudentTDistribution(3, scale)));
        Assert.Equal("scale", GetParameter(() => new StudentTDistribution(3, 0, scale)));
    }

    [Theory]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.NaN)]
    public void Locations_ThatAreNotFinite_Throw(double location)
    {
        Assert.Equal("location", GetParameter(() => new StudentTDistribution(3, location, 1)));
    }

    [Theory]
    [InlineData(0.0099)]
    [InlineData(1.1e15)]
    [InlineData(double.NaN)]
    public void DegreesOfFreedom_OutOfRange_Throw(double value)
    {
        Assert.Equal("degreesOfFreedom", GetParameter(() => new HalfStudentTDistribution(value, 1)));
        Assert.Equal("degreesOfFreedom", GetParameter(() => new StudentTDistribution(value, 0, 1)));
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
