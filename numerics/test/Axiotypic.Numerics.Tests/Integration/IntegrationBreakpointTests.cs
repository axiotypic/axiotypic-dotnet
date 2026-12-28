// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

public sealed class IntegrationBreakpointTests
{
    private const double Infinity = double.PositiveInfinity;

    [Theory]
    [InlineData(-Infinity, Infinity)]
    [InlineData(0, Infinity)]
    [InlineData(-Infinity, 3000)]
    [InlineData(0, 3000)]
    [InlineData(Infinity, -Infinity)]
    [InlineData(3000, 0)]
    public void APeakFarFromTheLimitsIsFound(double a, double b)
    {
        // Both limits are at least 1,000 standard deviations from the mean. The rule misses the peak without a breakpoint.
        var density = NormalDensity(1000, 1);
        Assert.Equal(0, Integrate.GaussKronrod(density, a, b).Value, 1e-9);
        var result = Integrate.GaussKronrod(density, a, b, At(1000));
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(a < b ? 1 : -1, result.Value, 1e-9);
    }

    [Theory]
    [InlineData(-5, 45)]
    [InlineData(-300, 700)]
    [InlineData(200, 700)]
    public void EveryPeakWithABreakpointIsFound(double first, double second)
    {
        // Each peak holds half of the integral.
        var one = NormalDensity(first, 1);
        var other = NormalDensity(second, 1);
        var result = Integrate.GaussKronrod(x => 0.5 * (one(x) + other(x)), -Infinity, Infinity, At(first, second));
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(1, result.Value, 1e-9);
    }

    [Fact]
    public void BreakpointsOnBothSidesFindAPeakNarrowerThanTheNodeSpacing()
    {
        // The first node of a tail is 0.004 from its start, or 43 of these standard deviations. The two outer points
        // are ten deviations from the mean, so the finite intervals between them have the scale of the peak.
        const double deviation = 1e-4;
        var density = NormalDensity(1000, deviation);
        Assert.Equal(0, Integrate.GaussKronrod(density, -Infinity, Infinity, At(1000)).Value, 1e-9);
        var result = Integrate.GaussKronrod(density, -Infinity, Infinity,
            At(1000 - 10 * deviation, 1000, 1000 + 10 * deviation));
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(1, result.Value, 1e-9);
    }

    [Fact]
    public void ABreakpointAtEachJumpNeedsNoFurtherSplit()
    {
        // 0.3 × 1 + 0.4 × 5 + 0.3 × (-2)
        static double Steps(double x) => x < 0.3 ? 1 : x < 0.7 ? 5 : -2;
        var result = Integrate.GaussKronrod(Steps, 0, 1, At(0.3, 0.7));
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(1.7, result.Value, 1e-14);
        Assert.Equal(45, result.Evaluations);
        Assert.Equal(3, result.Subintervals);
        Assert.True(Integrate.GaussKronrod(Steps, 0, 1).Evaluations > 1000);
    }

    [Fact]
    public void TheIntegrandIsNeverSampledAtABreakpoint()
    {
        double[] points = [-1, 0, 0.3, 2];
        var result = Integrate.GaussKronrod(x =>
        {
            Assert.DoesNotContain(x, points);
            return Math.Exp(-x * x) * Math.Log(Math.Abs(x));
        }, -Infinity, Infinity, At(points));
        Assert.True(result.Converged, result.ToString());
        // -√π (γ + 2 ln 2) / 2
        Assert.Equal(-1.740115453456631, result.Value, 1e-9);
    }

    [Theory]
    [InlineData(new[] { 0.7, 0.3 })]
    [InlineData(new[] { 0.3, 0.7, 0.3, 0.7, 0.7 })]
    [InlineData(new[] { 0, 0.3, 0.7, 1 })]
    [InlineData(new[] { -5, 0.3, 0.7, 9 })]
    [InlineData(new[] { -Infinity, 0.7, 0.3, Infinity })]
    public void OrderRepeatsAndPointsOutsideTheRangeDoNotMatter(double[] points)
    {
        static double Corners(double x) => Math.Exp(x) + Math.Abs(x - 0.3) + Math.Abs(x - 0.7);
        var expected = Integrate.GaussKronrod(Corners, 0, 1, At(0.3, 0.7));
        Assert.Equal(expected, Integrate.GaussKronrod(Corners, 0, 1, At(points)));
        Assert.Equal(expected with { Value = -expected.Value }, Integrate.GaussKronrod(Corners, 1, 0, At(points)));
        Assert.Equal(3, expected.Subintervals);
        // e - 1 + 2 × (0.3² + 0.7²) / 2
        Assert.Equal(Math.E - 1 + 0.58, expected.Value, 1e-12);
    }

