// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

public sealed class AdaptiveIntegrationTests
{
    [Fact]
    public void OneKronrodPanelIsExactThroughDegreeTwentyThree()
    {
        for (var degree = 0; degree <= 23; degree++)
        {
            var result = Integrate.GaussKronrod(x => Math.Pow(x, degree), 0, 1,
                new() { AbsoluteTolerance = 1, MaxIntervals = 1 });
            Assert.Equal(1.0 / (degree + 1), result.Value, 1e-15);
            Assert.Equal(15, result.Evaluations);
            Assert.Equal(1, result.Subintervals);
            Assert.True(result.Converged);
        }
    }

    [Fact]
    public void TighterToleranceRefinesTheLargestErrorAndReducesTheEstimate()
    {
        var loose = Integrate.GaussKronrod(Math.Sqrt, 0, 1,
            new() { AbsoluteTolerance = 1e-4, RelativeTolerance = 0 });
        var tight = Integrate.GaussKronrod(Math.Sqrt, 0, 1,
            new() { AbsoluteTolerance = 0, RelativeTolerance = 1e-12 });
        Assert.True(loose.Converged);
        Assert.True(tight.Converged);
        Assert.InRange(loose.EstimatedAbsoluteError, 0, 1e-4);
        Assert.InRange(tight.EstimatedAbsoluteError, 0, 1e-12 * tight.Value);
        Assert.True(tight.Evaluations > loose.Evaluations);
        Assert.True(tight.EstimatedAbsoluteError < loose.EstimatedAbsoluteError);
        Assert.True(Math.Abs(tight.Value - 2.0 / 3) < Math.Abs(loose.Value - 2.0 / 3));
        Assert.InRange(tight.Subintervals, 2, 50);
    }

    [Theory]
    [InlineData(1, 1000, 1, IntegrationStatus.IntervalLimit)]
    [InlineData(2, 1000, 2, IntegrationStatus.IntervalLimit)]
    [InlineData(100, 15, 1, IntegrationStatus.EvaluationLimit)]
    [InlineData(100, 44, 1, IntegrationStatus.EvaluationLimit)]
    [InlineData(100, 45, 2, IntegrationStatus.EvaluationLimit)]
    [InlineData(100, 74, 2, IntegrationStatus.EvaluationLimit)]
    public void WorkLimitsReturnTheLastCompleteEstimate(int intervals, int budget, int panels, IntegrationStatus status)
    {
        var calls = 0;
        var result = Integrate.GaussKronrod(x =>
        {
            calls++;
            return Math.Sqrt(x);
        }, 0, 1, new() { MaxIntervals = intervals, MaxEvaluations = budget });

        Assert.Equal(status, result.Status);
        Assert.False(result.Converged);
        Assert.Equal(panels, result.Subintervals);
        Assert.Equal(15 * (2 * panels - 1), result.Evaluations);
        Assert.Equal(calls, result.Evaluations);
        Assert.InRange(result.Value, 0.666, 0.667);
        Assert.True(result.EstimatedAbsoluteError > 1e-10);
    }

    [Fact]
    public void InsufficientInitialBudgetAvoidsPartialEstimates()
    {
        static double Never(double _) => throw new InvalidOperationException();

        var finite = Integrate.GaussKronrod(Never, 0, 1, new() { MaxEvaluations = 14 });
        var tails = Integrate.GaussKronrod(Never, double.NegativeInfinity, double.PositiveInfinity,
            new() { MaxEvaluations = 29 });
        foreach (var result in new[] { finite, tails })
        {
            Assert.Equal(IntegrationStatus.EvaluationLimit, result.Status);
            Assert.Equal(0, result.Evaluations);
            Assert.True(double.IsNaN(result.Value));
            Assert.True(double.IsNaN(result.EstimatedAbsoluteError));
        }

        var limited = Integrate.GaussKronrod(Never, double.NegativeInfinity, double.PositiveInfinity,
            new() { MaxIntervals = 1 });
        Assert.Equal(IntegrationStatus.IntervalLimit, limited.Status);
    }

