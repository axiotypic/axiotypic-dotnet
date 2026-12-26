// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>Tests chosen end slopes, known slopes, Akima curves and step curves.</summary>
public sealed class InterpolationMethodTests
{
    // 2x³ - 3x² - 9x + 10 and its slope.
    private static double Cubic(double x) => (x - 1) * (x + 2) * (2 * x - 5);

    private static double CubicSlope(double x) => 6 * x * x - 6 * x - 9;

    [Fact]
    public void Factories_CheckTheirSamplesAndSlopes()
    {
        Assert.Throws<NumericsArgumentException>(() => Interpolation.Step([1], [2]));
        Assert.Throws<NumericsArgumentException>("x", () => Interpolation.Step([1, 1], [2, 3]));
        Assert.Throws<NumericsArgumentException>("y", () => Interpolation.Akima([1, 2], [2, double.NaN]));
        Assert.Throws<NumericsArgumentException>("x", () => Interpolation.CubicSpline([2, 1], [2, 3], 0, 0));
        Assert.Throws<NumericsArgumentException>("x", () => Interpolation.CubicHermite([2, 1], [2, 3], [0, 0]));
        Assert.Throws<NumericsArgumentException>("slopes", () => Interpolation.CubicHermite([1, 2], [2, 3], [0]));
        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.Throws<NumericsArgumentException>("startSlope", () =>
                Interpolation.CubicSpline([1, 2], [2, 3], value, 0));
            Assert.Throws<NumericsArgumentException>("endSlope", () =>
                Interpolation.CubicSpline([1, 2], [2, 3], 0, value));
            Assert.Throws<NumericsArgumentException>("slopes", () =>
                Interpolation.CubicHermite([1, 2], [2, 3], [0, value]));
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(7)]
    public void EndSlopesAndKnownSlopes_ReproduceACubic(int count)
    {
        double[] knots = [.. new[] { -4, -1.5, -1, 0, 1, 2, 5 }.Take(count)];
        double[] values = [.. knots.Select(Cubic)];
        double[] slopes = [.. knots.Select(CubicSlope)];
        foreach (var curve in new[]
        {
            Interpolation.CubicSpline(knots, values, slopes[0], slopes[^1]),
            Interpolation.CubicHermite(knots, values, slopes),
        })
        {
            for (var x = -6.0; x <= 6; x += 0.125)
            {
                Assert.Equal(Cubic(x), curve.Evaluate(x, Extrapolation.Extend), 1e-11);
                Assert.Equal(CubicSlope(x), curve.Derivative(x, 1, Extrapolation.Extend), 1e-11);
            }

            Assert.Equal(12 * knots[0] - 6, curve.Derivative(knots[0], 2), 1e-11);
            Assert.Equal(values, curve.Evaluate(knots));
        }
    }

    [Fact]
    public void EndSlopes_KeepBothDerivativesContinuous()
    {
        double[] x = [0, 0.5, 2, 3, 3.25, 6];
        var curve = Interpolation.CubicSpline(x, [3, -1, 2, 2, 7, 0], -4, 9);
        Assert.Equal(-4, curve.Derivative(0), 1e-14);
        Assert.Equal(9, curve.Derivative(6), 1e-13);
        foreach (var knot in x[1..^1])
        {
            Assert.Equal(curve.Derivative(Math.BitDecrement(knot)), curve.Derivative(knot), 1e-11);
            Assert.Equal(curve.Derivative(Math.BitDecrement(knot), 2), curve.Derivative(knot, 2), 1e-11);
        }
    }

    [Fact]
    public void KnownSlopes_AreNotLimitedToTheRangeOfTheSamples()
    {
        // The curve is t(1 - t).
        var curve = Interpolation.CubicHermite([0, 1], [0, 0], [1, -1]);
        Assert.Equal(0.25, curve.Evaluate(0.5));
        Assert.Equal(0.1875, curve.Evaluate(0.75));
        Assert.Equal(-0.5, curve.Derivative(0.75));
        Assert.Equal(-2, curve.Derivative(0.75, 2));
        Assert.Equal(1.0 / 6, curve.Integral(0, 1), 1e-16);
        // PCHIP replaces a slope against the samples by zero. A slope from the caller stays.
        var falling = Interpolation.CubicHermite([0, 1], [0, 1], [-2, 0]);
        Assert.Equal(-2, falling.Derivative(0));
        Assert.True(falling.Evaluate(0.1) < 0);
    }

