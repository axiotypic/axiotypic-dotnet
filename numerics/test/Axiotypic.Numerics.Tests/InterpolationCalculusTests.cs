// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Integration;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

public sealed class InterpolationCalculusTests
{
    [Fact]
    public void StartAndEnd_AreTheOuterKnots()
    {
        // Fitting scales these axes, which must not show.
        foreach (var scale in new[] { 1, 1e300, 1e-300 })
        {
            double[] x = [-2 * scale, 0, 3 * scale];
            foreach (var curve in Curves(x, [1, 2, 0]))
            {
                Assert.Equal(-2 * scale, curve.Start);
                Assert.Equal(3 * scale, curve.End);
            }
        }
    }

    [Fact]
    public void NotAKnot_ReproducesTheDerivativesAndIntegralOfACubic()
    {
        // 2x³ - 3x² - 9x + 10
        double[] knots = [-4, -1.5, -1, 0, 1, 2, 5];
        var curve = Interpolation.CubicSpline(knots, knots.Select(x => (x - 1) * (x + 2) * (2 * x - 5)).ToArray());
        for (var i = -40; i <= 48; i++)
        {
            var x = i / 8.0;
            Assert.Equal(6 * x * x - 6 * x - 9, curve.Derivative(x, 1, Extrapolation.Extend), 1e-11);
            Assert.Equal(12 * x - 6, curve.Derivative(x, 2, Extrapolation.Extend), 1e-11);
            Assert.Equal(12, curve.Derivative(x, 3, Extrapolation.Extend), 1e-11);
            Assert.Equal(0, curve.Derivative(x, 4, Extrapolation.Extend));
            for (var j = -40; j <= 48; j += 11)
            {
                var lower = j / 8.0;
                Assert.Equal(Antiderivative(x) - Antiderivative(lower),
                    curve.Integral(lower, x, Extrapolation.Extend), 1e-10);
            }
        }

        static double Antiderivative(double x) => x * (10 + x * (-4.5 + x * (-1 + x / 2)));
    }

    [Fact]
    public void Pchip_HasTheDerivativesAndIntegralOfItsHermiteCubic()
    {
        // The end slope is 3/2 and the plateau has slope zero, so the first interval is (3x - x³) / 2.
        var curve = Interpolation.Pchip([0, 1, 2], [0, 1, 1]);
        foreach (var x in new[] { 0, 0.125, 0.5, 0.75, 0.9375 })
        {
            Assert.Equal(1.5 * (1 - x * x), curve.Derivative(x), 1e-15);
            Assert.Equal(-3 * x, curve.Derivative(x, 2), 1e-14);
            Assert.Equal(-3, curve.Derivative(x, 3), 1e-14);
            Assert.Equal(x * x * (0.75 - x * x / 8), curve.Integral(0, x), 1e-15);
        }

        Assert.Equal(0.625, curve.Integral(0, 1), 1e-15);
        Assert.Equal(1.625, curve.Integral(0, 2), 1e-15);
        Assert.Equal(0.75, curve.Integral(1.125, 1.875), 1e-15);
        Assert.Equal([0.0, 0, 0], curve.Derivative([1, 1.5, 2]));
    }

    [Fact]
    public void Derivative_AtAJumpBelongsToTheIntervalOnTheRight()
    {
        var line = Interpolation.Linear([0, 1, 3], [0, 2, 0]);
        Assert.Equal([2.0, 2, -1, -1, -1], line.Derivative([0, 0.5, 1, 2, 3]));
        Assert.Equal([0.0, 0, 0], line.Derivative([0, 1, 3], order: 2));

        // The second derivative of this curve is -3x and then zero.
        var pchip = Interpolation.Pchip([0, 1, 2], [0, 1, 1]);
        Assert.Equal(-3, pchip.Derivative(Math.BitDecrement(1), 2), 1e-14);
        Assert.Equal(0, pchip.Derivative(1, 2));
        Assert.Equal(-3, pchip.Derivative(Math.BitDecrement(1), 3), 1e-14);
        Assert.Equal(0, pchip.Derivative(1, 3));
    }

    [Fact]
    public void Derivative_JustLeftOfAKnotKeepsItsIntervalWhenScalingDown()
    {
        // Scaled down, the query rounds to the knot at zero.
        var curve = Interpolation.Pchip([-1e300, 0, 1e300], [0, 1e300, 1e300]);
        Assert.Equal(-3e-300, curve.Derivative(-1e-40, 2), 1e-314);
        Assert.Equal(0, curve.Derivative(0, 2));
    }

