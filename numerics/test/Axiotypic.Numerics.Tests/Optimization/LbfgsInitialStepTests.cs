// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

public class LbfgsInitialStepTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AShortFirstStepFindsANarrowValley(bool bounded)
    {
        // The loss is level on both sides of a narrow valley, and lower on the far side. The default first step of 1
        // lands there, where the slope is almost zero.
        var (status, point) = Minimize(Loss, [-0.05], new() { InitialStep = 0.01 }, bounded);
        Assert.Equal(SolverStatus.Converged, status);
        Assert.Equal(0.1031, point[0], 1e-4);
        Assert.Equal(-4.26, Loss(point, new double[1]), 0.005);

        static double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var z = (point[0] - 0.1) / 0.05;
            var valley = 5 * Math.Exp(-0.5 * z * z);
            var step = 1 / (1 + Math.Exp(-(point[0] - 0.1) / 0.02));
            gradient[0] = valley * z / 0.05 - 0.5 * step * (1 - step) / 0.02;
            return 1 - 0.5 * step - valley;
        }
    }

    [Theory]
    [InlineData(false, null, 100)]
    [InlineData(true, null, 100)]
    [InlineData(false, 0.5, 0.5)]
    [InlineData(true, 0.5, 0.5)]
    public void TheFirstStepIsTheLargestChangeInAnyParameter(bool bounded, double? initial, double expected)
    {
        // The gradient at the start is (3, -4), so the second parameter changes the most. It starts at 100, which is the
        // default length.
        var points = new List<double[]>();
        _ = Minimize(Loss, [1, 100], new() { InitialStep = initial, MaxEvaluations = 2 }, bounded);
        Assert.Equal(2, points.Count);
        Assert.Equal(1 - 0.75 * expected, points[1][0], 1e-12);
        Assert.Equal(100 + expected, points[1][1], 1e-12);

        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            points.Add(point.ToArray());
            gradient[0] = point[0] + 2;
            gradient[1] = point[1] - 104;
            return 0.5 * (gradient[0] * gradient[0] + gradient[1] * gradient[1]);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSameLengthStartsASearchAgain(bool bounded)
    {
        // The first step is accepted. The next search then fails, so the solver drops the saved pair.
        var points = new List<double>();
        var options = new LbfgsOptions { InitialStep = 0.25, MaxLineSearchEvaluations = 2 };
        var (status, point) = Minimize(Loss, [0], options, bounded);
        Assert.Equal(SolverStatus.Converged, status);
        Assert.Equal(0.3, point[0], 1e-6);
        Assert.Equal(0.25, points[1]);
        Assert.Equal(0.5, points[4]);

        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            points.Add(point[0]);
            gradient[0] = point[0] - 0.3;
            return points.Count is 3 or 4 ? double.NaN : 0.5 * gradient[0] * gradient[0];
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALengthThatWouldRoundAwayIsRaised(bool bounded)
    {
        // Neighboring numbers near 1e10 are about 2e-6 apart.
        var (status, point) = Minimize(Loss, [1e10], new() { InitialStep = 1e-12 }, bounded);
        Assert.Equal(SolverStatus.Converged, status);
        Assert.Equal(1e10 + 3, point[0]);

        static double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            gradient[0] = point[0] - (1e10 + 3);
            return 0.5 * gradient[0] * gradient[0];
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void TheLengthMustBePositiveAndFinite(double initial)
    {
        var options = new LbfgsOptions { InitialStep = initial };
        foreach (var bounded in new[] { false, true })
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
                Minimize((_, _) => throw new InvalidOperationException(), [0], options, bounded));
        }
    }

    private static (SolverStatus Status, double[] Point) Minimize(ObjectiveGradient loss, double[] start,
        LbfgsOptions options, bool bounded)
    {
        if (!bounded)
        {
            var free = Lbfgs.Minimize(loss, start, options);
            return (free.Status, free.Point.ToArray());
        }

        var lower = new double[start.Length];
        var upper = new double[start.Length];
        Array.Fill(lower, -1e12);
        Array.Fill(upper, 1e12);
        var inside = LbfgsB.Minimize(loss, start, lower, upper, options);
        return (inside.Status, inside.Point.ToArray());
    }
}