    [Theory]
    [InlineData(300, 0)]
    [InlineData(-300, 0)]
    [InlineData(0, 900)]
    [InlineData(-900, 90)]
    [InlineData(900, 900)]
    public void PowersOfTwo_ScaleEachMethodExactly(int xExponent, int yExponent)
    {
        double[] x = [0, 1, 3, 4, 7, 8];
        double[] y = [1, 5, 2, 2, -3, 1];
        double[] slopes = [1, -2, 0.5, 3, 0, 1];
        var fitted = Curves(x, y, slopes, 0);
        var scaled = Curves([.. x.Select(v => Math.ScaleB(v, xExponent))],
            [.. y.Select(v => Math.ScaleB(v, yExponent))], slopes, yExponent - xExponent);
        for (var i = 0; i < fitted.Length; i++)
        {
            for (var point = 0.125; point < 8; point += 0.5)
            {
                Assert.Equal(Math.ScaleB(fitted[i].Evaluate(point), yExponent),
                    scaled[i].Evaluate(Math.ScaleB(point, xExponent)));
                Assert.Equal(Math.ScaleB(fitted[i].Derivative(point), yExponent - xExponent),
                    scaled[i].Derivative(Math.ScaleB(point, xExponent)));
            }

            Assert.Equal(fitted[i].Solve(1.75).Select(found => Math.ScaleB(found.Start, xExponent)),
                scaled[i].Solve(Math.ScaleB(1.75, yExponent)).Select(found => found.Start));
        }
    }

    [Fact]
    public void Slopes_TooSmallToScaleAreRejected()
    {
        Assert.Throws<ArithmeticException>(() => Interpolation.CubicHermite([0, 1], [0, 1e300], [1e-20, 1e300]));
        Assert.Throws<ArithmeticException>(() => Interpolation.CubicSpline([0, 1], [0, 1e300], 1e-20, 1e300));
    }

    [Theory]
    [InlineData(1e280)]
    [InlineData(1e300)]
    public void SteepSlopes_GiveEveryValueThatFits(double slope)
    {
        // The rise from zero to one is too small to see, so the curve is slope * x * (1 - x / 1e10)^2.
        foreach (var curve in new[]
        {
            Interpolation.CubicHermite([0, 1e10], [0, 1], [slope, 0]),
            Interpolation.CubicSpline([0, 1e10], [0, 1], slope, 0),
        })
        {
            foreach (var x in new[] { 1e-200, 1, 1e5, 5e9, 1e10 - 1 })
            {
                var remaining = (1e10 - x) / 1e10;
                var expected = slope * (x * remaining * remaining);
                Assert.Equal(expected, curve.Evaluate(x), 1e-14 * Math.Min(expected, double.MaxValue));
            }
        }
    }

    [Fact]
    public void EndSlopes_KeepTheirDigitsBesideASteepSecant()
    {
        // The curve is 3x + (3e16 - 9)x² - (2e16 - 6)x³, and 3(x - 1) + 1e16 is its tangent at the end.
        foreach (var curve in new[]
        {
            Interpolation.CubicSpline([0, 1], [0, 1e16], 3, 3),
            Interpolation.CubicHermite([0, 1], [0, 1e16], [3, 3]),
        })
        {
            Assert.Equal([3, 3], curve.Derivative([0, 1]));
            Assert.Equal(-3, curve.Evaluate(-1, Extrapolation.Tangent));
            Assert.Equal(3, curve.Derivative(-1, 1, Extrapolation.Tangent));
            Assert.Equal(-1.5, curve.Integral(-1, 0, Extrapolation.Tangent));
            Assert.Equal(-3e-20, curve.Evaluate(-1e-20, Extrapolation.Tangent), 1e-35);
            Assert.Equal(3.0003e-20, curve.Evaluate(1e-20), 1e-35);
            Assert.Equal(1.5001e-40, curve.Integral(0, 1e-20), 1e-55);
        }
    }

    [Fact]
    public void Akima_KeepsASlopeBesideAMuchSteeperOne()
    {
        // The slopes on the right are all one, so they decide the slope at zero.
        double[] x = [-1, 0, 1, 2];
        double[] y = [1e20, 0, 1, 2];
        var curve = Interpolation.Akima(x, y);
        Assert.Equal(1, curve.Derivative(0));
        Assert.Equal(0.5, curve.Evaluate(0.5));
        var mirrored = Interpolation.Akima([.. x.Reverse().Select(v => -v)], [.. y.Reverse()]);
        Assert.Equal(-1, mirrored.Derivative(0));
        Assert.Equal(0.5, mirrored.Evaluate(-0.5));
    }

    [Fact]
    public void InfiniteQueries_HaveAValueOnlyWithClamp()
    {
        foreach (var curve in Curves([0, 1, 3], [4, 9, 4], [1, 2, 3], 0))
        {
            foreach (var extrapolation in Enum.GetValues<Extrapolation>())
            {
                var expected = extrapolation == Extrapolation.Clamp ? 4 : double.NaN;
                Assert.Equal(expected, curve.Evaluate(double.PositiveInfinity, extrapolation));
                Assert.Equal(expected, curve.Evaluate(double.NegativeInfinity, extrapolation));
            }
        }
    }