    [Fact]
    public void Derivative_FollowsTheExtrapolationPolicy()
    {
        var curve = Interpolation.CubicSpline([0, 1, 2], [0, 1, 4]);
        double[] outside = [-1, 3];
        Assert.All(curve.Derivative(outside), value => Assert.True(double.IsNaN(value)));
        Assert.Equal([0.0, 0], curve.Derivative(outside, 1, Extrapolation.Clamp));
        Assert.Equal([-2.0, 6], curve.Derivative(outside, 1, Extrapolation.Extend));
        Assert.Equal([0.0, 4], curve.Derivative(outside, 1, Extrapolation.Tangent));
        Assert.Equal([2.0, 2], curve.Derivative(outside, 2, Extrapolation.Extend));
        Assert.Equal([0.0, 0], curve.Derivative(outside, 2, Extrapolation.Tangent));
        Assert.True(double.IsNaN(curve.Derivative(3, 4)));
        foreach (var policy in Enum.GetValues<Extrapolation>())
        {
            // At the ends themselves the policy does not matter.
            Assert.Equal([0.0, 4], curve.Derivative([0, 2], 1, policy));
            Assert.True(double.IsNaN(curve.Derivative(double.NaN, 1, policy)));
            Assert.Equal(policy == Extrapolation.Clamp ? 0 : double.NaN,
                curve.Derivative(double.PositiveInfinity, 1, policy));
        }
    }

    [Fact]
    public void Tangent_ContinuesInAStraightLine()
    {
        // By hand, the second derivatives at the middle knots are -4.4 and 5.6. The end slopes are 26/15 and 44/15.
        var curve = Interpolation.CubicSpline([0, 1, 2, 3], [0, 1, 0, 2], SplineBoundaryCondition.Natural);
        double[] points = [-3, 0, 1.5, 3, 13];
        var actual = curve.Evaluate(points, Extrapolation.Tangent);
        Assert.Equal(-5.2, actual[0], 1e-14);
        Assert.Equal(0, actual[1]);
        Assert.Equal(curve.Evaluate(1.5), actual[2]);
        Assert.Equal(2, actual[3]);
        Assert.Equal(94 / 3.0, actual[4], 1e-13);
        Assert.Equal(-902, curve.Evaluate(13, Extrapolation.Extend), 1e-11);
        foreach (var query in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.True(double.IsNaN(curve.Evaluate(query, Extrapolation.Tangent)));
        }
    }

    [Fact]
    public void Tangent_RetainsALineBeyondTheRangeOfTheIntervalFraction()
    {
        // A parabola through (±h, h²) has slope 2h at h. A distant query is over 2^1000 intervals away.
        var h = Math.ScaleB(1, -500);
        var curve = Interpolation.CubicSpline([-h, 0, h], [h * h, 0, h * h]);
        Assert.Equal(Math.ScaleB(1, 501), curve.Evaluate(Math.ScaleB(1, 1000), Extrapolation.Tangent));
        Assert.Equal(Math.ScaleB(1, 501), curve.Evaluate(Math.ScaleB(-1, 1000), Extrapolation.Tangent));
        Assert.Equal(2 * h, curve.Derivative(Math.ScaleB(1, 1000), 1, Extrapolation.Tangent));

        // The fraction fits here, but not its product with the slope of the scaled values.
        var width = Math.ScaleB(1, -200);
        var steep = Interpolation.CubicSpline([0, width, 2 * width], [0, 0, Math.ScaleB(1, -900)]);
        Assert.Equal(Math.ScaleB(2.625, 123), steep.Evaluate(Math.ScaleB(1.75, 823), Extrapolation.Tangent));

        double[] knots = [0, 1e-100, 2e-100, 3e-100];
        double[] values = [0, 1e-200, 2e-200, 3e-200];
        foreach (var line in Curves(knots, values))
        {
            Assert.Equal(1e109, line.Evaluate(1e209, Extrapolation.Tangent), 1e94);
            Assert.Equal(1e-100, line.Derivative(1e209, 1, Extrapolation.Extend), 1e-115);
        }
    }

