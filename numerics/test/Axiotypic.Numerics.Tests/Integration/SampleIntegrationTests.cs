// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

public sealed class SampleIntegrationTests
{
    [Fact]
    public void CumulativeWritersUseDestinationNamesWithoutChangingCoordinates()
    {
        double[] y = [1, 2, 3];
        double[] trapezoidCoordinates = [0, 0, 0];
        double[] simpsonCoordinates = [2, 1, 0];
        var trapezoids = new double[y.Length];
        var parabolas = new double[y.Length];

        Integrate.WriteCumulativeTrapezoid(y, trapezoids);
        Integrate.WriteCumulativeSimpson(y, destination: parabolas, dx: 1);

        Assert.Equal([0, 1.5, 4], trapezoids);
        Assert.Equal(Integrate.CumulativeSimpson(y), parabolas);
        _ = Integrate.CumulativeTrapezoid(y, trapezoidCoordinates);
        _ = Integrate.CumulativeSimpson(y, simpsonCoordinates);
        Assert.Equal([0, 0, 0], trapezoidCoordinates);
        Assert.Equal([2, 1, 0], simpsonCoordinates);
    }

    [Fact]
    public void CumulativeWritersMatchAllocatingMethodsOnDifferentGrids()
    {
        double[] y = [0, 1, 4, 9];
        double[] irregular = [0, 0.5, 2, 5];
        double[] decreasing = [5, 2, 0.5, 0];
        var trapezoids = new double[y.Length + 1];
        var parabolas = new double[y.Length + 1];
        trapezoids[^1] = 1234;
        parabolas[^1] = 5678;

        Integrate.WriteCumulativeTrapezoid(y, trapezoids, 2);
        Integrate.WriteCumulativeSimpson(y, parabolas, 2);
        Assert.Equal(Integrate.CumulativeTrapezoid(y, 2), trapezoids.AsSpan(0, y.Length));
        Assert.Equal(Integrate.CumulativeSimpson(y, 2), parabolas.AsSpan(0, y.Length));
        Assert.Equal(1234, trapezoids[^1]);
        Assert.Equal(5678, parabolas[^1]);

        Integrate.WriteCumulativeTrapezoid(y, irregular, trapezoids);
        Integrate.WriteCumulativeSimpson(y, irregular, parabolas);
        Assert.Equal(Integrate.CumulativeTrapezoid(y, irregular), trapezoids.AsSpan(0, y.Length));
        Assert.Equal(Integrate.CumulativeSimpson(y, irregular), parabolas.AsSpan(0, y.Length));

        Integrate.WriteCumulativeTrapezoid(y, x: decreasing, destination: trapezoids);
        Integrate.WriteCumulativeSimpson(y, x: decreasing, destination: parabolas);
        Assert.Equal(Integrate.CumulativeTrapezoid(y, decreasing), trapezoids.AsSpan(0, y.Length));
        Assert.Equal(Integrate.CumulativeSimpson(y, decreasing), parabolas.AsSpan(0, y.Length));
    }

    [Fact]
    public void CumulativeWritersKeepCoordinateRulesDistinct()
    {
        double[] y = [1, 2, 3, 4];
        double[] repeated = [0, 0, 2, 2];
        var destination = new double[y.Length];
        var before = repeated.ToArray();

        Integrate.WriteCumulativeTrapezoid(y, repeated, destination);
        Assert.Equal(Integrate.CumulativeTrapezoid(y, repeated), destination);
        Assert.Throws<ArgumentException>(() =>
            Integrate.WriteCumulativeSimpson(y, repeated, destination));
        Assert.Equal(before, repeated);
        Assert.Equal(Integrate.CumulativeTrapezoid(y, repeated), destination);
    }

    [Fact]
    public void TrapezoidsAreExactForStraightLinesOnIrregularGrids()
    {
        double[] x = [-2, -1.5, 0, 1, 3.5, 5];
        var y = x.Select(t => 2 * t + 3).ToArray();
        var integrals = Integrate.CumulativeTrapezoid(y, x);
        for (var i = 0; i < x.Length; i++)
        {
            Assert.Equal(x[i] * x[i] + 3 * x[i] + 2, integrals[i]);
        }

        Assert.Equal(42, Integrate.Trapezoid(y, x));
        Array.Reverse(x);
        Array.Reverse(y);
        Assert.Equal(-42, Integrate.Trapezoid(y, x));
    }