    [Fact]
    public void Akima_BendsOnlyTheIntervalsBesideAnOutlier()
    {
        var curve = Interpolation.Akima([0, 1, 2, 3, 4, 5, 6], [0, 0, 0, 1, 0, 0, 0]);
        for (var x = 0.0; x <= 6; x += 0.0625)
        {
            // Its slope is zero at each knot.
            var t = Math.Max(0, 1 - Math.Abs(x - 3));
            Assert.Equal(t * t * (3 - 2 * t), curve.Evaluate(x), 1e-15);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0.1)]
    [InlineData(1e-5)]
    [InlineData(1e200)]
    public void Akima_TakesTheMeanSlopeBetweenTwoLines(double unit)
    {
        // Rounding makes the slopes on each side differ a little, and must not decide the slope at the corner.
        double[] x = [.. new[] { -1.6, -1.1, -0.4, 0, 0.3, 0.9, 1.5 }.Select(v => v * unit)];
        var curve = Interpolation.Akima(x, [.. x.Select(v => 3 * Math.Abs(v) + v)]);
        Assert.Equal(1, curve.Derivative(0), 1e-14);
        // At the middle, a cubic is the mean of its two values plus an eighth of the difference between its slopes.
        Assert.Equal(0.6 - 0.3 * 3 / 8, curve.Evaluate(0.15 * unit) / unit, 1e-15);
        Assert.Equal(-2, curve.Derivative(-0.7 * unit), 1e-14);
        Assert.Equal(4, curve.Derivative(0.6 * unit), 1e-14);
    }

    [Fact]
    public void Akima_DoesNotDependOnDistantSamples()
    {
        double[] x = [0, 1, 2.5, 3, 4, 5, 6.5, 7, 8, 9];
        double[] y = [0, 1, 1, 2, 2.5, 2.5, 3, 5, 5, 4];
        var curve = Interpolation.Akima(x, y);
        y[0] = 1e12;
        var changed = Interpolation.Akima(x, y);
        Assert.NotEqual(curve.Evaluate(2.75), changed.Evaluate(2.75));
        for (var point = 3.0; point <= 9; point += 0.125)
        {
            Assert.Equal(curve.Evaluate(point), changed.Evaluate(point));
        }
    }

    [Fact]
    public void Step_HoldsEachValueUntilTheNextKnot()
    {
        var curve = Interpolation.Step([0, 1, 3, 4], [5, -2, 7, 1]);
        Assert.Equal([5, 5, -2, -2, 7, 7, 1],
            curve.Evaluate([0, Math.BitDecrement(1), 1, 2.75, 3, 3.5, 4]));
        Assert.Equal(double.NaN, curve.Evaluate(4.5));
        foreach (var extrapolation in new[] { Extrapolation.Clamp, Extrapolation.Extend, Extrapolation.Tangent })
        {
            Assert.Equal([5, 1], curve.Evaluate([-9, 1e300], extrapolation));
            Assert.Equal(15 + 8 + 3, curve.Integral(-3, 7, extrapolation));
        }

        Assert.All(curve.Derivative([0, 0.5, 1, 4]), slope => Assert.Equal(0, slope));
        Assert.Equal(double.NaN, curve.Derivative(5));
        Assert.Equal(0, curve.Derivative(5, 2, Extrapolation.Extend));
        Assert.Equal(5 - 4 + 7, curve.Integral(0, 4));
        Assert.Equal(-1 + 3.5, curve.Integral(2.5, 3.5));
        Assert.Equal(-2.5, curve.Integral(3.5, 2.5));
        // The values keep their size, and only the area overflows.
        var tall = Interpolation.Step([0, 1, 2], [1.5e308, -1.5e308, 0]);
        Assert.Equal(1.5e308, tall.Evaluate(0.5));
        Assert.Equal(0, tall.Integral(0, 2));
    }

    [Fact]
    public void TwoPoints_GiveALineUnlessTheSlopesAreChosen()
    {
        Assert.Equal(1.5, Interpolation.Akima([0, 2], [1, 3]).Evaluate(0.5));
        // 3t² - 2t³
        Assert.Equal(0.15625, Interpolation.CubicSpline([0, 1], [0, 1], 0, 0).Evaluate(0.25));
        Assert.Equal(0.15625, Interpolation.CubicHermite([0, 1], [0, 1], [0, 0]).Evaluate(0.25));
    }

    private static Interpolation[] Curves(double[] x, double[] y, double[] slopes, int exponent) =>
    [
        Interpolation.CubicSpline(x, y, Math.ScaleB(slopes[0], exponent), Math.ScaleB(slopes[^1], exponent)),
        Interpolation.CubicSpline(x, y, SplineBoundaryCondition.Periodic),
        Interpolation.CubicHermite(x, y, [.. slopes.Select(slope => Math.ScaleB(slope, exponent))]),
        Interpolation.Akima(x, y),
        Interpolation.Step(x, y),
    ];
}
