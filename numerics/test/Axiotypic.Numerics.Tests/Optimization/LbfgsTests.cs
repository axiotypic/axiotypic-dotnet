// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics.Optimization;

public sealed class LbfgsTests
{
    [Fact]
    public void SubnormalLinearSlopeCannotPassTheCurvatureTest()
    {
        var fit = Lbfgs.Minimize(Linear, [0], new() { GradientTolerance = 0, MaxLineSearchEvaluations = 3 });
        Assert.Equal(SolverStatus.LineSearchFailed, fit.Status);
        Assert.Equal(0, fit.Iterations);
        Assert.Equal(4, fit.Evaluations);

        static double Linear(ReadOnlySpan<double> point, Span<double> gradient)
        {
            gradient[0] = -double.Epsilon;
            return -double.Epsilon * point[0];
        }
    }

    [Fact]
    public void TinyNegativeSlopeKeepsTheOvershootAsTheFarEndOfTheBracket()
    {
        const double slope = -1e-300;
        const double overshoot = 1e-60;
        var bracket = new WolfeBracket(0, 0, slope, 1, double.PositiveInfinity, overshoot);
        Assert.Null(bracket.Advance(double.PositiveInfinity, double.NaN, double.NaN));
        var low = bracket.Step;

        // The derivative still points toward the overshoot even though its
        // product with the remaining distance rounds to negative zero.
        Assert.Null(bracket.Advance(0, slope, -slope));
        Assert.True(low < bracket.Step && bracket.Step < overshoot);
    }