    [Theory]
    [InlineData(900, 0)]
    [InlineData(-900, 0)]
    [InlineData(300, -900)]
    [InlineData(-300, 900)]
    [InlineData(-1020, -1020)]
    public void PowersOfTwo_ScaleDerivativesAndIntegralsExactly(int xExponent, int yExponent)
    {
        double[] x = [-1.5, -1, 0, 0.25, 1, 1.75];
        double[] y = [0.25, -1, 1.5, 1.5, 1, -0.5];
        double[] points = [-1.5, -1.25, -1, -0.5, 0, 0.0625, 0.75, 1, 1.5, 1.75, -3, 4];
        var plain = Curves(x, y);
        var scaled = Curves(Scale(x, xExponent), Scale(y, yExponent));
        for (var i = 0; i < plain.Length; i++)
        {
            for (var order = 1; order <= 3; order++)
            {
                Assert.Equal(Scale(plain[i].Derivative(points, order, Extrapolation.Extend), yExponent - order * xExponent),
                    scaled[i].Derivative(Scale(points, xExponent), order, Extrapolation.Extend));
            }

            foreach (var point in points)
            {
                Assert.Equal(Math.ScaleB(plain[i].Integral(-1.25, point, Extrapolation.Extend), xExponent + yExponent),
                    scaled[i].Integral(Math.ScaleB(-1.25, xExponent), Math.ScaleB(point, xExponent), Extrapolation.Extend));
            }
        }

        static double[] Scale(double[] values, int exponent) => [.. values.Select(v => Math.ScaleB(v, exponent))];
    }

    [Fact]
    public void Derivative_AvoidsOverflowOfAnIntermediateValue()
    {
        var wide = Interpolation.Linear([double.MinValue, double.MaxValue], [double.MinValue, double.MaxValue]);
        Assert.Equal(1, wide.Derivative(0));
        Assert.Equal(0.5, Interpolation.Linear([-1e308, 1e308], [0, 1e308]).Derivative(5));

        // The third derivative of the scaled curve overflows. That of this curve is 6h³ / h³.
        var h = Math.ScaleB(1, -350);
        var v = h * h * h;
        var cubic = Interpolation.CubicSpline([0, h, 2 * h, 3 * h, 1], [0, v, 8 * v, 27 * v, 1]);
        Assert.Equal(6, cubic.Derivative(h, 3), 1e-10);
        Assert.Equal(6 * h, cubic.Derivative(h, 2), 1e-10 * h);
        Assert.Equal(3 * h * h, cubic.Derivative(h), 1e-10 * h * h);
    }

    [Fact]
    public void Pchip_IsCurvedBesideAPeakWhenItsSlopesAreTooSmallToScale()
    {
        // The slope is zero at the peak and at the trough after it, so the curve between them is 1 - t²(3 - 2t).
        // Scaling the values takes the mean slope of 2^-100 below the smallest double, where it looks like a flat line.
        var width = Math.ScaleB(1, 100);
        var curve = Interpolation.Pchip([0, width, 2 * width, 3 * width], [0, 1, 0, Math.ScaleB(1, 1000)]);
        Assert.Equal(0, curve.Derivative(width));
        Assert.Equal(-1.125 / width, curve.Derivative(1.25 * width));
        Assert.Equal(-1.5 / width, curve.Derivative(1.5 * width));
        Assert.Equal(0.84375, curve.Evaluate(1.25 * width));
        Assert.Equal(0.236328125 * width, curve.Integral(width, 1.25 * width));
        Assert.Equal(0.5 * width, curve.Integral(width, 2 * width));
    }

    [Fact]
    public void Pchip_UsesTheRightIntervalWhenScalingRoundsTheQueryToAKnot()
    {
        // With t = x / h the first interval is h(3t - t³) / 8. Scaled down, h is the smallest double.
        var h = Math.ScaleB(1, -51);
        var curve = Interpolation.Pchip([0, h, 2 * h, Math.ScaleB(1, 1023)], [0, h / 4, h / 4, h / 4]);
        Assert.Equal(0.228515625 * h, curve.Evaluate(0.75 * h));
        Assert.Equal(0.28125, curve.Derivative(0.5 * h));
        Assert.Equal(0.0955810546875 * h * h, curve.Integral(0, 0.75 * h));
    }

    [Fact]
    public void Tangent_FollowsTheSlopeThatDerivativeGives()
    {
        // The parabola 1 + x² is flat at zero. A slope that is only nearly zero would show at this distance.
        var flat = Interpolation.CubicSpline([0, 7, 14], [1, 50, 197]);
        Assert.Equal(0, flat.Derivative(0));
        Assert.Equal(1, flat.Evaluate(-1e16, Extrapolation.Tangent));
        Assert.Equal(1e16, flat.Integral(-1e16, 0, Extrapolation.Tangent));

        var uneven = Interpolation.CubicSpline([0.1, 0.3, 1.7, 1.9], [0.3, 0.7, -0.4, 0.9]);
        var pchip = Interpolation.Pchip([0.1, 0.3, 1.7, 1.9], [0.3, 0.7, -0.4, 0.9]);
        foreach (var curve in new[] { uneven, pchip })
        {
            var start = curve.Derivative(curve.Start);
            var end = curve.Derivative(curve.End);
            foreach (var distance in new[] { 0.25, 1e3, 1e12 })
            {
                var left = curve.Start - distance;
                var right = curve.End + distance;
                Close(0.3 + start * (left - curve.Start), curve.Evaluate(left, Extrapolation.Tangent));
                Close(0.9 + end * (right - curve.End), curve.Evaluate(right, Extrapolation.Tangent));
            }
        }

        static void Close(double expected, double actual) =>
            Assert.Equal(expected, actual, 1e-15 + 1e-15 * Math.Abs(expected));
    }