    [Fact]
    public void ZeroIsTheBreakpointOfTheWholeLineByDefault()
    {
        static double Decay(double x) => Math.Exp(-(x - 2) * (x - 2));
        Assert.Equal(Integrate.GaussKronrod(Decay, -Infinity, Infinity),
            Integrate.GaussKronrod(Decay, -Infinity, Infinity, At(0)));
        Assert.Equal(Integrate.GaussKronrod(Decay, 0, 3), Integrate.GaussKronrod(Decay, 0, 3, At()));
    }

    [Fact]
    public void PointsTooCloseForTheRuleAreLeftOut()
    {
        static double Step(double x) => x < 0.3 ? 1 : 2;
        var expected = Integrate.GaussKronrod(Step, 0, 1, At(0.3));
        Assert.Equal(1.7, expected.Value, 1e-14);
        Assert.Equal(expected, Integrate.GaussKronrod(Step, 0, 1, At(0.3, Math.BitIncrement(0.3))));
        Assert.Equal(expected, Integrate.GaussKronrod(Step, 0, 1, At(double.Epsilon, 0.3, Math.BitDecrement(1))));

        // No point can stay here, so the range is the only interval.
        var narrow = Integrate.GaussKronrod(_ => 1, 1, 1 + 128 * DoubleConstants.MachineEpsilon,
            At(1 + 64 * DoubleConstants.MachineEpsilon));
        Assert.True(narrow.Converged, narrow.ToString());
        Assert.Equal(1, narrow.Subintervals);
    }

    [Theory]
    [InlineData(3, 1000, IntegrationStatus.IntervalLimit, 0)]
    [InlineData(1000, 59, IntegrationStatus.EvaluationLimit, 0)]
    [InlineData(4, 1000, IntegrationStatus.IntervalLimit, 60)]
    [InlineData(1000, 60, IntegrationStatus.EvaluationLimit, 60)]
    public void WorkLimitsCountTheFirstIntervals(int intervals, int budget, IntegrationStatus status, int evaluations)
    {
        var calls = 0;
        var result = Integrate.GaussKronrod(x =>
        {
            calls++;
            return Math.Sin(1000 * x);
        }, 0, 1, At(0.2, 0.4, 0.6) with { MaxIntervals = intervals, MaxEvaluations = budget });
        Assert.Equal(status, result.Status);
        Assert.Equal(evaluations, result.Evaluations);
        Assert.Equal(calls, result.Evaluations);
        Assert.Equal(evaluations / 15, result.Subintervals);
        Assert.Equal(evaluations == 0, double.IsNaN(result.Value));
    }