    [Fact]
    public void LargeStepPreservesTheRequiredDecreaseForATinySlope()
    {
        // At x = 0 the gradient vanishes, but the two endpoints have the same loss.
        // The minimum of t²(t - 1) on [0, 1] is at 2/3.
        var start = Math.ScaleB(1, 1020);
        var fit = Lbfgs.Minimize(Loss, [start], new() { GradientTolerance = 0, MaxLineSearchEvaluations = 1 });
        Assert.Equal(SolverStatus.LineSearchFailed, fit.Status);
        Assert.Equal(start, fit.Point.Span[0]);

        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var t = point[0] / start;
            gradient[0] = double.Epsilon * (t * (3 * t - 2));
            return (double.Epsilon * start) * (t * t * (t - 1));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1e-6)]
    public void InitialPointMeetingToleranceNeedsOneCallAndNoStep(double start)
    {
        var result = Lbfgs.Minimize(Sphere, [start, -start], new() { MaxEvaluations = 1 });
        Assert.True(result.Converged);
        Assert.Equal(0, result.Iterations);
        Assert.Equal(1, result.Evaluations);
        Assert.Equal(start, result.GradientNorm);
        Assert.Equal(start * start, result.Value);
    }

    [Fact]
    public void ResultOwnsThePointAndCountsOnlyAcceptedStepsAsIterations()
    {
        double[] start = [0];
        var calls = 0;
        var result = Lbfgs.Minimize(Objective, start, new() { MaxIterations = 2, MaxEvaluations = 3 });
        Assert.Equal(0, start[0]);
        start[0] = -1;
        Assert.Equal(4, result.Point.Span[0]);
        Assert.Equal(0, result.Value);
        Assert.Equal(0, result.GradientNorm);
        Assert.True(result.Converged);
        Assert.Equal(2, result.Iterations);
        Assert.Equal(3, result.Evaluations);
        Assert.Equal(calls, result.Evaluations);

        double Objective(ReadOnlySpan<double> x, Span<double> gradient)
        {
            calls++;
            gradient[0] = x[0] - 4;
            return 0.5 * gradient[0] * gradient[0];
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(10)]
    public void CorrectionHistoryWrapsOnAnIllConditionedDiagonalQuadratic(int history)
    {
        double[] weights = [1, 4, 20, 100, 1000];
        var options = new LbfgsOptions { HistorySize = history, GradientTolerance = 1e-7, MaxIterations = 2500 };
        var result = Lbfgs.Minimize(Objective, new double[weights.Length], options);
        Assert.True(result.Converged, $"{result.Status} after {result.Iterations} iterations");
        Assert.True(result.Iterations > history);
        Assert.InRange(result.GradientNorm, 0, options.GradientTolerance);
        for (var i = 0; i < weights.Length; i++)
        {
            Assert.Equal(i + 1, result.Point.Span[i], options.GradientTolerance / weights[i]);
        }

        double Objective(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var sum = 0.0;
            for (var i = 0; i < weights.Length; i++)
            {
                var residual = point[i] - (i + 1);
                gradient[i] = weights[i] * residual;
                sum += residual * gradient[i];
            }

            return sum / 2;
        }
    }

    [Theory]
    [InlineData(0.125)] // Bracket from insufficient decrease
    [InlineData(0.51)] // Bracket from a slope reversal
    [InlineData(128)] // Several expansions
    public void FirstAcceptedStepSatisfiesBothStrongWolfeConditions(double target)
    {
        var result = Lbfgs.Minimize(Objective, [0], new() { MaxIterations = 1 });
        Assert.Equal(1, result.Iterations);
        Assert.True(result.Evaluations > 2);
        var step = result.Point.Span[0];
        Assert.True(step > 0);
        Assert.True(result.Value <= 0.5 * target * target - 1e-4 * step * target);
        Assert.True(Math.Abs(step - target) <= 0.9 * target);
        Assert.Equal(Math.Abs(step - target), result.GradientNorm);
        Assert.Equal(result.Converged ? SolverStatus.Converged : SolverStatus.IterationLimit, result.Status);

        double Objective(ReadOnlySpan<double> x, Span<double> gradient)
        {
            gradient[0] = x[0] - target;
            return 0.5 * gradient[0] * gradient[0];
        }
    }

    [Theory]
    [InlineData(1e-280)]
    [InlineData(1e280)]
    public void AScaledLossDoesNotRequireSquaringTheInitialGradient(double magnitude)
    {
        var result = Lbfgs.Minimize(Objective, [0], new() { GradientTolerance = magnitude * 1e-12 });
        Assert.True(result.Converged);
        Assert.Equal(0.25, result.Point.Span[0], 1e-12);

        double Objective(ReadOnlySpan<double> x, Span<double> gradient)
        {
            var shift = x[0] - 0.25;
            gradient[0] = magnitude * shift;
            return 0.5 * gradient[0] * shift;
        }
    }

    [Fact]
    public void LargeCoordinateCanMoveWhenAUnitStepWouldRoundAway()
    {
        var result = Lbfgs.Minimize(Sphere, [1e100, -1e100]);
        Assert.True(result.Converged);
        Assert.Equal(0, result.Value);
    }

    [Theory]
    [InlineData(1e-200)]
    [InlineData(1e-160)]
    [InlineData(1e160)]
    [InlineData(1e200)]
    public void ScaledQuadraticUsesTheFirstCorrectionPair(double weight)
    {
        // The first step reaches 1. The secant pair gives a step of 3 on the next
        // iteration even when squaring the gradient difference loses precision.
        var options = new LbfgsOptions { MaxEvaluations = 3, GradientTolerance = weight * 1e-12 };
        var fit = Lbfgs.Minimize(Quadratic, [0], options);
        Assert.Equal(SolverStatus.Converged, fit.Status);
        Assert.Equal(2, fit.Iterations);
        Assert.Equal(4, fit.Point.Span[0], 1e-12);

        double Quadratic(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var residual = point[0] - 4;
            gradient[0] = weight * residual;
            return 0.5 * gradient[0] * residual;
        }
    }

    [Fact]
    public void LargeCoordinatesAndGradientsCanConvergeTogether()
    {
        var fit = Lbfgs.Minimize(Quadratic, [1e100, 1e100]);
        Assert.Equal(SolverStatus.Converged, fit.Status);
        Assert.InRange(fit.GradientNorm, 0, 1e-6);

        static double Quadratic(ReadOnlySpan<double> point, Span<double> gradient)
        {
            gradient[0] = 1e100 * point[0];
            gradient[1] = 2e100 * point[1];
            return 0.5 * gradient[0] * point[0] + 0.5 * gradient[1] * point[1];
        }
    }

    [Fact]
    public void RestartAfterUnrepresentableInverseHessianRescalesTheNextStep()
    {
        // With curvature below 1 / double.MaxValue, the inverse-Hessian scale
        // cannot be stored. The remaining coordinate is much larger than a unit step.
        var start = Math.ScaleB(1, 600);
        var fit = Lbfgs.Minimize(Quadratic, [start, start], new() { GradientTolerance = 0, MaxEvaluations = 3 });
        Assert.Equal(SolverStatus.Converged, fit.Status);
        Assert.Equal(2, fit.Iterations);
        Assert.Equal(0, fit.Value);

        static double Quadratic(ReadOnlySpan<double> point, Span<double> gradient)
        {
            gradient[0] = Math.ScaleB(point[0], -1030);
            gradient[1] = Math.ScaleB(point[1], -1029);
            return 0.5 * gradient[0] * point[0] + 0.5 * gradient[1] * point[1];
        }
    }

    [Theory]
    [InlineData(2, 1e308)]
    [InlineData(3, 8e307)]
    [InlineData(8, 3e307)]
    public void FiniteQuadraticCanTakeAFullStepWhenTheDirectionalDerivativeOverflows(int dimensions, double weight)
    {
        var start = new double[dimensions];
        Array.Fill(start, 1);
        var result = Lbfgs.Minimize(Quadratic, start, new() { MaxEvaluations = 2 });
        Assert.True(result.Converged);
        Assert.Equal(2, result.Evaluations);
        Assert.Equal(1, result.Iterations);
        Assert.Equal(0, result.Value);
        Assert.Equal(0, result.GradientNorm);

        double Quadratic(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var value = 0.0;
            for (var i = 0; i < point.Length; i++)
            {
                gradient[i] = weight * point[i];
                value += 0.5 * gradient[i] * point[i];
            }

            return value;
        }
    }

    [Fact]
    public void ExpandingALargeStepTriesTheLargestFiniteStepBeforeGivingUp()
    {
        var result = Lbfgs.Minimize(Loss, [-0.75 * double.MaxValue]);
        Assert.True(result.Converged);
        Assert.Equal(3, result.Evaluations);
        Assert.Equal(0.25, result.Point.Span[0] / double.MaxValue, 1e-15);

        // The linear tail does not satisfy the curvature test until the second trial
        // reaches the quadratic part. Doubling the first step would overflow.
        static double Loss(ReadOnlySpan<double> x, Span<double> gradient)
        {
            var shift = x[0] / double.MaxValue - 0.25;
            gradient[0] = Math.Max(-1, 8 * shift);
            return shift < -0.125 ? -x[0] : (4 * shift * shift - 0.1875) * double.MaxValue;
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void InvalidTrialsBacktrackWithoutAcceptingStaleDerivatives(int failure)
    {
        var result = Lbfgs.Minimize(Loss, [0]);
        Assert.True(result.Converged);
        Assert.True(result.Evaluations >= 3);
        Assert.Equal(0.125, result.Point.Span[0], 1e-12);

        double Loss(ReadOnlySpan<double> x, Span<double> gradient)
        {
            if (x[0] > 0.5)
            {
                if (failure == 0)
                {
                    gradient[0] = 0;
                    return double.PositiveInfinity;
                }

                if (failure == 1)
                {
                    gradient[0] = double.NaN;
                }

                // In the remaining case, deliberately leave the derivative unwritten.
                return -1;
            }

            gradient[0] = x[0] - 0.125;
            return 0.5 * gradient[0] * gradient[0];
        }
    }

    [Theory]
    [InlineData(1e-16, 0, 1, true)]
    [InlineData(1e-16, -9.5e-17, 1, false)] // The slope is hardly flatter
    [InlineData(1e-16, 0, 4096, true)] // The largest increase allowed, 2⁻⁴⁰
    [InlineData(1e-16, 0, 4097, false)] // Resolvable increase
    [InlineData(1.4e-14, 0, 1, true)] // Just below the largest predicted decrease, 2⁻⁴⁶
    [InlineData(1.5e-14, 0, 1, false)] // A real reduction was expected
    [InlineData(1, 0, 1, false)]
    public void RoundingAllowanceRequiresSmallChangesAndAFlatterSlope(
        double initialNorm, double derivative, int ulps, bool accepted)
    {
        var result = Lbfgs.Minimize(Objective, [0],
            new() { GradientTolerance = 0, MaxLineSearchEvaluations = 1 });
        Assert.Equal(accepted ? SolverStatus.Converged : SolverStatus.LineSearchFailed, result.Status);
        Assert.Equal(accepted ? 1 : 0, result.Point.Span[0]);

        double Objective(ReadOnlySpan<double> point, Span<double> gradient)
        {
            gradient[0] = point[0] == 0 ? -initialNorm : derivative;
            return point[0] == 0 ? 1 : 1 + Math.ScaleB(ulps, -52);
        }
    }

    [Theory]
    [InlineData(1.7, true)]
    [InlineData(1.9, false)]
    public void AStepHiddenByRoundingIsJudgedByItsSlope(double share, bool accepted)
    {
        // The largest gradient component grows, but the slope along the step falls to half of this share.
        var result = Lbfgs.Minimize(Objective, [0, 0],
            new() { GradientTolerance = 0, MaxLineSearchEvaluations = 1, MaxIterations = 1 });
        Assert.Equal(accepted ? SolverStatus.IterationLimit : SolverStatus.LineSearchFailed, result.Status);
        Assert.Equal(accepted ? 1 : 0, result.Iterations);

        double Objective(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var start = point[0] == 0;
            (gradient[0], gradient[1]) = start ? (-1e-16, -1e-16) : (0, share * -1e-16);
            return start ? 1 : 1 + Math.ScaleB(1, -52);
        }
    }

    // All of these are powers of two. The loss is 1, and the rise is above the limit of 2⁻⁴⁰ for the start of a search.
    [Theory]
    [InlineData(-24, -34, -39, true)] // The predicted decrease is 2⁻¹⁰ of the gain.
    [InlineData(-25, -34, -39, false)] // It is 2⁻⁹ of the gain.
    [InlineData(-10, -30, -30, true)] // The largest predicted decrease and rise allowed
    [InlineData(-10, -29, -30, false)]
    [InlineData(-10, -30, -29, false)]
    public void TheLimitsForRoundingAreWiderNearTheEndOfASearch(int gain, int predicted, int rise, bool hidden)
    {
        var bracket = new WolfeBracket(1, Math.ScaleB(1, gain), -Math.ScaleB(1, predicted), 1, double.PositiveInfinity, 1);
        var status = bracket.Advance(1 + Math.ScaleB(1, rise), 0, 0);
        Assert.Equal(hidden, bracket.Hidden);
        Assert.Equal(hidden ? SolverStatus.Converged : null, status);
    }

    [Theory]
    [InlineData(-39, -0.11, false)]
    [InlineData(-39, -0.09, true)]
    [InlineData(-39, 0.09, true)]
    [InlineData(-39, 0.11, false)]
    [InlineData(-52, 0.11, true)] // The limits for the start of a search already allow this rise.
    public void AStepThatNeedsTheWiderLimitsMustHaveSlopesNearALine(int rise, double bend, bool kept)
    {
        // The slopes at the two ends are -1e-16 and 0. Simpson's rule shows a decrease in every case.
        const double slope = -1e-16;
        var bracket = new WolfeBracket(1, 1, slope, 1, double.PositiveInfinity, 1);
        Assert.Equal(SolverStatus.Converged, bracket.Advance(1 + Math.ScaleB(1, rise), 0, 0));
        Assert.Equal(kept, bracket.Confirm(1, (0.5 - bend) * slope));
        Assert.True(kept ? bracket.Step == 1 : bracket.Step is > 0 and < 0.5);
    }

    [Fact]
    public void SlopesChooseTheNextTrialWhenRoundingHidesTheChange()
    {
        // The loss has the same error at every point but the start, so it cannot tell trials apart. The first trial
        // overshoots to 1. The slopes of this quadratic then give its minimum in one interpolation.
        const double minimum = 0.3;
        var points = new List<double>();
        var fit = Lbfgs.Minimize(Objective, [0], new() { GradientTolerance = 1e-28 });
        Assert.Equal(SolverStatus.Converged, fit.Status);

        // The start, two trials, and the midpoint of the second because it raises the computed loss.
        Assert.Equal([0, 1, minimum, 0.5 * minimum], points, (a, b) => Math.Abs(a - b) <= 1e-12);

        double Objective(ReadOnlySpan<double> point, Span<double> gradient)
        {
            points.Add(point[0]);
            gradient[0] = 1e-16 * (point[0] - minimum);
            return point[0] == 0 ? 1 : 1 + Math.ScaleB(1, -42);
        }
    }

    [Fact]
    public void AnUncheckedStepIsNotTakenWhenTheEvaluationsRunOut()
    {
        // The trial raises the loss by one unit in the last place, so the search must check its midpoint.
        var result = Lbfgs.Minimize(Objective, [0], new() { GradientTolerance = 0, MaxEvaluations = 2 });
        Assert.Equal(SolverStatus.EvaluationLimit, result.Status);
        Assert.Equal(2, result.Evaluations);
        Assert.Equal(0, result.Point.Span[0]);

        static double Objective(ReadOnlySpan<double> point, Span<double> gradient)
        {
            gradient[0] = point[0] == 0 ? -1e-16 : 0;
            return point[0] == 0 ? 1 : Math.BitIncrement(1.0);
        }
    }

    [Theory]
    [InlineData(1)] // Noise
    [InlineData(0)] // No visible change
    public void ASearchStallsAfterAHundredHiddenStepsWithoutProgress(double change)
    {
        var stall = new StallCounter(2);
        for (var i = 0; i < 99; i++)
        {
            Assert.False(stall.Add(2, hidden: true, change));
        }

        // A new smallest gradient starts the count again. A step that visibly lowers the loss leaves it as it is.
        Assert.False(stall.Add(1, hidden: true, change));
        for (var i = 0; i < 99; i++)
        {
            Assert.False(stall.Add(1, hidden: true, change));
            Assert.False(stall.Add(3, hidden: false, -1));
        }

        Assert.True(stall.Add(1, hidden: true, change));
    }

    [Fact]
    public void AFallingLossIsProgressOnlyUntilItRises()
    {
        var stall = new StallCounter(1);
        for (var i = 0; i < 1000; i++)
        {
            Assert.False(stall.Add(1, hidden: true, i % 2 == 0 ? 0 : -1));
        }

        for (var i = 0; i < 99; i++)
        {
            Assert.False(stall.Add(1, hidden: true, i % 2 == 0 ? 1 : -1));
        }

        Assert.True(stall.Add(1, hidden: true, -1));
    }

    [Theory]
    [InlineData(false, 1e-4)]
    [InlineData(true, 1e-4)]
    [InlineData(false, 1e-3)]
    [InlineData(true, 1e-3)]
    public void AGradientLessAccurateThanTheToleranceStopsTheSearch(bool bounded, double error)
    {
        double[] curvatures = [1, 4, 15, 60, 250, 1000];
        for (var seed = 1UL; seed <= 10; seed++)
        {
            var random = new Pcg64Dxsm(seed);
            var (status, point) = Fit();
            Assert.True(status == SolverStatus.Stagnation, $"{status} with seed {seed}");
            foreach (var coordinate in point.Span)
            {
                Assert.Equal(1, coordinate, 10 * error);
            }

            (SolverStatus Status, ReadOnlyMemory<double> Point) Fit()
            {
                if (bounded)
                {
                    var inside = LbfgsB.Minimize(Loss, new double[6], [-9, -9, -9, -9, -9, -9], [9, 9, 9, 9, 9, 9]);
                    return (inside.Status, inside.Point);
                }

                var free = Lbfgs.Minimize(Loss, new double[6]);
                return (free.Status, free.Point);
            }

            double Loss(ReadOnlySpan<double> x, Span<double> gradient)
            {
                var loss = 1e5;
                for (var j = 0; j < x.Length; j++)
                {
                    var distance = x[j] - 1;
                    loss += 0.5 * curvatures[j] * distance * distance;
                    gradient[j] = curvatures[j] * distance + error * (2 * random.NextDouble() - 1);
                }

                return loss;
            }
        }
    }

    [Theory]
    [InlineData(1, 10, SolverStatus.IterationLimit)]
    [InlineData(10, 2, SolverStatus.EvaluationLimit)]
    public void BudgetExhaustionReportsLastAcceptedIterate(int iterations, int evaluations, SolverStatus status)
    {
        var result = Lbfgs.Minimize(Objective, [0],
            new() { MaxIterations = iterations, MaxEvaluations = evaluations });
        Assert.Equal(status, result.Status);
        Assert.False(result.Converged);
        Assert.Equal(1, result.Iterations);
        Assert.Equal(2, result.Evaluations);
        Assert.Equal(1, result.Point.Span[0]);
        Assert.Equal(4.5, result.Value);
        Assert.Equal(3, result.GradientNorm);

        static double Objective(ReadOnlySpan<double> x, Span<double> gradient)
        {
            gradient[0] = x[0] - 4;
            return 0.5 * gradient[0] * gradient[0];
        }
    }

    [Theory]
    [InlineData(1, 5, 1, SolverStatus.EvaluationLimit)]
    [InlineData(4, 10, 4, SolverStatus.EvaluationLimit)]
    [InlineData(20, 3, 4, SolverStatus.LineSearchFailed)]
    public void UnboundedLinearLossNeverAcceptsADecreaseWithoutCurvature(
        int total, int perSearch, int calls, SolverStatus expected)
    {
        var result = Lbfgs.Minimize(Linear, [1], new() { MaxEvaluations = total, MaxLineSearchEvaluations = perSearch });
        Assert.Equal(expected, result.Status);
        Assert.Equal(calls, result.Evaluations);
        Assert.Equal(0, result.Iterations);
        Assert.Equal(1, result.Point.Span[0]);
        Assert.Equal(-1, result.Value);

        static double Linear(ReadOnlySpan<double> x, Span<double> gradient)
        {
            gradient[0] = -1;
            return -x[0];
        }
    }

    [Theory]
    [InlineData(5, 5, SolverStatus.EvaluationLimit)] // Spent before the retry
    [InlineData(6, 6, SolverStatus.EvaluationLimit)] // Spent during the retry
    [InlineData(100, 8, SolverStatus.LineSearchFailed)]
    public void AFailedDirectionIsRetriedOnceWithoutCurvature(int total, int calls, SolverStatus expected)
    {
        // The first step is acceptable. Every other point has a higher loss, so neither
        // the quasi-Newton direction nor steepest descent can improve on it.
        var result = Lbfgs.Minimize(Loss, [0], new() { MaxEvaluations = total, MaxLineSearchEvaluations = 3 });
        Assert.Equal(expected, result.Status);
        Assert.Equal(calls, result.Evaluations);
        Assert.Equal(1, result.Iterations);
        Assert.Equal(1, result.Point.Span[0]);
        Assert.Equal(-1, result.Value);
        Assert.Equal(0.5, result.GradientNorm);

        static double Loss(ReadOnlySpan<double> x, Span<double> gradient)
        {
            gradient[0] = x[0] == 0 ? -1 : -0.5;
            return x[0] == 0 ? 0 : x[0] == 1 ? -1 : 10;
        }
    }

    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(double.NegativeInfinity, 0)]
    [InlineData(0, double.PositiveInfinity)]
    [InlineData(0, double.NaN)]
    public void NonFiniteInitialEvaluationStopsImmediately(double value, double derivative)
    {
        var result = Lbfgs.Minimize((_, gradient) =>
        {
            gradient[0] = derivative;
            return value;
        }, [1]);
        Assert.Equal(SolverStatus.NonFiniteValue, result.Status);
        Assert.Equal(1, result.Evaluations);
        Assert.Equal(0, result.Iterations);
        Assert.Equal(value, result.Value);
        Assert.Equal(Math.Abs(derivative), result.GradientNorm);
    }

    [Fact]
    public void InvalidTrialDomainKeepsTheInitialPoint()
    {
        var result = Lbfgs.Minimize(Loss, [0], new() { MaxLineSearchEvaluations = 3 });
        Assert.Equal(SolverStatus.NonFiniteValue, result.Status);
        Assert.Equal(0, result.Iterations);
        Assert.Equal(4, result.Evaluations);
        Assert.Equal(0, result.Value);

        static double Loss(ReadOnlySpan<double> x, Span<double> gradient)
        {
            gradient[0] = -1;
            return x[0] == 0 ? 0 : double.NaN;
        }
    }

    [Fact]
    public void CannotAcceptARepeatedTrialThatRoundsToTheCurrentPoint()
    {
        var result = Lbfgs.Minimize(Loss, [1], new() { MaxLineSearchEvaluations = 100 });
        Assert.Equal(SolverStatus.Stagnation, result.Status);
        Assert.Equal(0, result.Iterations);
        Assert.Equal(1, result.Point.Span[0]);

        static double Loss(ReadOnlySpan<double> x, Span<double> gradient)
        {
            gradient[0] = 1;
            return x[0] == 1 ? 0 : 1;
        }
    }

    [Fact]
    public void ExceptionsFromTheObjectivePropagate()
    {
        var expected = new InvalidOperationException();
        var caught = Assert.Throws<InvalidOperationException>(() =>
            Lbfgs.Minimize((_, _) => throw expected, [1]));
        Assert.Same(expected, caught);
    }

    [Fact]
    public void InvalidPointOrObjectiveThrows()
    {
        Assert.Throws<ArgumentNullException>(() => Lbfgs.Minimize(null!, [1]));
        Assert.Throws<ArgumentException>(() => Lbfgs.Minimize(Sphere, []));
        Assert.Throws<ArgumentException>(() => Lbfgs.Minimize(Sphere, [1, double.NaN]));
        Assert.Throws<ArgumentException>(() => Lbfgs.Minimize(Sphere, [double.NegativeInfinity]));
    }

    [Fact]
    public void InvalidOptionsThrowBeforeCallingTheObjective()
    {
        LbfgsOptions[] invalid =
        [
            new() { MaxIterations = 0 },
            new() { MaxEvaluations = -1 },
            new() { MaxLineSearchEvaluations = 0 },
            new() { HistorySize = 0 },
            new() { GradientTolerance = -1 },
            new() { GradientTolerance = double.NaN },
            new() { GradientTolerance = double.PositiveInfinity },
            new() { HistorySize = int.MaxValue, MaxIterations = int.MaxValue, MaxEvaluations = int.MaxValue },
        ];
        foreach (var options in invalid)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Lbfgs.Minimize((_, _) => throw new InvalidOperationException(), [0], options));
        }
    }

    private static double Sphere(ReadOnlySpan<double> point, Span<double> gradient)
    {
        point.CopyTo(gradient);
        var sum = 0.0;
        foreach (var x in point)
        {
            sum += x * x;
        }

        return sum / 2;
    }
}