    [Theory]
    [InlineData(-600, 900)]
    [InlineData(-600, -900)]
    [InlineData(600, 900)]
    public void Tangent_KeepsItsDigitsAtExtremeScales(int widthExponent, int heightExponent)
    {
        // In units of the width and height the curve is 1 + t + 6t², so its tangent at zero is 1 + t.
        var width = Math.ScaleB(1, widthExponent);
        var height = Math.ScaleB(1, heightExponent);
        var curve = Interpolation.CubicSpline([0, width, 2 * width], [height, 8 * height, 27 * height]);
        Assert.Equal(-7 * height, curve.Evaluate(-8 * width, Extrapolation.Tangent));

        // At this distance only the slope matters. For the first two curves the fraction t is beyond the largest double.
        const int Far = 700;
        Assert.Equal(-Math.ScaleB(1, Far - widthExponent + heightExponent),
            curve.Evaluate(-Math.ScaleB(1, Far), Extrapolation.Tangent));
        const int Near = 500 - 700;
        Assert.Equal(height * (1 - Math.ScaleB(1, Near - widthExponent)),
            curve.Evaluate(-Math.ScaleB(1, Near), Extrapolation.Tangent));
    }

    [Fact]
    public void Derivative_KeepsItsDigitsCloseToAKnotAtZeroOnAWideAxis()
    {
        // In units of the width the curve is t² on both sides of zero. Scaled down, these queries lose digits or vanish.
        var width = Math.ScaleB(1, 664);
        var height = Math.ScaleB(1, 1000);
        var curve = Interpolation.Pchip([-width, 0, width], [height, 0, height]);
        foreach (var query in new[] { 1e-115, -1e-120, 1e-125, -1e-125 })
        {
            var expected = 2 * (height / width / width) * query;
            Assert.Equal(expected, curve.Derivative(query), 1e-15 * Math.Abs(expected));
        }
    }

    [Fact]
    public void Derivative_KeepsASlopeThatScalingTakesBelowTheNormalRange()
    {
        // One cubic, k x (x - h) (x - 2L), passes through these knots. Its slope is 2khL at zero and -2khL + kh² at h.
        const double Narrow = 1e-305;
        const double Wide = 1e5;
        var curve = Interpolation.CubicSpline([0, Narrow, Wide, 2 * Wide], [0, 0, 1e300, 0]);
        Assert.Equal(-2e-15, curve.Derivative(0), 1e-29);
        Assert.Equal(-1e-15, curve.Derivative(0.25 * Narrow), 1e-29);

        // The tangent at zero uses the same slope, and also when the curve is raised.
        Assert.Equal(2e85, curve.Evaluate(-1e100, Extrapolation.Tangent), 1e71);
        const double Base = 1.0 / (1 << 20);
        var raised = Interpolation.CubicSpline([0, Narrow, Wide, 2 * Wide], [Base, Base, 1e300, Base]);
        Assert.Equal(1e-15, raised.Integral(-1, 0, Extrapolation.Tangent) - Base, 1e-21);
    }

    [Fact]
    public void Derivative_RoundsOnceNearTheSmallestDouble()
    {
        // After the peak the curve is h(1 - t²(3 - 2t)), and its slope halfway down is 1.5 times the mean slope. Here
        // the mean is 0.4 times the smallest double, which rounds to zero on its own.
        var width = Math.ScaleB(1, 200);
        var peak = Interpolation.Pchip([0, width, 2 * width, 3 * width], [0, Math.ScaleB(0.4, -874), 0, 1]);
        Assert.Equal(-double.Epsilon, peak.Derivative(1.5 * width));

        // This curve is Ht² on both sides of zero, and the query is a tiny fraction t of the interval.
        var height = Math.ScaleB(1, 200);
        var curve = Interpolation.Pchip([-0.7, 0, 0.7], [height, 0, height]);
        var query = 12345 * double.Epsilon;
        var expected = 2 * height / 0.7 / 0.7 * query;
        Assert.Equal(expected, curve.Derivative(query), 1e-15 * expected);
        Assert.Equal(-expected, curve.Derivative(-query), 1e-15 * expected);
    }

