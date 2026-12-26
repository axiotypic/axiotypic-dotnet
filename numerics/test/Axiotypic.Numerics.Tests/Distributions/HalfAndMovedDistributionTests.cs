// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Distributions;

/// <summary>Checks the half-normal, the half-t and the t distribution with a location and a scale.</summary>
public sealed class HalfAndMovedDistributionTests
{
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