    [Fact]
    public void DivergentOddFunctionCannotCancelAcrossTails()
    {
        var result = Integrate.GaussKronrod(x => x, double.NegativeInfinity, double.PositiveInfinity,
            new() { MaxIntervals = 6 });
        Assert.Equal(IntegrationStatus.IntervalLimit, result.Status);
        Assert.True(result.EstimatedAbsoluteError > 1);
    }

    [Theory]
    [InlineData(double.NegativeInfinity, double.PositiveInfinity, 25, 1)]
    [InlineData(double.NegativeInfinity, double.PositiveInfinity, 30, 1)]
    [InlineData(double.NegativeInfinity, double.PositiveInfinity, -30, 1)]
    [InlineData(0, double.PositiveInfinity, 30, 1)]
    [InlineData(0, 10, 0.37, 0.01)]
    [InlineData(10, 0, 0.37, 0.01)]
    public void APeakThatTheFirstRulesBarelyTouchIsNotTakenForZero(double a, double b, double mean, double deviation)
    {
        // The first estimate is below 1e-13, and so is its error, although the integral is 1. The range leaves out
        // less than 1e-190 of the density.
        var result = Integrate.GaussKronrod(NormalDensity(mean, deviation), a, b);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(a < b ? 1 : -1, result.Value, 1e-9);
    }

    [Theory]
    [InlineData(25, 25)]
    [InlineData(30, 30)]
    [InlineData(25, 30)]
    [InlineData(30, 25)]
    [InlineData(10, 30)]
    [InlineData(30, 10)]
    public void APeakInEachTailIsFound(double left, double right)
    {
        // Each peak holds half of the integral, so a result of 0.5 means that one tail was accepted unchecked.
        var below = NormalDensity(-left, 1);
        var above = NormalDensity(right, 1);
        var result = Integrate.GaussKronrod(x => 0.5 * (below(x) + above(x)), double.NegativeInfinity,
            double.PositiveInfinity);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(1, result.Value, 1e-9);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void AnUnresolvedTailIsSplitEvenIfTheOtherTailHasTheLargerError(int side)
    {
        // The mapped integrand of the smooth tail is 1 everywhere. Its error is only the rounding floor, about 1e-14,
        // but the first error of the tail with the peak is smaller still, about 1e-28. Each tail integrates to 1.
        var peak = NormalDensity(25, 1);
        var result = Integrate.GaussKronrod(x => side * x > 0 ? peak(side * x) : Math.Pow(1 + Math.Abs(x), -2),
            double.NegativeInfinity, double.PositiveInfinity);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(2, result.Value, 1e-9);
    }

    [Fact]
    public void TwoUnresolvedTailsDoNotConvergeWhenOnlyOneCanBeSplit()
    {
        var below = NormalDensity(-30, 1);
        var above = NormalDensity(30, 1);
        var result = Integrate.GaussKronrod(x => below(x) + above(x), double.NegativeInfinity, double.PositiveInfinity,
            new() { AbsoluteTolerance = 10, MaxIntervals = 3 });
        Assert.Equal(IntegrationStatus.IntervalLimit, result.Status);
        Assert.Equal(3, result.Subintervals);
        Assert.Equal(60, result.Evaluations);
    }

    [Theory]
    [InlineData(1, 1000, IntegrationStatus.IntervalLimit)]
    [InlineData(1000, 15, IntegrationStatus.EvaluationLimit)]
    public void AnUnresolvedFirstEstimateDoesNotConvergeWhenNoWorkIsLeft(int intervals, int budget,
        IntegrationStatus status)
    {
        var result = Integrate.GaussKronrod(NormalDensity(0.37, 0.01), 0, 10,
            new() { MaxIntervals = intervals, MaxEvaluations = budget });
        Assert.Equal(status, result.Status);
        Assert.Equal(15, result.Evaluations);
        Assert.InRange(result.EstimatedAbsoluteError, 0, 1e-10);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0.3)]
    [InlineData(1000)]
    public void RoundingInTheSamplesDoesNotCountAsAnUnresolvedEstimate(double constant)
    {
        // The samples differ from the constant only by rounding, so both rules give it to the last digits.
        var result = Integrate.GaussKronrod(x => x + constant - x, 0, 7);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(15, result.Evaluations);
        Assert.Equal(7 * constant, result.Value, 1e-14 * constant);
    }

