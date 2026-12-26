// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public sealed class InterpolationPeriodicTests
{
    private static readonly double[] s_hours = [0, 5, 7.5, 9, 13, 18, 22, 24];
    private static readonly double[] s_temperatures = [11, 8, 9, 13, 19, 17, 12, 11];

    [Fact]
    public void Queries_RepeatTheSamplesBeyondBothEnds()
    {
        foreach (var curve in Curves(s_hours, s_temperatures))
        {
            // Whole and quarter hours are exact, so the repeated points are too.
            for (var hour = 0.25; hour < 24; hour += 0.25)
            {
                foreach (var day in new[] { -400, -1, 1, 2, 365 })
                {
                    var point = hour + 24 * day;
                    Assert.Equal(curve.Evaluate(hour), curve.Evaluate(point, Extrapolation.Periodic));
                    Assert.Equal(curve.Derivative(hour), curve.Derivative(point, 1, Extrapolation.Periodic));
                    Assert.Equal(curve.Derivative(hour, 2), curve.Derivative(point, 2, Extrapolation.Periodic));
                }
            }
        }
    }

    [Fact]
    public void TheJoin_BelongsToTheStartOfTheNextPeriod()
    {
        // A sawtooth jumps from 5 to 1 at the join. The last knot still has its own value.
        var sawtooth = Interpolation.Linear([1, 2, 3], [1, 2, 5]);
        Assert.Equal(5, sawtooth.Evaluate(3, Extrapolation.Periodic));
        Assert.Equal([1, 1, 1], sawtooth.Evaluate([5, 7, -1], Extrapolation.Periodic));
        Assert.Equal(1, sawtooth.Derivative(5, 1, Extrapolation.Periodic));
        // The nearest double to the repeated point is the last knot, but the point is on the left of the join.
        Assert.Equal(5, sawtooth.Evaluate(Math.BitDecrement(1), Extrapolation.Periodic), 1e-14);
        Assert.Equal(3, sawtooth.Derivative(Math.BitDecrement(1), 1, Extrapolation.Periodic));
        var step = Interpolation.Step([0, 1, 2], [4, 6, 9]);
        Assert.Equal(6, step.Evaluate(-1e-20, Extrapolation.Periodic));
        Assert.Equal(4, step.Evaluate(-2, Extrapolation.Periodic));
        Assert.Equal(9, step.Evaluate(2, Extrapolation.Periodic));
        Assert.Equal(4, step.Evaluate(4, Extrapolation.Periodic));
    }

    // Python's fractions module gives the repeated points.
    [Theory]
    [InlineData(1e300, 0, 24, 0)]
    [InlineData(1e17, 0, 24, 16)]
    [InlineData(1e6, 0.1, 0.7, 0.4000000000832667)]
    [InlineData(-12345.678, 0.1, 0.7, 0.5219999999990884)]
    [InlineData(4000000000.25, -3, 4, 3.25)]
    [InlineData(1.7e308, -1e308, 1.2e308, -5e307)]
    public void Queries_KeepTheirDigitsFarFromTheSamples(double point, double start, double end, double expected)
    {
        var line = Interpolation.Linear([start, end], [start, end]);
        Assert.Equal(expected, line.Evaluate(point, Extrapolation.Periodic), 4e-16 * Math.Max(Math.Abs(start), end));
    }

    [Fact]
    public void Queries_WithoutAPlaceInThePeriodAreNaN()
    {
        foreach (var curve in Curves([0, 1, 2], [3, 4, 3]))
        {
            foreach (var point in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            {
                Assert.Equal(double.NaN, curve.Evaluate(point, Extrapolation.Periodic));
                Assert.Equal(double.NaN, curve.Derivative(point, 1, Extrapolation.Periodic));
                Assert.Equal(double.NaN, curve.Integral(0, point, Extrapolation.Periodic));
            }
        }
    }

    [Fact]
    public void PeriodicSpline_MatchesAHandCalculation()
    {
        // The slopes are 0 at 0, 1 and 2 by symmetry, so the curve is 3t² - 2t³ up and then down.
        var curve = Interpolation.CubicSpline([0, 1, 2], [0, 1, 0], SplineBoundaryCondition.Periodic);
        foreach (var t in new[] { 0, 0.125, 0.25, 0.5, 0.8125, 1 })
        {
            var expected = t * t * (3 - 2 * t);
            Assert.Equal(expected, curve.Evaluate(t), 1e-15);
            Assert.Equal(expected, curve.Evaluate(2 - t), 1e-15);
            Assert.Equal(expected, curve.Evaluate(40 + t, Extrapolation.Periodic), 1e-15);
        }

        Assert.Equal(6, curve.Derivative(0, 2), 1e-14);
        Assert.Equal(6, curve.Derivative(2, 2), 1e-14);
    }

    [Fact]
    public void PeriodicSpline_JoinsItsEndsWithoutACornerOrAChangeInCurvature()
    {
        var curve = Interpolation.CubicSpline(s_hours, s_temperatures, SplineBoundaryCondition.Periodic);
        Assert.Equal(curve.Derivative(0), curve.Derivative(24), 1e-14);
        Assert.Equal(curve.Derivative(0, 2), curve.Derivative(24, 2), 1e-14);
        // Another boundary condition leaves a corner here.
        var natural = Interpolation.CubicSpline(s_hours, s_temperatures, SplineBoundaryCondition.Natural);
        Assert.True(Math.Abs(natural.Derivative(0) - natural.Derivative(24)) > 0.05);
    }

    [Fact]
    public void PeriodicSpline_DoesNotDependOnWhereThePeriodStarts()
    {
        var curve = Interpolation.CubicSpline(s_hours, s_temperatures, SplineBoundaryCondition.Periodic);
        for (var first = 1; first < s_hours.Length - 1; first++)
        {
            double[] x = [.. s_hours[first..^1], .. s_hours[..(first + 1)].Select(hour => hour + 24)];
            double[] y = [.. s_temperatures[first..^1], .. s_temperatures[..(first + 1)]];
            var shifted = Interpolation.CubicSpline(x, y, SplineBoundaryCondition.Periodic);
            for (var hour = -30.0; hour < 60; hour += 0.75)
            {
                Assert.Equal(curve.Evaluate(hour, Extrapolation.Periodic),
                    shifted.Evaluate(hour, Extrapolation.Periodic), 1e-13);
            }
        }
    }

    [Fact]
    public void PeriodicSpline_NeedsEqualFirstAndLastValues()
    {
        Assert.Throws<NumericsArgumentException>("y", () =>
            Interpolation.CubicSpline([0, 1, 2], [0, 1, 1e-300], SplineBoundaryCondition.Periodic));
        Assert.Throws<NumericsArgumentException>(() =>
            Interpolation.CubicSpline([], [], SplineBoundaryCondition.Periodic));
        var flat = Interpolation.CubicSpline([0, 1], [2, 2], SplineBoundaryCondition.Periodic);
        Assert.Equal(2, flat.Evaluate(7.5, Extrapolation.Periodic));
    }

    [Fact]
    public void Integral_CountsEachPeriod()
    {
        // The area is 1/2 on [0, 1] and 2 on [1, 3], so 5/2 for each period.
        var curve = Interpolation.Linear([0, 1, 3], [0, 1, 1]);
        Assert.Equal(2.5 * 4, curve.Integral(0, 12, Extrapolation.Periodic), 1e-14);
        Assert.Equal(2.5 * 7, curve.Integral(-9, 12, Extrapolation.Periodic), 1e-14);
        Assert.Equal(-2.5 * 7, curve.Integral(12, -9, Extrapolation.Periodic), 1e-14);
        Assert.Equal(0.125 + 1, curve.Integral(5, 6.5, Extrapolation.Periodic), 1e-14);
        Assert.Equal(1.5, curve.Integral(4, 5.5, Extrapolation.Periodic), 1e-14);
        Assert.Equal(0.375 + 2 + 2.5 + 0.125, curve.Integral(-2.5, 3.5, Extrapolation.Periodic), 1e-14);
        Assert.Equal(2.5 / 3 * 3e15, curve.Integral(0, 3e15, Extrapolation.Periodic), 1);
        Assert.Equal(double.NaN, curve.Integral(0, 12));
    }

    [Fact]
    public void Integral_KeepsTheDigitsOfANarrowStripBeyondTheSamples()
    {
        // The strip is much narrower than the spacing of doubles at 24, where it repeats.
        foreach (var curve in Curves(s_hours, s_temperatures))
        {
            var height = curve.Evaluate(-1e-20, Extrapolation.Periodic);
            foreach (var width in new[] { 1e-9, 1e-13, 1e-20 })
            {
                Assert.Equal(height, curve.Integral(-width, 0, Extrapolation.Periodic) / width, 1e-8);
            }
        }
    }

    [Fact]
    public void Integral_FitsAlthoughThePeriodOrTheCountDoesNot()
    {
        // The mean height is 1/2.
        var narrow = Interpolation.Linear([0, double.Epsilon], [0, 1]);
        Assert.Equal(0.5, narrow.Integral(0, 1, Extrapolation.Periodic), 1e-15);
        Assert.Equal(5e307, narrow.Integral(0, 1e308, Extrapolation.Periodic), 1e293);
        var tall = Interpolation.Linear([0, 1, 2], [1e308, -1e308, 1e308]);
        Assert.Equal(0, tall.Integral(-1e9, 1e9, Extrapolation.Periodic));
        Assert.Equal(double.PositiveInfinity,
            Interpolation.Linear([0, 1], [1, 2]).Integral(-1.7e308, 1.7e308, Extrapolation.Periodic));
    }

    [Fact]
    public void Queries_OnAnExactAxisDoNotAllocate()
    {
        var curves = Curves(s_hours, s_temperatures);
        double[] points = [24, 48, -24, 30.25, -0.1, 1e9, 12];
        var result = new double[points.Length];
        Run();
        var before = AllocationCounter.Start();
        Run();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Run()
        {
            foreach (var curve in curves)
            {
                curve.Evaluate(points, result, Extrapolation.Periodic);
                curve.Derivative(points, result, 1, Extrapolation.Periodic);
                result[0] = curve.Integral(-100, 1000, Extrapolation.Periodic);
            }
        }
    }

    private static Interpolation[] Curves(double[] x, double[] y) =>
    [
        Interpolation.Linear(x, y),
        Interpolation.Step(x, y),
        Interpolation.CubicSpline(x, y, SplineBoundaryCondition.Periodic),
        Interpolation.CubicSpline(x, y, 0.5, 0.5),
        Interpolation.Pchip(x, y),
        Interpolation.Akima(x, y),
    ];
}
