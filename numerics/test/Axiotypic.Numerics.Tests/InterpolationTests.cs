// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

public sealed class InterpolationTests
{
    [Fact]
    public void Factories_RequireFinitePairsWithStrictlyIncreasingKnots()
    {
        Assert.Throws<NumericsArgumentException>(() => Interpolation.Linear([], []));
        Assert.Throws<NumericsArgumentException>(() => Interpolation.Pchip([1], [2]));
        Assert.Throws<NumericsArgumentException>(() => Interpolation.CubicSpline([1, 2], [2]));
        Assert.Throws<NumericsArgumentException>(() => Interpolation.Pchip([1, 1], [2, 3]));
        Assert.Throws<NumericsArgumentException>(() => Interpolation.Linear([3, 2], [2, 3]));

        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.Throws<NumericsArgumentException>(() => Interpolation.Linear([value, 1], [2, 3]));
            Assert.Throws<NumericsArgumentException>(() => Interpolation.Pchip([0, value], [2, 3]));
            Assert.Throws<NumericsArgumentException>(() => Interpolation.CubicSpline([0, 1], [2, value]));
        }
    }

    [Fact]
    public void UnknownOptions_AreRejectedEvenOnShortInputs()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Interpolation.CubicSpline([1, 2], [3, 4], (SplineBoundaryCondition)3));
        var curve = Interpolation.Linear([1, 2], [3, 4]);
        Assert.Throws<ArgumentOutOfRangeException>(() => curve.Evaluate(1, (Extrapolation)(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => curve.Evaluate([], [], (Extrapolation)5));
    }

    [Fact]
    public void Curves_OwnTheirKnotsAndValues()
    {
        double[] x = [1, 3, 4, 7];
        double[] y = [1, 3, 4, 7];
        var curves = new[] { Interpolation.Linear(x, y), Interpolation.Pchip(x, y), Interpolation.CubicSpline(x, y) };
        Array.Clear(x);
        Array.Clear(y);
        foreach (var curve in curves)
        {
            Assert.Equal(3, curve.Evaluate(3));
            Assert.Equal(5, curve.Evaluate(5), 1e-14);
        }
    }

    [Fact]
    public void Evaluate_UsesTheSelectedExtrapolationPolicy()
    {
        var curve = Interpolation.Linear([1, 2], [3, 5]);
        Assert.True(double.IsNaN(curve.Evaluate(Math.BitDecrement(1))));
        Assert.True(double.IsNaN(curve.Evaluate(Math.BitIncrement(2))));
        Assert.True(double.IsNaN(curve.Evaluate(double.NaN, Extrapolation.Clamp)));
        Assert.True(double.IsNaN(curve.Evaluate(double.PositiveInfinity, Extrapolation.Extend)));
        Assert.Equal(3, curve.Evaluate(double.NegativeInfinity, Extrapolation.Clamp));
        Assert.Equal(5, curve.Evaluate(double.PositiveInfinity, Extrapolation.Clamp));
        Assert.Equal(1, curve.Evaluate(0, Extrapolation.Extend));
        Assert.Equal(7, curve.Evaluate(3, Extrapolation.Extend));
    }

    [Fact]
    public void Evaluate_AllowsInPlaceQueriesAndPreservesTail()
    {
        var curve = Interpolation.Pchip([0, 2, 5, 6, 9], [-1, 3, 7, 8, 8]);
        double[] points = [8.5, 0.5, 9, 2.5, -1, 0, 1, 1, 2, 4, 4.5, 5.5, 6.5, 99];
        var expected = points.Select(p => curve.Evaluate(p)).ToArray();
        curve.Evaluate(points.AsSpan(0, points.Length - 1), points);
        Assert.Equal(expected[..^1], points[..^1]);
        Assert.Equal(99, points[^1]);
        curve.Evaluate([], []);
    }

    [Fact]
    public void Evaluate_RejectsOffsetOverlapAndShortDestinationBeforeWriting()
    {
        var curve = Interpolation.Linear([0, 10], [-1, 1]);
        double[] buffer = [1, 2, 3];
        Assert.Throws<NumericsArgumentException>(() => curve.Evaluate(buffer.AsSpan(1), buffer));
        Assert.Throws<NumericsArgumentException>(() => curve.Evaluate(buffer.AsSpan(0, 2), buffer.AsSpan(1)));
        Assert.Throws<NumericsArgumentException>(() => curve.Evaluate([0, 1, 2, 3], buffer));
        Assert.Equal([1.0, 2, 3], buffer);
    }

    [Fact]
    public void Linear_RetainsPrecisionNearAnEndpointAndAvoidsOverflow()
    {
        Assert.Equal(0, Interpolation.Linear([double.MinValue, double.MaxValue],
            [double.MinValue, double.MaxValue]).Evaluate(0));

        var curve = Interpolation.Linear([0, 1], [1e300, 0]);
        var query = Math.BitDecrement(1);
        Assert.Equal((1 - query) * 1e300, curve.Evaluate(query));
        Assert.Equal(7, Interpolation.Linear([0, double.Epsilon], [7, 7]).Evaluate(1, Extrapolation.Extend));
        var tinyLine = Interpolation.Linear([0, double.Epsilon], [0, double.Epsilon]);
        Assert.Equal(1, tinyLine.Evaluate(1, Extrapolation.Extend));
        Assert.Equal(double.Epsilon, Interpolation.Linear([0, 10], [0, 10]).Evaluate(double.Epsilon));
    }

    [Fact]
    public void Linear_KeepsItsDigitsCloseToAZeroAtTheLastKnot()
    {
        var curve = Interpolation.Linear([0, 3], [3, 0]);
        foreach (var query in new[] { 2.9999997, 2.99999, 2.7 })
        {
            Assert.Equal(3 - query, curve.Evaluate(query), 1e-15 * (3 - query));
        }
    }

    [Fact]
    public void Linear_ExtremeFractionsPreserveFiniteResults()
    {
        var wide = Interpolation.Linear([double.MinValue, double.MaxValue], [double.MinValue, double.MaxValue]);
        Assert.Equal(1, wide.Evaluate(1));
        Assert.Equal(-double.Epsilon, wide.Evaluate(-double.Epsilon));
        var line = Interpolation.Linear([-1e200, 1e200], [-1e200, 1e200]);
        Assert.Equal(-1, line.Evaluate(-1));
        var narrow = Interpolation.Linear([0, double.Epsilon], [0, Math.ScaleB(1, -48)]);
        Assert.Equal(Math.ScaleB(1, 978), narrow.Evaluate(Math.ScaleB(1, -48), Extrapolation.Extend));
        var graded = Interpolation.Linear([0, 1e308], [0, 1e308]);
        Assert.Equal(1e-10, graded.Evaluate(1e-10));
    }

    [Fact]
    public void Linear_ReadsAnExactZeroWithoutAllocating()
    {
        // Between samples of 1 and -1 at whole numbers, every midpoint is exactly zero.
        var x = Enumerable.Range(0, 200).Select(i => (double)i).ToArray();
        var curve = Interpolation.Linear(x, x.Select(i => i % 2 == 0 ? 1.0 : -1).ToArray());
        var queries = x[..^1].Select(i => i + 0.5).ToArray();
        var result = new double[queries.Length];
        result.AsSpan().Fill(9);
        curve.Evaluate(queries, result);
        var before = AllocationCounter.Start();
        curve.Evaluate(queries, result);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.All(result, value => Assert.Equal(0, value));
    }

    // Python's fractions module gives the expected values. The usual formula in doubles gets few of their digits.
    [Theory]
    [InlineData(0.1, 0.2, 1, -1, 0.15000000000000002, -2.7755575615628914e-16)]
    [InlineData(0.1, 0.4, 0.3, -0.6, 0.2, 0)]
    [InlineData(1, 2, -0.7, 0.1, 1.875, 1.0408340855860843e-17)]
    [InlineData(0.3, 0.7, -1e-3, 3e-3, 0.4, 4.1633363423443374e-19)]
    public void Linear_IsRoundedOnceNearAZeroCrossing(double x0, double x1, double y0, double y1, double query,
        double expected)
    {
        Assert.Equal(expected, Interpolation.Linear([x0, x1], [y0, y1]).Evaluate(query));
        Assert.Equal(-expected, Interpolation.Linear([-x1, -x0], [-y1, -y0]).Evaluate(-query));
    }

    [Fact]
    public void Linear_DoesNotTakeAnUnderflowForAnExactFraction()
    {
        // In units of the smallest double the query is k = 2^40 and the end is 3k + 1. The value is 1 - 3k / (3k + 1).
        var k = Math.ScaleB(1, 40);
        var curve = Interpolation.Linear([0, (3 * k + 1) * double.Epsilon], [1, -2]);
        Assert.Equal(1 / (3 * k + 1), curve.Evaluate(k * double.Epsilon));
    }

    [Fact]
    public void Queries_FindTheirIntervalInAnyOrderAndForAnyLength()
    {
        var rng = new Pcg64Dxsm(947);
        for (var length = 2; length <= 70; length++)
        {
            var x = new double[length];
            var y = new double[length];
            for (var i = 1; i < length; i++)
            {
                // The slope of each segment is the number of the segment.
                x[i] = x[i - 1] + 0.1 + rng.NextDouble();
                y[i] = y[i - 1] + (x[i] - x[i - 1]) * i;
            }

            var curve = Interpolation.Linear(x, y);
            double[] queries = [.. x, .. Enumerable.Range(0, 200).Select(_ => x[^1] * rng.NextDouble())];
            double[] random = [.. queries.Reverse(), .. queries];
            double[] sorted = [.. queries.Order()];
            double[] descending = [.. queries.OrderDescending()];
            foreach (var points in new[] { random, sorted, descending })
            {
                var slopes = curve.Derivative(points);
                for (var i = 0; i < points.Length; i++)
                {
                    var segment = Math.Min(x.Count(knot => knot <= points[i]), length - 1);
                    Assert.Equal(segment, slopes[i], 1e-9);
                }
            }
        }
    }

    [Fact]
    public void CubicQueriesDoNotRoundToAZeroKnotWhenScalingDown()
    {
        double[] knots = [0, 1e300, 2e300, 3e300, 4e300];
        var curves = new[]
        {
            Interpolation.Pchip(knots, knots),
            Interpolation.CubicSpline(knots, knots),
            Interpolation.CubicSpline(knots, knots, SplineBoundaryCondition.Natural),
        };
        double[] points = [0, 3.5e300, double.Epsilon, 1e-40, -1e-40];
        foreach (var curve in curves)
        {
            Assert.Equal(points, curve.Evaluate(points, Extrapolation.Extend));
        }
    }

    [Fact]
    public void Pchip_KeepsValuesOnBothSidesOfAKnotAtZeroWhenScalingDown()
    {
        // The curve is a line. Scaled down, each query rounds to the knot at zero, but it must not take the range of the
        // interval on the other side.
        var width = Math.ScaleB(1, 664);
        var curve = Interpolation.Pchip([-width, 0, width], [-width, 0, width]);
        double[] points = [0.5 * width, -1e-125, -0.5 * width, 1e-125, -1e-130];
        Assert.Equal(points, curve.Evaluate(points));
        Assert.All(points, point => Assert.Equal(point, curve.Evaluate(point)));
    }

    [Fact]
    public void Extend_DistinguishesInfiniteQueriesFromOverflowInScaledCoordinates()
    {
        var h = Math.ScaleB(1, -1000);
        var query = Math.ScaleB(1, 100);
        double[] knots = [0, h, 2 * h];
        double[] values = [7, 7, 7];
        foreach (var curve in new[] { Interpolation.Pchip(knots, values), Interpolation.CubicSpline(knots, values) })
        {
            Assert.Equal(7, curve.Evaluate(query, Extrapolation.Extend));
            Assert.Equal(7, curve.Evaluate(-query, Extrapolation.Extend));
            Assert.True(double.IsNaN(curve.Evaluate(query)));
            Assert.Equal(7, curve.Evaluate(query, Extrapolation.Clamp));
            Assert.True(double.IsNaN(curve.Evaluate(double.PositiveInfinity, Extrapolation.Extend)));
            Assert.True(double.IsNaN(curve.Evaluate(double.NegativeInfinity, Extrapolation.Extend)));
        }
    }

    [Fact]
    public void Extend_RetainsAFiniteLineBeyondTheRangeOfTheIntervalFraction()
    {
        double[] knots = [0, 1e-100, 2e-100, 3e-100];
        double[] values = [0, 1e-200, 2e-200, 3e-200];
        double[] points = [1e209, -1e209, 1e-100, double.MaxValue];
        var line = Interpolation.Linear(knots, values);
        var expected = line.Evaluate(points, Extrapolation.Extend);
        Assert.Equal(expected, line.Evaluate(points, Extrapolation.Tangent));
        Assert.Equal(1e109, expected[0], 1e94);
        foreach (var curve in new[]
        {
            Interpolation.Pchip(knots, values),
            Interpolation.CubicSpline(knots, values),
            Interpolation.CubicSpline(knots, values, SplineBoundaryCondition.Natural),
        })
        {
            Assert.Equal(expected, curve.Evaluate(points, Extrapolation.Extend));
        }
    }

    [Fact]
    public void Extend_RestoresTheOrdinateScaleAfterALargeQuadratic()
    {
        var h = Math.ScaleB(1, -500);
        var curve = Interpolation.CubicSpline([-h, 0, h], [h * h, 0, h * h]);
        var query = Math.ScaleB(1, 20);
        Assert.Equal(query * query, curve.Evaluate(query, Extrapolation.Extend));
        Assert.Equal(query * query, curve.Evaluate(-query, Extrapolation.Extend));
        Assert.Equal(double.PositiveInfinity, curve.Evaluate(double.MaxValue, Extrapolation.Extend));

        var peak = Interpolation.Pchip([-h, 0, h], [0, h * h, 0]);
        Assert.Equal(-query * query, peak.Evaluate(query, Extrapolation.Extend));
        Assert.Equal(-query * query, peak.Evaluate(-query, Extrapolation.Extend));
    }

    [Fact]
    public void Extend_RestoresTheOrdinateScaleAfterALargeCubic()
    {
        var h = Math.ScaleB(1, -350);
        var v = h * h * h;
        var curve = Interpolation.CubicSpline([0, h, 2 * h, 3 * h], [0, v, 8 * v, 27 * v]);
        Assert.Equal(1, curve.Evaluate(1, Extrapolation.Extend), 1e-14);
        Assert.Equal(-1, curve.Evaluate(-1, Extrapolation.Extend), 1e-14);
    }

    [Fact]
    public void Scaling_PreservesTheOriginalDomainForSubnormalQueries()
    {
        var curve = Interpolation.Pchip([0, 1e300, 2e300], [1, 2, 3]);
        Assert.True(double.IsNaN(curve.Evaluate(-double.Epsilon)));
        Assert.Equal(1, curve.Evaluate(-double.Epsilon, Extrapolation.Clamp));
    }

    [Fact]
    public void NotAKnot_ReproducesACubicOnANonuniformGrid()
    {
        static double Polynomial(double x) => (x - 1) * (x + 2) * (2 * x - 5);
        double[] knots = [-4, -1.5, -1, 0, 1, 2, 5];
        var curve = Interpolation.CubicSpline(knots, knots.Select(Polynomial).ToArray());
        for (var i = -40; i <= 48; i++)
        {
            var x = i / 8.0;
            Assert.Equal(Polynomial(x), curve.Evaluate(x, Extrapolation.Extend), 1e-12);
        }
    }

    [Fact]
    public void NotAKnot_ReproducesACubicBesideANarrowInterval()
    {
        foreach (var knots in new double[][] { [-1, 0, 1e-18, 1], [-1, 0, 1e-18, 1, 3, 3.1] })
        {
            var curve = Interpolation.CubicSpline(knots, knots.Select(x => x * x * x).ToArray());
            Assert.Equal(-0.125, curve.Evaluate(-0.5), 1e-14);
            Assert.Equal(0.125, curve.Evaluate(0.5), 1e-14);
        }
    }

    [Fact]
    public void Pchip_LargeOpposingSecantsCanHaveAFiniteEndpointSlope()
    {
        var x = new double[] { 0, 1e-308, 1e-307, 1 };
        // The first two secants are approximately 1e308 and -9e307.
        var curve = Interpolation.Pchip(x, [0, 1, -7.1, -7.1]);
        Assert.Equal(0.5 + 1.19 / 8, curve.Evaluate(0.5e-308), 1e-14);
    }

    [Fact]
    public void Pchip_PreservesEachMonotoneIntervalEvenBesideAPlateauOrTurn()
    {
        double[] x = [0, 0.01, 2, 3, 4, 5, 9, 10, 11];
        double[] y = [1, 50, 51, 51, 51, 50, -5, -9, 300];
        var curve = Interpolation.Pchip(x, y);
        for (var i = 1; i < x.Length; i++)
        {
            var previous = y[i - 1];
            for (var j = 1; j < 100; j++)
            {
                var query = x[i - 1] + (x[i] - x[i - 1]) * (j / 100.0);
                var value = curve.Evaluate(query);
                Assert.InRange(value, Math.Min(previous, y[i]), Math.Max(previous, y[i]));
                previous = value;
            }
        }
    }

    [Theory]
    [InlineData(900, -900)]
    [InlineData(-900, 900)]
    [InlineData(-1070, -1070)]
    public void CubicFits_RescaleExtremeAxes(int xExponent, int yExponent)
    {
        var h = Math.ScaleB(1, xExponent);
        var v = Math.ScaleB(1, yExponent);
        double[] x = [-h, 0, h, 2 * h];
        double[] y = [-v, 0, v, 2 * v];
        foreach (var curve in new[] { Interpolation.CubicSpline(x, y), Interpolation.Pchip(x, y) })
        {
            Assert.Equal(-v, curve.Evaluate(-h));
            Assert.Equal(0.5 * v, curve.Evaluate(0.5 * h));
            Assert.Equal(2 * v, curve.Evaluate(2 * h));
            Assert.Equal(v, curve.Evaluate(h));
        }
    }

    [Fact]
    public void CubicFits_RejectAnUnrepresentableScaleOrSlope()
    {
        Assert.Throws<ArithmeticException>(() =>
            Interpolation.Pchip([0, double.Epsilon, double.MaxValue], [0, 1, 2]));
        Assert.Throws<ArithmeticException>(() =>
            Interpolation.CubicSpline([0, double.Epsilon, 1], [0, 1, 2]));
    }

    [Fact]
    public void CubicSpline_FitsBesideAVeryNarrowInterval()
    {
        // The slope at zero is one, so the curve is x(1 - x)(2 - x) / 2 from there.
        var curve = Interpolation.CubicSpline([0, 1e-301, 1], [0, 1e-301, 0], SplineBoundaryCondition.Natural);
        foreach (var x in new[] { 1e-200, 1e-5, 0.25, 0.5, 0.75, 1 - 1e-5 })
        {
            Assert.Equal(x * (1 - x) * (2 - x) / 2, curve.Evaluate(x), 1e-15 * x);
        }
    }

    [Fact]
    public void CubicSpline_IsInfiniteOnlyWhereItsValuesDoNotFit()
    {
        // The curve is the parabola Mx(4 - x) / 3. Its top is 4M / 3.
        const double M = 1.7e308;
        var curve = Interpolation.CubicSpline([0, 1, 3], [0, M, M]);
        Assert.Equal(double.PositiveInfinity, curve.Evaluate(2));
        Assert.Equal(1.75 / 3 * M, curve.Evaluate(0.5), 1e-15 * M);
        Assert.Equal(-1.0625 / 3 * M, curve.Evaluate(-0.25, Extrapolation.Extend), 1e-15 * M);
    }
}