    [Fact]
    public void Pchip_NeverHasASlopeAgainstTheSamples()
    {
        var rng = new Pcg64Dxsm(948);
        for (var repeat = 0; repeat < 300; repeat++)
        {
            var x = new double[8];
            var y = new double[8];
            for (var i = 1; i < x.Length; i++)
            {
                x[i] = x[i - 1] + Math.Pow(10, -4 * rng.NextDouble());
                y[i] = y[i - 1] + (rng.NextDouble() - 0.3) * Math.Pow(10, -8 * rng.NextDouble());
            }

            if (repeat % 2 == 0)
            {
                y[4] = y[3];
            }

            var curve = Interpolation.Pchip(x, y);
            for (var i = 1; i < x.Length; i++)
            {
                double[] points = [x[i - 1], Math.BitIncrement(x[i - 1]), .. Enumerable.Range(1, 30).Select(
                    j => x[i - 1] + (x[i] - x[i - 1]) * (j / 31.0)), Math.BitDecrement(x[i])];
                var direction = Math.Sign(y[i] - y[i - 1]);
                Assert.All(curve.Derivative(points),
                    slope => Assert.True(slope == 0 || Math.Sign(slope) == direction));
            }
        }
    }

    [Fact]
    public void Integral_OfALineIsTheTrapezoidalRule()
    {
        double[] x = [0, 0.5, 2, 3, 7];
        double[] y = [1, -2, 4, 4, 0.5];
        var curve = Interpolation.Linear(x, y);
        Assert.Equal(Integrate.Trapezoid(y, x), curve.Integral(0, 7));
        Assert.Equal(-Integrate.Trapezoid(y, x), curve.Integral(7, 0));

        // The line from (0.5, -2) to (2, 4) crosses zero at 1.
        Assert.Equal(-0.5, curve.Integral(0.5, 1));
        Assert.Equal(2, curve.Integral(1, 2));
        Assert.Equal(1.5 + 4 + 3.5625, curve.Integral(1.5, 4), 1e-14);
        Assert.Equal(0, curve.Integral(1.3, 1.3));
        Assert.Equal(double.MaxValue, Interpolation.Linear([double.MinValue, double.MaxValue], [0.5, 0.5])
            .Integral(double.MinValue, double.MaxValue));
    }

    [Theory]
    [InlineData(1.7e9)]
    [InlineData(-1.7e12)]
    [InlineData(1e15)]
    public void Integral_KeepsItsDigitsFarFromZero(double origin)
    {
        // These offsets model timestamps in seconds, milliseconds or microseconds. Subtracting the origin is exact.
        var cubic = Interpolation.CubicSpline(Shift([0, 1, 2, 3, 4]), [0, 1, 8, 27, 64]);
        var line = Interpolation.Linear(Shift([0, 1, 2]), [0, 1, 2]);
        var pchip = Interpolation.Pchip(Shift([0, 1, 2]), [0, 1, 1]);
        foreach (var (lower, upper) in new[] { (0.1, 0.9), (0.3, 0.7), (0.9, 0.2), (0, 0.6), (0.7, 1) })
        {
            var from = origin + lower;
            var to = origin + upper;
            var u = from - origin;
            var v = to - origin;
            Close((v * v - u * u) / 2, line.Integral(from, to));
            Close((v * v * v * v - u * u * u * u) / 4, cubic.Integral(from, to));

            // Between the first two knots this PCHIP is (3x - x³) / 2.
            Close(v * v * (0.75 - v * v / 8) - u * u * (0.75 - u * u / 8), pchip.Integral(from, to));

            // Beyond the last knot the cubic goes on, or follows its tangent 64 + 48 (x - 4).
            Close(Math.Pow(4 + v, 4) / 4 - Math.Pow(4 + u, 4) / 4, cubic.Integral(from + 4, to + 4, Extrapolation.Extend));
            Close((v - u) * (64 + 24 * (u + v)), cubic.Integral(from + 4, to + 4, Extrapolation.Tangent));
        }

        double[] Shift(double[] knots) => [.. knots.Select(knot => origin + knot)];

        // The limits of the last two are about 4 and the powers about 100.
        static void Close(double expected, double actual) =>
            Assert.Equal(expected, actual, 1e-15 + 4e-15 * Math.Abs(expected));
    }

