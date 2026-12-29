// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

public sealed class InterpolationSolveTests
{
    [Fact]
    public void Solve_ReadsARisingCurveBackwards()
    {
        // Absorbance against concentration.
        double[] x = [0, 1, 2, 5, 10, 20];
        double[] y = [0.02, 0.11, 0.2, 0.46, 0.83, 1.31];
        foreach (var curve in new[]
        {
            Interpolation.Linear(x, y), Interpolation.Pchip(x, y), Interpolation.Akima(x, y),
            Interpolation.CubicSpline(x, y), Interpolation.CubicSpline(x, y, 0.09, 0.03),
        })
        {
            for (var point = 0.0; point <= 20; point += 0.125)
            {
                var found = Assert.Single(curve.Solve(curve.Evaluate(point)));
                Assert.Equal(point, found.Start, 1e-13);
                Assert.Equal(found.Start, found.End);
            }

            Assert.Empty(curve.Solve(0.0199));
            Assert.Empty(curve.Solve(1.3101));
        }
    }

    [Fact]
    public void Solve_FindsAllTheRootsOfACubic()
    {
        // 2x³ - 3x² - 9x + 10 is zero at -2, 1 and 5/2.
        double[][] grids = [[-4, 5], [-4, -1.5, 0, 1, 2, 5], [-4, -3.5, 3.5, 5], [-3, -2, 1, 2.5, 3]];
        foreach (var knots in grids)
        {
            double[] y = [.. knots.Select(x => (x - 1) * (x + 2) * (2 * x - 5))];
            double[] slopes = [.. knots.Select(x => 6 * x * x - 6 * x - 9)];
            var curve = Interpolation.CubicHermite(knots, y, slopes);
            var found = curve.Solve(0);
            Assert.Equal(3, found.Length);
            Assert.Equal(-2, found[0].Start, 1e-14);
            Assert.Equal(1, found[1].Start, 1e-14);
            Assert.Equal(2.5, found[2].Start, 1e-14);
            Assert.All(found, point => Assert.Equal(0, point.Difference));
        }
    }