    [Theory]
    [InlineData(false, true, 1e-10)]
    [InlineData(true, false, 1e-10)]
    [InlineData(true, true, 1e-10)]
    [InlineData(false, true, 0)]
    [InlineData(true, false, 0)]
    [InlineData(true, true, 0)]
    public void AnIntervalTooNarrowToSplitLeavesTheOthersToBeChecked(bool hasBelow, bool hasAbove, double absolute)
    {
        // The interval from 1 to 1 + width holds the rule and a jump, but its halves do not hold the rule. The first
        // nodes barely touch the peak on either side of it. Each peak integrates to 1. The solver can come to the narrow
        // interval before or after the others, so try it at each end of the range and in the middle.
        const double width = 128 * DoubleConstants.MachineEpsilon;
        var below = NormalDensity(0.63, 0.01);
        var above = NormalDensity(1.37, 0.01);
        var result = Integrate.GaussKronrod(x => x < 1 ? below(x) : x > 1 + width ? above(x) : x > 1 + 0.3 * width ? 1 : 0,
            hasBelow ? -9 : 1, hasAbove ? 11 : 1 + width, At(1, 1 + width) with { AbsoluteTolerance = absolute });
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(hasBelow && hasAbove ? 2 : 1, result.Value, 1e-9);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AnIntervalTooNarrowToSplitDoesNotStopTheOthers(int shape)
    {
        // The interval from 1 to 1 + 2w holds the rule, and its halves do not. It has the larger error, and that error is
        // within the tolerance. The two errors together are not, so the solver must split the interval from 0 to 1.
        var w = Math.ScaleB(1, -46);
        Func<double, double> narrow = shape switch
        {
            0 => x => x > 1 + w ? 5000 : 0,
            1 => x => x > 1 + w ? 1e4 * (x - 1 - w) / w : 0,
            _ => x => 3200 / Math.Sqrt((x - 1) / (2 * w)),
        };
        var alone = Integrate.GaussKronrod(narrow, 1, 1 + 2 * w);
        Assert.Equal(15, alone.Evaluations);
        Assert.InRange(alone.EstimatedAbsoluteError, 7e-11, 9e-11);
        var result = Integrate.GaussKronrod(x => x < 1 ? 0.01 * Math.Pow(x, 14) : narrow(x), 0, 1 + 2 * w, At(1));
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(3, result.Subintervals);
        Assert.Equal(0.01 / 15 + alone.Value, result.Value, 1e-14);
    }

    [Theory]
    [InlineData(1e308, 1e308, -1e308)]
    [InlineData(1e308, -1e308, 1e308)]
    [InlineData(-1e308, 1e308, 1e308)]
    public void FirstIntervalsThatOverflowOnTheWayToAFiniteIntegralDoNotFail(double first, double second, double third)
    {
        var result = Integrate.GaussKronrod(x => x < 1 ? first : x < 2 ? second : third, 0, 3, At(1, 2));
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(1, result.Value / 1e308, 1e-13);
        Assert.Equal(45, result.Evaluations);
    }

    [Theory]
    [InlineData(double.Epsilon, 0)]
    [InlineData(0, 1e-10)]
    public void AnIntegralLostToUnderflowDoesNotConverge(double absolute, double relative)
    {
        // The integral is 100 times the smallest double. Each of the 256 intervals holds less than half of that double,
        // so each part rounds to zero.
        const double integral = 100 * double.Epsilon;
        var options = At([.. Enumerable.Range(1, 255).Select(i => i / 256.0)]) with
        {
            AbsoluteTolerance = absolute,
            RelativeTolerance = relative,
        };
        var result = Integrate.GaussKronrod(_ => integral, 0, 1, options);
        Assert.Equal(IntegrationStatus.RoundoffLimit, result.Status);
        Assert.InRange(result.EstimatedAbsoluteError, Math.Abs(integral - result.Value), 1e-320);

        // Zero loses nothing.
        var zero = Integrate.GaussKronrod(_ => 0, 0, 1, options);
        Assert.True(zero.Converged, zero.ToString());
        Assert.Equal(0, zero.EstimatedAbsoluteError);
    }

    [Fact]
    public void PointsBesideTheGapBetweenTwoPeaksFindBothSidesOfEach()
    {
        // The first nodes between the peaks are 17 standard deviations from each. The tails hold the outer halves.
        var one = NormalDensity(0, 1);
        var other = NormalDensity(4000, 1);
        double Density(double x) => 0.5 * (one(x) + other(x));
        Assert.Equal(0.5, Integrate.GaussKronrod(Density, -Infinity, Infinity, At(0, 4000)).Value, 1e-9);
        var result = Integrate.GaussKronrod(Density, -Infinity, Infinity, At(0, 10, 3990, 4000));
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(1, result.Value, 1e-9);
    }

    [Fact]
    public void ATailCannotStartWhereTheNodesRoundToTheBreakpoint()
    {
        var result = Integrate.GaussKronrod(x => Math.Exp(-Math.Abs(x)), -Infinity, Infinity, At(1e16));
        Assert.Equal(IntegrationStatus.RoundoffLimit, result.Status);
        Assert.True(double.IsNaN(result.Value));
    }

    [Fact]
    public void AVeryWideRangeDoesNotOverflow()
    {
        var result = Integrate.GaussKronrod(_ => 1e-308, -1e308, 1e308, At(-9e307, 1, 9e307));
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(2, result.Value, 1e-13);
    }

    [Fact]
    public void TheSolverKeepsItsOwnCopyOfTheBreakpoints()
    {
        static double Step(double x) => x < 0.3 ? 1 : 2;
        double[] points = [0.8, 0.3];
        var expected = Integrate.GaussKronrod(Step, 0, 1, At(points));
        Assert.Equal([0.8, 0.3], points);
        var changed = Integrate.GaussKronrod(x =>
        {
            Array.Fill(points, double.NaN);
            return Step(x);
        }, 0, 1, At(points));
        Assert.Equal(expected, changed);
    }

    [Fact]
    public void ANotANumberBreakpointIsRefusedBeforeEvaluation()
    {
        static double Never(double _) => throw new InvalidOperationException();
        Assert.Throws<ArgumentOutOfRangeException>("options",
            () => Integrate.GaussKronrod(Never, 0, 1, At(0.5, double.NaN)));
        Assert.Throws<ArgumentOutOfRangeException>("options",
            () => Integrate.GaussKronrod(Never, 1, 1, At(double.NaN)));
    }

    private static IntegrationOptions At(params double[] points) => new() { Breakpoints = points };

    private static Func<double, double> NormalDensity(double mean, double deviation) => x =>
    {
        var z = (x - mean) / deviation;
        return Math.Exp(-0.5 * z * z) / (deviation * Math.Sqrt(2 * Math.PI));
    };
}