    [Fact]
    public void AnUnresolvedEstimateConvergesWhereTheRangeIsTooNarrowToSplit()
    {
        // This range holds the rule, and its halves do not.
        const double width = 128 * DoubleConstants.MachineEpsilon;
        var result = Integrate.GaussKronrod(x => x > 1 + 0.3 * width ? 1 : 0, 1, 1 + width);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(15, result.Evaluations);
        Assert.Equal(0.7 * width, result.Value, result.EstimatedAbsoluteError);
    }

    [Fact]
    public void ASplitThatFailsCallsNothing()
    {
        // Doubles are twice as far apart above 1 as below it. The lower half holds the rule, and the upper half does not.
        const double half = 90 * DoubleConstants.MachineEpsilon;
        var result = Integrate.GaussKronrod(x => x > 1 ? 1 : 0, 1 - half, 1 + half);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(15, result.Evaluations);
        Assert.Equal(15, Integrate.GaussKronrod(x => x, 1 - half, 1).Evaluations);
        Assert.Equal(IntegrationStatus.RoundoffLimit,
            Integrate.GaussKronrod(x => x, 1 + half / 2, 1 + half).Status);
    }

    [Fact]
    public void APanelTooNarrowToSplitDoesNotStopTheOthers()
    {
        // The panel beside the singularity ends too narrow to split. Its error is within this tolerance, but not within
        // the smaller one, which even extrapolation cannot reach.
        static double Singular(double x) => Math.Pow(x - 1, -0.3);
        var options = new IntegrationOptions { AbsoluteTolerance = 1.172e-10, RelativeTolerance = 0 };
        var result = Integrate.GaussKronrod(Singular, 1, 2, options);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(1 / 0.7, result.Value, 1.172e-10);
        var strict = Integrate.GaussKronrod(Singular, 1, 2, options with { AbsoluteTolerance = 1e-16 });
        Assert.Equal(IntegrationStatus.RoundoffLimit, strict.Status);
        Assert.Equal(1 / 0.7, strict.Value, strict.EstimatedAbsoluteError);
        // More splits cannot help once the error of that panel alone is over the tolerance.
        Assert.InRange(strict.Evaluations, 15, result.Evaluations - 1);
    }