    [Fact]
    public void Solve_FindsBothSidesOfATurnInTheSameHalfOfAnInterval()
    {
        // 16t(1 - t)² peaks at t = 1/3 with 64/27, and is 9/4 at t = 1/4.
        var curve = Interpolation.CubicHermite([0, 1], [0, 0], [16, 0]);
        var found = curve.Solve(2.25);
        Assert.Equal(2, found.Length);
        Assert.Equal(0.25, found[0].Start, 1e-15);
        // Divide by (t - 1/4) for the other root, (7 - sqrt(13)) / 8.
        Assert.Equal((7 - Math.Sqrt(13)) / 8, found[1].Start, 1e-15);
        Assert.Empty(curve.Solve(2.38));
        Assert.Equal([0, 1], curve.Solve(0).Select(point => point.Start));
        // The mirror image has its turn near the other knot.
        found = Interpolation.CubicHermite([0, 1], [0, 0], [0, -16]).Solve(2.25);
        Assert.Equal([(1 + Math.Sqrt(13)) / 8, 0.75], found.Select(point => point.Start), (a, b) =>
            Math.Abs(a - b) < 1e-15);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1e-200, 1)]
    [InlineData(1e-200, 1e-170)]
    [InlineData(1e180, 1e200)]
    public void Solve_FindsATurnOfAnySize(double height, double last)
    {
        // The same curve before a third sample that sets the scale.
        var found = Interpolation.CubicHermite([0, 1, 2], [0, 0, last], [16 * height, 0, 0]).Solve(2.25 * height);
        Assert.Equal(0.25, found[0].Start, 1e-14);
        Assert.Equal((7 - Math.Sqrt(13)) / 8, found[1].Start, 1e-14);
    }

    [Fact]
    public void Solve_FindsATurnThatReachesTheValue()
    {
        // (t - 1/4)² and its mirror image are exact here.
        Assert.Equal([new(0.25, 0.25)], Interpolation.CubicHermite([0, 1], [0.0625, 0.5625], [-0.5, 1.5]).Solve(0));
        Assert.Equal([new(0.75, 0.75)], Interpolation.CubicHermite([0, 1], [0.5625, 0.0625], [-1.5, 0.5]).Solve(0));
    }

    [Fact]
    public void Solve_FindsThePeakOfAPchipCurveOnce()
    {
        // The curve is almost flat just before each peak, where rounded slopes can take a cubic slightly above it.
        var rng = new Pcg64Dxsm(952);
        for (var repeat = 0; repeat < 2000; repeat++)
        {
            double[] x = [0, 0.1 + rng.NextDouble(), 2];
            var peak = 0.1 + rng.NextDouble();
            var curve = Interpolation.Pchip(x, [0, peak, -9 * rng.NextDouble()]);
            Assert.Equal(new Range<double>(x[1], x[1]), Assert.Single(curve.Solve(peak)));
        }
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1e-200, 1e-6)]
    [InlineData(1e-6, 1e200)]
    [InlineData(1e6, 1e-200)]
    [InlineData(1e200, 1e6)]
    public void Solve_FindsATurnOfASplineAtAKnotOnce(double width, double height)
    {
        // The samples are the same on both sides of zero, so the curve turns there.
        var rng = new Pcg64Dxsm(953);
        for (var repeat = 0; repeat < 100; repeat++)
        {
            double[] right = [.. Enumerable.Range(0, 4).Select(i => width * (i + 0.1 + 0.9 * rng.NextDouble()))];
            double[] heights = [.. right.Select(_ => height * (0.2 + rng.NextDouble()))];
            double[] x = [.. right.Reverse().Select(knot => -knot), 0, .. right];
            double[] y = [.. heights.Reverse(), 0, .. heights];
            var slope = height / width;
            foreach (var curve in new[]
            {
                Interpolation.CubicSpline(x, y), Interpolation.CubicSpline(x, y, SplineBoundaryCondition.Natural),
                Interpolation.CubicSpline(x, y, SplineBoundaryCondition.Periodic),
                Interpolation.CubicSpline(x, y, slope, -slope),
            })
            {
                Assert.Equal([new(0, 0)], curve.Solve(0).Where(point => Math.Abs(point.Start) < 1e-6 * width));
            }
        }
    }

    [Theory]
    [InlineData(2, 3000)]
    [InlineData(3, 30)]
    public void Solve_FindsAFlatKnotOfAPowerOnce(int power, int widest)
    {
        // The spline through whole powers of whole numbers is the power itself, which is zero only at zero.
        var rng = new Pcg64Dxsm(954);
        for (var repeat = 0; repeat < 200; repeat++)
        {
            var knots = new SortedSet<int> { 0 };
            while (knots.Count < 8 || knots.Min == 0 || knots.Max == 0)
            {
                var distance = (int)Math.Pow(widest, rng.NextDouble());
                knots.Add(rng.NextDouble() < 0.5 ? distance : -distance);
            }

            double[] x = [.. knots.Select(knot => (double)knot)];
            double[] y = [.. x.Select(knot => Math.Pow(knot, power))];
            Assert.Equal([new(0, 0)], Interpolation.CubicSpline(x, y).Solve(0));
            Assert.Equal([new(0, 0)], Interpolation.CubicSpline(x, y, power * Math.Pow(x[0], power - 1),
                power * Math.Pow(x[^1], power - 1)).Solve(0));
        }
    }

    [Fact]
    public void Solve_KeepsACrossingCloseToAKnot()
    {
        // x(x - d) is exact at whole numbers. Its slope at zero is thousands of times the rounding error there.
        var d = Math.ScaleB(1, -40);
        double[] x = [-3, -2, 0, 1, 3, 5];
        double[] y = [.. x.Select(knot => knot * (knot - d))];
        foreach (var curve in new[]
        {
            Interpolation.CubicSpline(x, y), Interpolation.CubicSpline(x, y, -6 - d, 10 - d),
        })
        {
            var found = curve.Solve(0);
            Assert.Equal(2, found.Length);
            Assert.Equal(new(0, 0), found[0]);
            Assert.Equal(d, found[1].Start, 1e-3 * d);
        }
    }

    [Fact]
    public void Solve_GivesAFlatPartOnce()
    {
        // SciPy gives a point outside these samples, the same point twice and a NaN.
        foreach (var curve in new[]
        {
            Interpolation.Pchip([0, 1, 2, 3], [0, 1, 1, 2]), Interpolation.Linear([0, 1, 2, 3], [0, 1, 1, 2]),
        })
        {
            Assert.Equal(new Range<double>(1, 2), Assert.Single(curve.Solve(1)));
        }

        // Flat parts that meet make one, and a flat part does not hide a point.
        double[] x = [0, 1, 2, 3, 4, 5];
        double[] y = [0, 1, 1, 1, 0, 1];
        Range<double>[] expected = [new(1, 3), new(5, 5)];
        Assert.Equal(expected, Interpolation.Pchip(x, y).Solve(1));
        Assert.Equal(expected, Interpolation.Linear(x, y).Solve(1));
        Assert.Equal([new(0, 0), new(4, 4)], Interpolation.Pchip(x, y).Solve(0));
        Assert.Equal([new(0, 5)], Interpolation.CubicSpline(x, [2, 2, 2, 2, 2, 2]).Solve(2));
    }

    [Fact]
    public void Solve_FindsTheStepsWithAValue()
    {
        var curve = Interpolation.Step([0, 1, 2, 3, 4], [5, 5, 7, 5, 6]);
        // The next step has its own value at the knot where it starts.
        Assert.Equal([new(0, Math.BitDecrement(2d)), new(3, Math.BitDecrement(4d))], curve.Solve(5));
        Assert.Equal([new(2, Math.BitDecrement(3d))], curve.Solve(7));
        Assert.Equal([new(4, 4)], curve.Solve(6));
        Assert.Empty(curve.Solve(5.5));
        Assert.Equal([new(1, 3)], Interpolation.Step([0, 1, 2, 3], [5, 7, 7, 7]).Solve(7));
    }

    [Fact]
    public void Solve_FindsAValueMuchSmallerThanTheCurve()
    {
        // PCHIP is flat up to the second knot and rises from there.
        var plateau = Interpolation.Pchip([0, 1, 2], [0, 0, 1e300]);
        Assert.Empty(plateau.Solve(-1e-30));
        Assert.Equal([new(0, 1)], plateau.Solve(0));
        // From there the curve is about 1.5e300(x - 1)², and this point is too close to the knot for a double.
        Assert.Equal([new(1, 1)], plateau.Solve(1e-30));
        // The curve is 3e300 t² - 2e300 t³ with t = x / 1e170.
        var curve = Interpolation.CubicHermite([0, 1e170], [0, 1e300], [0, 0]);
        foreach (var x in new[] { 1e-10, 1, 3e40, 1e150 })
        {
            var t = x / 1e170;
            Assert.Equal(x, Assert.Single(curve.Solve(3e300 * t * t)).Start, 1e-14 * x);
        }

        Assert.Empty(curve.Solve(-double.Epsilon));
        // The square of the fraction is almost too small for a double.
        var tiny = 6000 * double.Epsilon;
        curve = Interpolation.CubicHermite([0, 1e170], [0, 1], [0, 0]);
        Assert.Equal(1e170 * Math.Sqrt(tiny / 3), Assert.Single(curve.Solve(tiny)).Start, 1e-5);
    }

    [Fact]
    public void Solve_FindsPointsOnASteepCurve()
    {
        // The rise from zero to one is too small to see, so the curve is 1.2e308 t(1 - t).
        var steep = Interpolation.CubicHermite([0, 1], [0, 1], [1.2e308, -1.2e308]);
        var root = Math.Sqrt(0.6);
        var found = steep.Solve(1.2e307);
        Assert.Equal(2, found.Length);
        Assert.Equal(0.5 - 0.5 * root, found[0].Start, 1e-15);
        Assert.Equal(0.5 + 0.5 * root, found[1].Start, 1e-15);
        // The samples are scaled up here.
        var small = Interpolation.CubicHermite([0, 1], [0, 1e-290], [1e10, -1e10]);
        Assert.Equal(1e-301, Assert.Single(small.Solve(1e-291)).Start, 1e-316);
    }

    [Fact]
    public void Solve_FindsAKnotExactly()
    {
        var rng = new Pcg64Dxsm(951);
        for (var repeat = 0; repeat < 50; repeat++)
        {
            double[] x = [.. Enumerable.Range(0, 9).Select(i => 1e6 + i + 0.9 * rng.NextDouble())];
            double[] y = [.. x.Select(_ => rng.NextDouble())];
            foreach (var curve in new[]
            {
                Interpolation.Linear(x, y), Interpolation.CubicSpline(x, y), Interpolation.Pchip(x, y),
                Interpolation.Akima(x, y),
            })
            {
                for (var i = 0; i < x.Length; i++)
                {
                    var found = curve.Solve(y[i]);
                    Assert.Contains(new Range<double>(x[i], x[i]), found);
                    Assert.All(found, point => Assert.Equal(y[i], curve.Evaluate(point.Start), 1e-6));
                    Assert.All(found.Zip(found.Skip(1)), pair => Assert.True(pair.First.End < pair.Second.Start));
                }
            }
        }
    }

    [Fact]
    public void Solve_KeepsItsDigitsCloseToAKnotAtZero()
    {
        // The slope is one everywhere. The point is a tiny fraction of each interval.
        double[] knots = [0, 1e300, 2e300, 3e300, 4e300];
        foreach (var curve in new[]
        {
            Interpolation.Linear(knots, knots), Interpolation.CubicSpline(knots, knots),
            Interpolation.Pchip(knots, knots), Interpolation.Akima(knots, knots),
        })
        {
            foreach (var value in new[] { double.Epsilon, 1e-40, 1e-10, 1, 3.5e300 })
            {
                Assert.Equal(value, Assert.Single(curve.Solve(value)).Start, 1e-15 * value);
            }

            Assert.Empty(curve.Solve(-1e-10));
        }

        // The curve falls from the smallest values through zero and then rises far above it.
        var dip = Interpolation.CubicHermite([0, 1], [1e-320, 1], [-1, 0]).Solve(0);
        Assert.Equal(2, dip.Length);
        Assert.Equal(1e-320, dip[0].Start);
        // Apart from the tiny first value, the curve is -t + 5t² - 3t³.
        Assert.Equal((5 - Math.Sqrt(13)) / 6, dip[1].Start, 1e-15);
        // The value loses digits on the scale of the last sample, although the fraction of the interval does not.
        var steep = Interpolation.CubicHermite([0, 1], [0, 1e300], [1e285, 0]);
        Assert.Equal(1e-305, Assert.Single(steep.Solve(1e-20)).Start, 1e-319);
        // The width of the interval overflows. 3t² - 2t³ is 5/32 at t = 1/4.
        var broad = Interpolation.CubicHermite([-1.5e308, 1.5e308], [0, 1], [0, 0]);
        Assert.Equal(-0.75e308, Assert.Single(broad.Solve(0.15625)).Start, 1e293);
        var wide = Interpolation.Linear([-1.7e308, 1.7e308], [-1.7e308, 1.7e308]);
        Assert.Equal(1e-300, Assert.Single(wide.Solve(1e-300)).Start);
    }

    [Fact]
    public void Solve_HasNoPointForAValueThatIsNotFinite()
    {
        double[] x = [0, 1, 2, 3];
        double[] y = [-1, 1, -1, 2];
        foreach (var curve in new[]
        {
            Interpolation.Linear(x, y), Interpolation.CubicSpline(x, y), Interpolation.Pchip(x, y),
            Interpolation.Step(x, y),
            // This curve does not fit in a double between its knots.
            Interpolation.CubicHermite([0, 1e10], [0, 1], [1e300, -1e300]),
        })
        {
            Assert.Empty(curve.Solve(double.NaN));
            Assert.Empty(curve.Solve(double.PositiveInfinity));
            Assert.Empty(curve.Solve(double.NegativeInfinity));
        }

        Assert.Empty(Interpolation.CubicSpline(x, y).Solve(double.MaxValue));
    }
}