    [Fact]
    public void Integral_FitsAlthoughAPartOfItOverflows()
    {
        // With s = 8x the values are s(3 - s) - 1 times the largest double, so the curve rises above that in the middle.
        const double M = double.MaxValue;
        var arch = Interpolation.CubicSpline([0, 0.125, 0.25, 0.375], [-M, M, M, -M]);
        Assert.Equal(double.PositiveInfinity, arch.Evaluate(0.1875));
        Assert.Equal(1.5 / 8 * M, arch.Integral(0, 0.375), 1e-15 * M);
        Assert.Equal(7 / 48.0 * M, arch.Integral(0.125, 0.25), 1e-15 * M);
        Assert.Equal(59 / 768.0 * M, arch.Integral(1.25 / 8, 1.75 / 8), 1e-15 * M);
        Assert.Equal(-59 / 768.0 * M, arch.Integral(1.75 / 8, 1.25 / 8), 1e-15 * M);

        // The parts are M, M, 0, -M and -M.
        var line = Interpolation.Linear([0, 1, 2, 3, 4, 5], [M, M, M, -M, -M, -M]);
        Assert.Equal(0, line.Integral(0, 5));
        Assert.Equal(M, line.Integral(0, 4));
        Assert.Equal(double.PositiveInfinity, line.Integral(0, 2));
    }

    [Fact]
    public void Integral_KeepsTheDigitsOfTheSmallestValues()
    {
        // The usual average of zero and the smallest double rounds to zero.
        var width = Math.ScaleB(1, 1000);
        var line = Interpolation.Linear([0, width], [0, double.Epsilon]);
        Assert.Equal(Math.ScaleB(1, -75), line.Integral(0, width));
        Assert.Equal(Math.ScaleB(1, -77), line.Integral(0, width / 2));
        Assert.Equal(Math.ScaleB(-3, -77), line.Integral(width, width / 2));

        // See the test of the Hermite cubic for these areas.
        var pchip = Interpolation.Pchip([0, width, 2 * width], [0, double.Epsilon, double.Epsilon]);
        Assert.Equal(Math.ScaleB(0.625, -74), pchip.Integral(0, width), 1e-37);
        Assert.Equal(Math.ScaleB(1.625, -74), pchip.Integral(0, 2 * width), 1e-37);
        Assert.Equal(Math.ScaleB(0.1796875, -74), pchip.Integral(0, width / 2), 1e-37);

        // In units of the smallest double the first slopes are 3 and 0. The average height is (2002 + 1001 * 3 / 6) / 2,
        // or 1251.25, and the area is 1252501.25.
        const double Unit = double.Epsilon;
        var beside = Interpolation.Pchip([0, 1001, 2002, 3003], [0, 2002 * Unit, 2002 * Unit, 1]);
        Assert.Equal(1252501 * Unit, beside.Integral(0, 1001));
    }

    [Fact]
    public void Integral_KeepsTheAreaNearAZeroCrossing()
    {
        // The line is y = x. Both limits round to the same fraction of the interval between the knots.
        double[] knots = [-1e20, 1e20];
        var line = Interpolation.Linear(knots, knots);
        Assert.Equal(0.5, line.Integral(0, 1));
        Assert.Equal(-1.5, line.Integral(2, 1));
    }

    [Fact]
    public void Integral_KeepsTheSmallEndpointWhenTheOtherCancelsTheSlopeTerm()
    {
        // The integral of the Hermite cubic on [0, 1] is (y0 + y1) / 2 + (s0 - s1) / 12.
        foreach (var small in new[] { 1e-20, 3e-16 })
        {
            var left = Interpolation.CubicHermite([0, 1], [small, 1], [0, 6]);
            var right = Interpolation.CubicHermite([0, 1], [1, small], [-6, 0]);
            Assert.Equal(small / 2, left.Integral(0, 1));
            Assert.Equal(-small / 2, right.Integral(1, 0));
        }
    }

    [Fact]
    public void Integral_KeepsBothEndpointValuesWhenTheirScalesDiffer()
    {
        // Over [0, h] the line rises from h to 2h to double precision.
        var h = Math.ScaleB(1, -400);
        var far = Math.ScaleB(1, 1020);
        var line = Interpolation.Linear([0, far], [h, far]);
        Assert.Equal(1.5 * h * h, line.Integral(0, h));
    }

    [Fact]
    public void Integral_ClampsToTheSmallEndpointRegardlessOfTheOtherValue()
    {
        const double Small = double.Epsilon;
        const double Large = double.MaxValue;
        var left = Interpolation.Linear([0, 1], [Small, Large]);
        var right = Interpolation.Linear([0, 1], [Large, Small]);
        Assert.Equal(2 * Small, left.Integral(-2, 0, Extrapolation.Clamp));
        Assert.Equal(-2 * Small, right.Integral(3, 1, Extrapolation.Clamp));
    }