    [Fact]
    public void SlowNegativeTailConvergesAtDefaultTolerance()
    {
        var result = Integrate.GaussKronrod(x => Math.Pow(-x, -1.1), double.NegativeInfinity, -1);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(10, result.Value, 1e-9);
        Assert.InRange(result.EstimatedAbsoluteError, 0, 1e-9);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SmallOscillationsOnASmoothBackgroundAreResolvedBeforeTestingRoundoff(bool quadratic)
    {
        var result = Integrate.GaussKronrod(x => (quadratic ? x * x : 1) + 1e-6 * Math.Sin(1000 * x), 0, 1);
        var expected = (quadratic ? 1.0 / 3 : 1) + 1e-9 * (1 - Math.Cos(1000));
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(expected, result.Value, 1e-10);
        Assert.InRange(result.EstimatedAbsoluteError, 0, 1e-10);
    }

    [Fact]
    public void ReportsRoundoffForUnrealisticTolerance()
    {
        var result = Integrate.GaussKronrod(_ => 1, 0, 1,
            new() { AbsoluteTolerance = 1e-30, RelativeTolerance = 0 });
        Assert.Equal(IntegrationStatus.RoundoffLimit, result.Status);
        Assert.InRange(result.EstimatedAbsoluteError, 1e-15, 1e-13);
        Assert.Equal(1, result.Value, 1e-15);
    }

    [Theory]
    [InlineData(0, 1, 1e-10, 2048, 1_000_000, IntegrationStatus.Converged)]
    [InlineData(0, 1, 1e-300, 5, 1_000_000, IntegrationStatus.IntervalLimit)]
    [InlineData(0, 1, 1e-300, 2048, 135, IntegrationStatus.EvaluationLimit)]
    [InlineData(0, 1, 1e-300, 2048, 1_000_000, IntegrationStatus.RoundoffLimit)]
    // Panels an eighth as wide as this interval hold the rule, and their halves do not.
    [InlineData(1, 1024 * DoubleConstants.MachineEpsilon, 1e-300, 2048, 1_000_000, IntegrationStatus.RoundoffLimit)]
    public void PanelsThatWereSplitLeaveNoErrorInTheResult(double a, double width, double tolerance, int intervals,
        int budget, IntegrationStatus status)
    {
        var options = new IntegrationOptions
        {
            AbsoluteTolerance = tolerance,
            RelativeTolerance = 0,
            MaxIntervals = intervals,
            MaxEvaluations = budget,
        };
        var result = Integrate.GaussKronrod(x => 1 + Spike((x - a) / width), a, a + width, options);
        Assert.Equal(status, result.Status);
        Assert.Equal(width, result.Value, 1e-13 * width);
        // Rounding alone gives each panel an error of 50 machine epsilons times its integral.
        Assert.InRange(result.EstimatedAbsoluteError, 1e-14 * width, 2e-14 * width);
    }

    [Fact]
    public void TailPanelsThatWereSplitLeaveNoErrorInTheResult()
    {
        var result = Integrate.GaussKronrod(x => Math.Exp(-x) + Spike(x / (1 + x)), 0, double.PositiveInfinity);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(1, result.Value, 1e-10);
        Assert.InRange(result.EstimatedAbsoluteError, 1e-15, 1e-10);
    }

    [Fact]
    public void PanelsThatOverflowOnTheWayToAFiniteIntegralDoNotFail()
    {
        // The positive panels together pass the largest double. The negative ones bring the total back.
        var sloped = Integrate.GaussKronrod(x => (x - 1.55 + (0.01 * Math.Sin(12 * x))) * 6e307, 0, 4);
        Assert.True(sloped.Converged, sloped.ToString());
        Assert.Equal(1, sloped.Value / 1.0808200721697345e308, 1e-10);

        // The panels of this one fit. While it splits them, the running total passes the largest double.
        var stepped = Integrate.GaussKronrod(x => (Math.Sin(3 * x) + (x > 1.3 ? 1 : 0)) * 6.46e307, 0, 4);
        Assert.True(stepped.Converged, stepped.ToString());
        Assert.Equal((((1 - Math.Cos(12)) / 3) + 2.7) * 6.46, stepped.Value / 1e307, 1e-6);
    }

    [Fact]
    public void AnIntegralAboveTheLargestDoubleIsNotFinite()
    {
        // The first estimate is 1.74e308, which fits. The integral is 1.87e308, which does not.
        var result = Integrate.GaussKronrod(x => x > 1.19 ? 6.66e307 : 0, 0, 4);
        Assert.Equal(IntegrationStatus.NonFiniteValue, result.Status);
        Assert.InRange(result.Evaluations, 16, int.MaxValue);
    }

    private static Func<double, double> NormalDensity(double mean, double deviation) => x =>
    {
        var z = (x - mean) / deviation;
        return Math.Exp(-0.5 * z * z) / (deviation * Math.Sqrt(2 * Math.PI));
    };

    // The centers of the first panels to be split. Single points do not change the integral.
    private static double Spike(double position) => position switch
    {
        0.5 => 1e40,
        0.25 => 1e33,
        0.125 => 1e25,
        0.75 => 3e20,
        _ => 0,
    };

    [Fact]
    public void CannotFitAnInteriorRuleBetweenAdjacentNumbers()
    {
        var result = Integrate.GaussKronrod(_ => throw new InvalidOperationException(), 1, Math.BitIncrement(1));
        Assert.Equal(IntegrationStatus.RoundoffLimit, result.Status);
        Assert.Equal(0, result.Evaluations);
        Assert.True(double.IsNaN(result.Value));
    }

    [Fact]
    public void TransformedTailsNeverEvaluateARoundedEndpoint()
    {
        var result = Integrate.GaussKronrod(x =>
        {
            Assert.True(x > 1e16);
            return 0;
        }, 1e16, double.PositiveInfinity);
        Assert.Equal(IntegrationStatus.RoundoffLimit, result.Status);
        Assert.Equal(0, result.Evaluations);
    }

    [Fact]
    public void DivergentTailStopsBeforePassingInfinityToTheIntegrand()
    {
        var result = Integrate.GaussKronrod(x =>
        {
            Assert.True(double.IsFinite(x) && x > 1);
            return 1 / x;
        }, 1, double.PositiveInfinity, new() { MaxIntervals = 2048 });
        Assert.Equal(IntegrationStatus.RoundoffLimit, result.Status);
        Assert.True(double.IsFinite(result.Value));
        Assert.True(result.EstimatedAbsoluteError > 1e-10);
    }

    [Fact]
    public void SubnormalWidthKeepsTheLastBitWhenTheHalfWidthRounds()
    {
        const double width = 513 * double.Epsilon;
        var result = Integrate.GaussKronrod(_ => 1e308, 0, width);
        Assert.True(result.Converged);
        Assert.Equal(width * 1e308, result.Value, 1e-27);
    }

    [Fact]
    public void NeverSamplesTheEndpointsOfAFiniteInterval()
    {
        var result = Integrate.GaussKronrod(x =>
        {
            Assert.True(x > 0 && x < 1);
            return Math.Log(x);
        }, 0, 1);
        Assert.True(result.Converged);
        Assert.Equal(-1, result.Value, 1e-10);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(31)]
    public void StopsImmediatelyOnInvalidValuesIncludingDuringRefinement(int invalidCall)
    {
        var calls = 0;
        var result = Integrate.GaussKronrod(x => ++calls == invalidCall ? double.NaN : Math.Sqrt(x), 0, 1);
        Assert.Equal(IntegrationStatus.NonFiniteValue, result.Status);
        Assert.Equal(invalidCall, result.Evaluations);
        Assert.Equal(calls, result.Evaluations);
        Assert.False(result.Converged);
        Assert.True(double.IsNaN(result.Value));
    }

    [Fact]
    public void CallbackExceptionsPropagate()
    {
        var error = new ArithmeticException();
        Assert.Same(error, Assert.Throws<ArithmeticException>(() =>
            Integrate.GaussKronrod(_ => throw error, 0, 1)));
    }

    [Theory]
    [InlineData(-1e308, 1e308, 1e-308, 2)]
    [InlineData(0, 1e-300, 1.5e308, 1.5e8)]
    [InlineData(0, 1e308, 1e-310, 0.01)]
    public void AvoidsSpuriousOverflowAndUnderflow(double a, double b, double y, double expected)
    {
        var result = Integrate.GaussKronrod(_ => y, a, b);
        Assert.True(result.Converged);
        Assert.Equal(expected, result.Value, 1e-13 * expected);
        Assert.Equal(expected, Integrate.GaussLegendre(_ => y, a, b), 1e-13 * expected);
        Assert.Equal(expected, Integrate.Simpson(_ => y, a, b).Value, 1e-13 * expected);
        Assert.Equal(expected, Integrate.Trapezoid(_ => y, a, b).Value, 1e-13 * expected);
    }

    [Fact]
    public void RejectsInvalidInputsBeforeEvaluation()
    {
        static double Never(double _) => throw new InvalidOperationException();

        Assert.Throws<ArgumentNullException>(() => Integrate.GaussKronrod(null!, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Integrate.GaussKronrod(Never, double.NaN, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Integrate.GaussKronrod(Never, 0, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Integrate.GaussKronrod(Never, double.PositiveInfinity, double.PositiveInfinity));
        IntegrationOptions[] invalid =
        [
            new() { AbsoluteTolerance = -1 },
            new() { RelativeTolerance = -1 },
            new() { RelativeTolerance = double.PositiveInfinity },
            new() { AbsoluteTolerance = double.NaN },
            new() { AbsoluteTolerance = 0, RelativeTolerance = 0 },
            new() { MaxIntervals = 0 },
            new() { MaxEvaluations = -1 },
        ];
        foreach (var option in invalid)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Integrate.GaussKronrod(Never, 0, 1, option));
        }
    }
}