    [Fact]
    public void TrapezoidsFollowThePathIncludingVerticalSegments()
    {
        double[] x = [0, 0, 2, 2, 0];
        double[] y = [0, 3, 3, 0, 0];
        Assert.Equal(6, Integrate.Trapezoid(y, x));
        Assert.Equal([0, 0, 6, 6, 6], Integrate.CumulativeTrapezoid(y, x));
        Assert.Equal(0, Integrate.Trapezoid(y, 0));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void SimpsonIntegratesIrregularQuadraticsInEitherDirection(int sign)
    {
        double[] x = [0, 0.125, 0.5, 1.25, 2, 3.75];
        var y = x.Select(t => t * t).ToArray();
        if (sign < 0)
        {
            Array.Reverse(x);
            Array.Reverse(y);
        }

        var integrals = Integrate.CumulativeSimpson(y, x);
        for (var i = 0; i < x.Length; i++)
        {
            Assert.Equal((Math.Pow(x[i], 3) - Math.Pow(x[0], 3)) / 3, integrals[i], 5e-15);
        }

        Assert.Equal(integrals[^1], Integrate.Simpson(y, x));
    }

    [Fact]
    public void SimpsonUsesTheAdjacentParabolaForPartialIntervals()
    {
        Assert.Equal(0.5, Integrate.Simpson([0, 1]));
        Assert.Equal(1.0 / 3, Integrate.CumulativeSimpson([0, 1, 4])[1], 1e-15);
        Assert.Equal(4, Integrate.Simpson([0, 1, 8]), 1e-15);
        Assert.Equal(-4, Integrate.Simpson([0, 1, 8], -1), 1e-15);
        Assert.Equal(0, Integrate.Simpson([1]));
        Assert.Equal([0], Integrate.CumulativeTrapezoid([1]));
    }

    [Fact]
    public void MissingValuesPropagateToEveryEstimateThatUsesThem()
    {
        double[] y = [1, 2, 3, 4, double.NaN, 6, 7];
        Assert.True(double.IsNaN(Integrate.Simpson(y)));
        Assert.True(double.IsNaN(Integrate.Trapezoid(y)));
        var simpson = Integrate.CumulativeSimpson(y);
        var trapezoid = Integrate.CumulativeTrapezoid(y);
        Assert.Equal(4, simpson[2], 1e-15);
        Assert.Equal(7.5, trapezoid[3]);
        Assert.All(simpson[3..], value => Assert.True(double.IsNaN(value)));
        Assert.All(trapezoid[4..], value => Assert.True(double.IsNaN(value)));
    }

    [Fact]
    public void CompensatedAccumulationPreservesSmallAreasBetweenLargeOppositeOnes()
    {
        double[] y = [1e20, 1e20, 1, 1, -1e20, -1e20];
        double[] x = [0, 1, 1, 2, 2, 3];
        Assert.Equal(1, Integrate.Trapezoid(y, x));
        Assert.Equal(1, Integrate.CumulativeTrapezoid(y, x)[^1]);
    }

    [Fact]
    public void PartialSimpsonIntervalsUseTheCorrectionWithoutChangingIt()
    {
        // With zero endpoints and spacing 3, each panel contributes four times its middle value.
        // The first half of the third panel cancels the first panel, as do the last two panels together.
        var large = Math.ScaleB(3, 60);
        double[] y = [0, -large, 0, 0.25, 0, 2 * large, 0, -large, 0];
        double[] x = [0, 3, 6, 9, 12, 15, 18, 21, 24];
        var areas = Integrate.CumulativeSimpson(y, x);
        Assert.Equal(1, areas[5]);
        Assert.Equal(1, areas[^1]);
        Assert.Equal(areas, Integrate.CumulativeSimpson(y, 3));
        Assert.Equal(areas[^1], Integrate.Simpson(y, x));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void SimpsonPropagatesNaNInEverySamplePosition(int position)
    {
        double[] y = [double.MaxValue, -0.0, double.MaxValue];
        y[position] = double.NaN;
        var areas = Integrate.CumulativeSimpson(y);
        Assert.True(double.IsNaN(areas[1]));
        Assert.True(double.IsNaN(areas[2]));
    }

    [Fact]
    public void AnInfiniteSimpsonAreaStaysInfiniteWhenAddingFiniteAreas()
    {
        var areas = Integrate.CumulativeSimpson([1, double.PositiveInfinity, 1, 1, 1]);
        Assert.All(areas[1..], value => Assert.Equal(double.PositiveInfinity, value));
    }

    [Fact]
    public void ShortIntervalsCanOffsetLargeSampleValues()
    {
        double[] y = [1e308, -1e308, 1e308];
        Assert.Equal(0, Integrate.Trapezoid(y, 1e-308));
        var result = Integrate.CumulativeSimpson(y, 1e-308);
        Assert.Equal(-1.0 / 3, result[1], 1e-15);
        Assert.Equal(-2.0 / 3, result[2], 1e-15);
        Assert.Equal(2, Integrate.Trapezoid([1e-308, 1e-308], [-1e308, 1e308]), 1e-15);
    }

    [Fact]
    public void SimpsonPreservesTinySamplesWhenTheLargeTermsCancel()
    {
        var tiny = Math.ScaleB(1, -400);
        double[] y = [double.MaxValue, tiny, -double.MaxValue];
        Assert.Equal(4 * tiny, Integrate.Simpson(y, 3));
        Assert.Equal(-4 * tiny, Integrate.CumulativeSimpson(y, [6, 3, 0])[^1]);
        Assert.Equal(4 * double.Epsilon, Integrate.Simpson([1, double.Epsilon, -1], 3));

        // The first interval has weights (5, 8, -1) / 12.
        Assert.Equal(5 * tiny / 12, Integrate.CumulativeSimpson([tiny, double.MaxValue / 8, double.MaxValue])[1]);

        // At spacings 1 and 2 the first sample has zero weight in the full integral.
        Assert.Equal(2 * double.Epsilon, Integrate.Simpson([double.MaxValue, double.Epsilon, 0], [0, 1, 3]));
    }

    [Fact]
    public void SimpsonKeepsEitherEndpointWhenTheOtherCancelsTheMiddle()
    {
        // At spacing 3 the weights are 1, 4 and 1.
        const double small = 1e-20;
        Assert.Equal(small, Integrate.Simpson([small, 1, -4], 3));
        Assert.Equal(-small, Integrate.CumulativeSimpson([-4, 1, small], [6, 3, 0])[^1]);
    }

    [Fact]
    public void SimpsonKeepsTheSmallTermOnAnIrregularGrid()
    {
        // The weights at 0, 1 and 4 are -2/3, 32/9 and 10/9.
        Assert.Equal(-2e-20, Integrate.Simpson([3e-20, 5, -16], [0, 1, 4]), 1e-35);
    }

    [Fact]
    public void APartialSimpsonIntervalKeepsTheSmallTerm()
    {
        // At spacing 12 the first interval has weights 5, 8 and -1.
        Assert.Equal(5e-20, Integrate.CumulativeSimpson([1e-20, 1, 8], 12)[1], 1e-35);
    }

    [Fact]
    public void SimpsonDistinguishesIntervalsThatRoundToTheSameWidth()
    {
        var scale = Math.ScaleB(1, 60);
        var t = 1 / scale;
        // The parabola is scale * x + (x² - 1) / (1 - t²). The t² term is too small to affect rounding.
        double[] y = [-scale, 0, scale];
        Assert.Equal(-4.0 / 3, Integrate.Simpson(y, [-1, t, 1]));
        Assert.Equal(-4.0 / 3, Integrate.CumulativeSimpson(y, [-1, t, 1])[^1]);
        Assert.Equal(4.0 / 3, Integrate.Simpson([scale, 0, -scale], [1, t, -1]));
    }

    [Fact]
    public void PartialSimpsonAreasKeepTheDisplacementOfTheMiddlePoint()
    {
        var scale = Math.ScaleB(1, 60);
        var t = 1 / scale;
        // Integrating the quadratic from -1 to t gives -(1 + t) * (10 + 4t) / (6 * (1 - t)).
        var areas = Integrate.CumulativeSimpson([0, scale, 8 * scale], [-1, t, 1]);
        Assert.Equal(-5.0 / 3, areas[1]);

        // The first two intervals contribute 5 and the last contributes -7/3, up to terms of order t.
        double[] y = [0, 0, 5 * scale, -8 * scale];
        double[] x = [-3, -1, t, 1];
        Assert.Equal(8.0 / 3, Integrate.Simpson(y, x), 1e-15);
        Assert.Equal(8.0 / 3, Integrate.CumulativeSimpson(y, x)[^1], 1e-15);
    }

    [Fact]
    public void SimpsonNeedsNoExtraStorageForSymmetricZeroCrossings()
    {
        double[] wave = [1, 0, -1, 0, 1];
        double[] x = [0, 1, 2, 3, 4];
        var areas = new double[wave.Length];
        Assert.Equal(0, Integrate.Simpson(wave));
        Integrate.CumulativeSimpson(wave, x, areas);
        var before = AllocationCounter.Start();
        var area = Integrate.Simpson(wave);
        Integrate.CumulativeSimpson(wave, x, areas);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, area);
        Assert.Equal([0, 0.5, 0, -0.5, 0], areas);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void SimpsonUsesTheFullWidthOfTwoSubnormalIntervals()
    {
        double[] x = [0, double.Epsilon, 3 * double.Epsilon];
        double[] y = [1e308, 1e308, 1e308];
        Assert.Equal(x[^1] * y[0], Integrate.Simpson(y, x), 1e-29);
        Assert.Equal(x[^1] * y[0], Integrate.CumulativeSimpson(y, x)[^1], 1e-29);
    }

    [Fact]
    public void IrregularSimpsonPreservesConstantsAcrossExtremeSpacings()
    {
        double[] x = [-1e308, 9e307, 1e308];
        var integrals = Integrate.CumulativeSimpson([1e-308, 1e-308, 1e-308], x);
        Assert.Equal(1.9, integrals[1], 1e-15);
        Assert.Equal(2, integrals[2], 1e-15);
        Assert.Equal(1, Integrate.Simpson([1, 1, 1], [0, double.Epsilon, 1]));
        Assert.Equal(0.5, Integrate.Simpson([0, double.Epsilon, 1], [0, double.Epsilon, 1]), 1e-15);
    }

    [Theory]
    [InlineData(-32, 0)]
    [InlineData(-64, 24)]
    public void ShortWidthsCanOffsetOverflowingSimpsonWeights(int widthExponent, int sampleExponent)
    {
        var width = Math.ScaleB(1, widthExponent);
        var sample = Math.ScaleB(1, sampleExponent);
        // The parabola is sample * (1 - x / epsilon) * (1 - x / width).
        // Its integral is sample * (width / 2 - width² / (6 * epsilon)).
        // The first term and the area below epsilon are too small to affect rounding.
        var area = -Math.ScaleB(1.0 / 6, sampleExponent + 2 * widthExponent + 1074);
        Assert.Equal(area, Integrate.Simpson([sample, 0, 0], [0, double.Epsilon, width]));
        var backward = Integrate.CumulativeSimpson([0, 0, sample], [width, double.Epsilon, 0]);
        Assert.Equal(-area, backward[1]);
        Assert.Equal(-area, backward[2]);
        Assert.Equal(area, Integrate.Simpson([sample, sample, 0, 0], [-double.Epsilon, 0, double.Epsilon, width]));
    }

    [Fact]
    public void ASmallSimpsonCorrectionSurvivesAnOverflowingSpacingRatio()
    {
        var sample = Math.ScaleB(1, 992);
        var width = Math.ScaleB(1, -30);
        var end = Math.ScaleB(1, 1000);
        var result = Integrate.CumulativeSimpson([-sample, sample, 0], [0, width, end]);
        // The first trapezoid cancels. The quadratic correction rounds to sample * width² / (3 * end).
        Assert.Equal(Math.ScaleB(1.0 / 3, -68), result[1]);
    }

    [Fact]
    public void InvalidGridsAndOverlappingDestinationsFailBeforeWriting()
    {
        double[] y = [1, 2, 3];
        double[] buffer = [4, 5, 6];
        Assert.Throws<ArgumentException>(() => Integrate.Trapezoid([]));
        Assert.Throws<ArgumentException>(() => Integrate.Simpson([]));
        Assert.Throws<ArgumentException>(() => Integrate.Trapezoid(y, [1, 2]));
        Assert.Throws<ArgumentException>(() => Integrate.Simpson(y, [0, 1, 1]));
        Assert.Throws<ArgumentException>(() => Integrate.Simpson(y, [1, 3, 2]));
        Assert.Throws<ArgumentException>(() => Integrate.Trapezoid(y, [0, double.NaN, 1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Integrate.Trapezoid(y, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => Integrate.Simpson(y, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Integrate.Simpson(y, double.PositiveInfinity));
        Assert.Throws<ArgumentException>(() => Integrate.CumulativeSimpson(y, [0, 1, 1], buffer));
        Assert.Throws<ArgumentException>(() => Integrate.CumulativeTrapezoid(y, 1, buffer.AsSpan(1)));
        Assert.Throws<ArgumentException>(() => Integrate.CumulativeTrapezoid(y, buffer, buffer));
        Assert.Throws<ArgumentException>(() => Integrate.CumulativeSimpson(y, 1, y));
        Assert.Throws<ArgumentException>(() => Integrate.WriteCumulativeTrapezoid(y, buffer.AsSpan(1)));
        Assert.Throws<ArgumentException>(() => Integrate.WriteCumulativeSimpson(y, buffer, y));
        Assert.Throws<ArgumentException>(() => Integrate.WriteCumulativeTrapezoid(y, destination: y));
        Assert.Throws<ArgumentException>(() => Integrate.WriteCumulativeSimpson(y, y, y));
        Assert.Equal([1, 2, 3], y);
        Assert.Equal([4, 5, 6], buffer);
    }
}