    [Fact]
    public void Integral_KeepsTheAreaOfATinyPartOfAWideInterval()
    {
        // Each curve is a line through zero, so the area is half the slope times the square of the limit. As a fraction
        // of the interval, the limit is below the smallest double.
        var wide = Math.ScaleB(1, 1000);
        Assert.Equal(Math.ScaleB(1, -601), Interpolation.Linear([0, wide], [0, wide]).Integral(0, Math.ScaleB(1, -300)));
        var width = Math.ScaleB(1, 664);
        var pchip = Interpolation.Pchip([-width, 0, width], [-width, 0, width]);
        Assert.Equal(Math.ScaleB(1, -831), pchip.Integral(0, Math.ScaleB(1, -415)));
        Assert.Equal(Math.ScaleB(-1, -831), pchip.Integral(Math.ScaleB(-1, -415), 0));

        // Here the product of the fraction and the rise is an ordinary number, but the fraction has only a few digits.
        var limit = Math.ScaleB(1.3, -70);
        var area = Math.ScaleB(limit * limit, -101);
        Assert.Equal(area, Interpolation.Linear([0, wide], [0, Math.ScaleB(1, 900)]).Integral(0, limit), 1e-15 * area);

        // Here the fraction and the rise fit, and their product does not.
        var slight = Interpolation.Linear([0, wide], [0, Math.ScaleB(1, -664)]);
        Assert.Equal(Math.ScaleB(1, -865), slight.Integral(0, Math.ScaleB(1, 400)));
    }

    [Fact]
    public void Integral_AgreesWithEvaluateFarOutsideAlmostStraightSamples()
    {
        // Simpson's rule is exact for a cubic. The curve bends so little that rounding the slope of its first interval
        // would change its cubic term.
        var curve = Interpolation.Pchip([0, 0.7, 1.5, 2.1], [0, 0.21, 0.45000000000001, 0.63]);
        foreach (var far in new[] { 1e9, 1e12 })
        {
            var simpson = far / 6 * (curve.Evaluate(-far, Extrapolation.Extend)
                + 4 * curve.Evaluate(-1.5 * far, Extrapolation.Extend) + curve.Evaluate(-2 * far, Extrapolation.Extend));
            Assert.Equal(simpson, curve.Integral(-2 * far, -far, Extrapolation.Extend), 1e-14 * Math.Abs(simpson));
        }
    }

    [Fact]
    public void Integral_IsZeroBetweenEqualLimits()
    {
        // The curve itself is beyond the largest double at 1e200.
        var curve = Interpolation.CubicSpline([0, 1, 2], [0, 1, 4]);
        Assert.Equal(0, curve.Integral(1e200, 1e200, Extrapolation.Extend));
        Assert.Equal(0, curve.Integral(0.5, 0.5));
        Assert.Equal(double.NaN, curve.Integral(1e200, 1e200));
        Assert.Equal(double.NaN, curve.Integral(double.NaN, double.NaN, Extrapolation.Extend));
    }

    [Fact]
    public void Integral_ReachesFarBeyondTheRangeOfTheIntervalFraction()
    {
        // The parabola x² continues over 2^400 intervals. Its tangent at h is 2hx - h².
        var h = Math.ScaleB(1, -200);
        var far = Math.ScaleB(1, 200);
        var curve = Interpolation.CubicSpline([-h, 0, h], [h * h, 0, h * h]);
        Assert.Equal(Math.ScaleB(1, 600) / 3, curve.Integral(h, far, Extrapolation.Extend), Math.ScaleB(1, 550));
        Assert.Equal(-Math.ScaleB(1, 600) / 3, curve.Integral(-h, -far, Extrapolation.Extend), Math.ScaleB(1, 550));
        Assert.Equal(Math.ScaleB(1, 200), curve.Integral(h, far, Extrapolation.Tangent), Math.ScaleB(1, 150));
        Assert.Equal(far * h * h, curve.Integral(h, far, Extrapolation.Clamp));

        // Here the fraction itself is beyond the largest double.
        h = Math.ScaleB(1, -500);
        far = Math.ScaleB(1, 600);
        curve = Interpolation.CubicSpline([-h, 0, h], [h * h, 0, h * h]);
        Assert.Equal(Math.ScaleB(1, 700), curve.Integral(h, far, Extrapolation.Tangent), Math.ScaleB(1, 650));
    }

    [Fact]
    public void Integral_FollowsTheExtrapolationPolicy()
    {
        // The line is 1 + 2x. Outside the samples clamping holds 3 and 5.
        var curve = Interpolation.Linear([1, 2], [3, 5]);
        Assert.Equal(4, curve.Integral(1, 2));
        Assert.Equal(3 + 4 + 10, curve.Integral(0, 4, Extrapolation.Clamp));
        Assert.Equal(20, curve.Integral(0, 4, Extrapolation.Extend));
        Assert.Equal(20, curve.Integral(0, 4, Extrapolation.Tangent));
        Assert.Equal(-10, curve.Integral(5, 3, Extrapolation.Clamp));
        Assert.Equal(6, curve.Integral(-2, 0, Extrapolation.Clamp));
        Assert.Equal(0, curve.Integral(3, 3, Extrapolation.Clamp));
        Assert.True(double.IsNaN(curve.Integral(Math.BitDecrement(1), 2)));
        Assert.True(double.IsNaN(curve.Integral(2, 2.5)));
        Assert.True(double.IsNaN(curve.Integral(3, 3)));
        foreach (var policy in Enum.GetValues<Extrapolation>())
        {
            Assert.True(double.IsNaN(curve.Integral(1, double.PositiveInfinity, policy)));
            Assert.True(double.IsNaN(curve.Integral(double.NaN, 2, policy)));
        }

        // The mean of a straight continuation is its value halfway along. See the slopes in the tangent test.
        var natural = Interpolation.CubicSpline([0, 1, 2, 3], [0, 1, 0, 2], SplineBoundaryCondition.Natural);
        Assert.Equal(10 * (2 + 5 * 44 / 15.0), natural.Integral(3, 13, Extrapolation.Tangent), 1e-12);
        Assert.Equal(natural.Integral(0, 3) - 3 * (1.5 * 26 / 15), natural.Integral(-3, 3, Extrapolation.Tangent), 1e-13);
    }

    [Fact]
    public void Derivative_ChecksItsArguments()
    {
        var curve = Interpolation.Linear([0, 10], [-1, 1]);
        double[] buffer = [1, 2, 3];
        Assert.Throws<ArgumentOutOfRangeException>("order", () => curve.Derivative(1, 0));
        Assert.Throws<ArgumentOutOfRangeException>("order", () => curve.Derivative([], -1));
        Assert.Throws<ArgumentOutOfRangeException>("extrapolation", () => curve.Derivative(1, 1, (Extrapolation)5));
        Assert.Throws<ArgumentOutOfRangeException>("extrapolation", () => curve.Integral(1, 2, (Extrapolation)(-1)));
        Assert.Throws<NumericsArgumentException>("destination", () => curve.Derivative(buffer.AsSpan(1), buffer));
        Assert.Throws<NumericsArgumentException>("destination", () => curve.Derivative([0, 1, 2, 3], buffer));
        Assert.Equal([1.0, 2, 3], buffer);
        curve.Derivative(buffer.AsSpan(0, 2), buffer);
        Assert.Equal([0.2, 0.2, 3], buffer);
    }

    [Fact]
    public void DerivativesAndIntegrals_DoNotAllocate()
    {
        double[] x = [0, 1, 2, 4, 5];
        var curves = Curves(x, [1, -1, 1, 1, 0]);
        double[] points = [0, 0.5, 1, 1.5, 2, 3, 4.5, 5, 9];
        var result = new double[points.Length];
        Run();
        var before = AllocationCounter.Start();
        Run();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Run()
        {
            foreach (var curve in curves)
            {
                for (var order = 1; order <= 4; order++)
                {
                    curve.Derivative(points, result, order, Extrapolation.Extend);
                }

                result[0] = curve.Integral(0.25, 7, Extrapolation.Tangent);
            }
        }
    }

    [Fact]
    public void Integral_ToAKnotWithAZeroValueDoesNotAllocate()
    {
        var curves = Curves([0, 1, 2, 3], [1, 2, 0, 1]);
        Assert.Equal(2.5, curves[0].Integral(0, 2));
        foreach (var curve in curves)
        {
            var expected = curve.Integral(0, 2);
            var before = AllocationCounter.Start();
            var area = curve.Integral(0, 2);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.Equal(expected, area);
        }
    }

    private static Interpolation[] Curves(double[] x, double[] y) =>
    [
        Interpolation.Linear(x, y),
        Interpolation.CubicSpline(x, y),
        Interpolation.CubicSpline(x, y, SplineBoundaryCondition.Natural),
        Interpolation.Pchip(x, y),
    ];
}
