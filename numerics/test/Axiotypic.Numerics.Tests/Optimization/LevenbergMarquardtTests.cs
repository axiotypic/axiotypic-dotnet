// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

public sealed class LevenbergMarquardtTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ExactInitialFitAvoidsNumericalJacobian()
    {
        var result = LevenbergMarquardt.Minimize((x, r) => r[0] = x[0] - 2, [2], 1, null, Token);
        Assert.True(result.Converged);
        Assert.Equal(0, result.Iterations);
        Assert.Equal(1, result.Evaluations);
        Assert.Equal(0, result.Cost);
        Assert.Equal(0, result.ResidualNorm);
    }

    [Fact]
    public void DifferenceQuotientSurvivesOverflowInEitherDifference()
    {
        // The first pair of probes overflows in x, the second in the residuals.
        Check(1e308, 0.25);
        Check(6e307, 2);

        static void Check(double step, double slope)
        {
            var options = new LevenbergMarquardtOptions { DifferenceStep = step };
            var fit = LevenbergMarquardt.Minimize((x, r) => r[0] = slope * x[0] - 1, [0], 1, options, Token);
            Assert.True(fit.Converged);
            Assert.Equal(1 / slope, fit.Point.Span[0]);
            Assert.Equal(0, fit.ResidualNorm);
        }
    }

    [Theory]
    [InlineData(double.MaxValue)]
    [InlineData(double.MinValue)]
    public void AProbeOutsideTheFiniteRangeNeedsNoEvaluation(double start)
    {
        var calls = 0;
        var fit = LevenbergMarquardt.Minimize((x, r) =>
        {
            Assert.True(double.IsFinite(x[0]));
            calls++;
            r[0] = 1;
        }, [start], 1, new() { MaxEvaluations = 2 }, Token);

        Assert.True(fit.Converged);
        Assert.Equal(2, calls);
        Assert.Equal(calls, fit.Evaluations);
    }

    [Theory]
    [InlineData(1e308)]
    [InlineData(-1e308)]
    public void NumericalJacobianUsesAFiniteProbeEvenWhenTheOffsetOverflows(double start)
    {
        // The displacement 2 * |x| overflows, but the probe on the opposite side of zero is exactly -x.
        var options = new LevenbergMarquardtOptions { DifferenceStep = 2 };
        var fit = LevenbergMarquardt.Minimize((x, r) => r[0] = x[0] / start - 0.5, [start], 1, options, Token);

        Assert.True(fit.Converged);
        Assert.Equal(0.5, fit.Point.Span[0] / start, 1e-14);
    }

    [Fact]
    public void NonzeroResidualOrthogonalToJacobianStopsWithoutTakingAStep()
    {
        var result = LevenbergMarquardt.Minimize((x, r, j) =>
        {
            r[0] = x[0] - 1;
            r[1] = x[0] + 1;
            j.Fill(1);
        }, [0], 2, null, Token);
        Assert.True(result.Converged);
        Assert.Equal(1, result.Evaluations);
        Assert.Equal(0, result.Iterations);
        Assert.Equal(1, result.Cost, 1e-14);
        Assert.Equal(Math.Sqrt(2), result.ResidualNorm, 1e-14);
    }

    [Fact]
    public void ReturnsAnIndependentSnapshotOfPointAndResiduals()
    {
        double[] initial = [0];
        var first = LevenbergMarquardt.Minimize(Quadratic, initial, 1, null, Token);
        Assert.Equal(0, initial[0]);
        initial[0] = 4;
        var second = LevenbergMarquardt.Minimize(Quadratic, initial, 1, null, Token);
        initial[0] = 12;
        Assert.True(first.Converged);
        Assert.Equal(0, first.Point.Span[0]);
        Assert.Equal(-4, first.Residuals.Span[0]);
        Assert.True(second.Converged);
        Assert.Equal(2, second.Point.Span[0], 1e-12);
        Assert.Equal(0, second.Residuals.Span[0], 1e-12);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void DampingHandlesWideAndSingularProblemsWithUnusedParameter(int rows)
    {
        var fit = LevenbergMarquardt.Minimize((x, r, j) =>
        {
            for (var i = 0; i < r.Length; i++)
            {
                r[i] = (i + 1) * (x[0] + x[1] - 6);
                j[3 * i] = i + 1;
                j[3 * i + 1] = i + 1;
                j[3 * i + 2] = 0;
            }
        }, [0, 0, 7], rows, null, Token);

        Assert.True(fit.Converged);
        Assert.Equal(0, fit.ResidualNorm, 1e-10);
        Assert.Equal(6, fit.Point.Span[0] + fit.Point.Span[1], 1e-10);
        Assert.Equal(7, fit.Point.Span[2]);
    }

    [Theory]
    [InlineData(1e-200)]
    [InlineData(1e200)]
    [InlineData(1.4e308)]
    public void HandlesExtremeResidualScalesAndOverflowingJacobianNorm(double factor)
    {
        var fit = LevenbergMarquardt.Minimize((x, r, j) =>
        {
            r.Fill((x[0] - 0.25) * factor);
            j.Fill(factor);
        }, [0.5], 2, null, Token);

        Assert.True(fit.Converged);
        Assert.Equal(0.25, fit.Point.Span[0], 1e-12);
    }

    [Fact]
    public void AnUnusedParameterDoesNotSlowTheFitWhenTheJacobianShrinks()
    {
        // The derivative of x cubed vanishes at the solution. Each full step removes a third of x.
        var options = new LevenbergMarquardtOptions { FunctionTolerance = 0, StepTolerance = 0, MaxIterations = 40 };
        static void Cubic(ReadOnlySpan<double> point, Span<double> residuals, Span<double> jacobian)
        {
            residuals[0] = point[0] * point[0] * point[0];
            jacobian.Clear();
            jacobian[0] = 3 * point[0] * point[0];
        }

        var alone = LevenbergMarquardt.Minimize(Cubic, [3], 1, options, Token);
        var fit = LevenbergMarquardt.Minimize(Cubic, [3, 7], 1, options, Token);

        Assert.Equal(3 * Math.Pow(2.0 / 3, 40), alone.Point.Span[0], 1e-15);
        Assert.Equal(alone.Point.Span[0], fit.Point.Span[0], 1e-6 * alone.Point.Span[0]);
        Assert.Equal(7, fit.Point.Span[1]);
    }

    [Theory]
    [InlineData(1e-170)]
    [InlineData(1e170)]
    public void AZeroColumnBesideColumnsOfVeryDifferentSizesGivesTheExactFit(double factor)
    {
        var fit = LevenbergMarquardt.Minimize((x, r, j) =>
        {
            r[0] = x[0] - 3;
            r[1] = factor * (x[1] - 2);
            j.Clear();
            j[0] = 1;
            j[4] = factor;
        }, [1, 1, 7], 2, null, Token);

        Assert.True(fit.Converged);
        Assert.Equal(3, fit.Point.Span[0], 1e-12);
        Assert.Equal(2, fit.Point.Span[1], 1e-12);
        Assert.Equal(7, fit.Point.Span[2]);
    }

    [Theory]
    [InlineData(1, 1000)]
    [InlineData(1e-9, 1000)]
    [InlineData(1e-12, 1)]
    [InlineData(1e-30, -7)]
    public void AnUnusedParameterDoesNotStopTheFitWhenResidualsAreSmall(double unit, double unused)
    {
        // The unused value is far larger than the residuals, so it must not count toward the size of the point.
        var alone = LevenbergMarquardt.Minimize(Decay(unit), [1.8 * unit, 0.9], 12, null, Token);
        var fit = LevenbergMarquardt.Minimize(Decay(unit), [1.8 * unit, 0.9, unused], 12, null, Token);

        Assert.True(fit.Converged);
        Assert.Equal(5, fit.Point.Span[0] / unit, 1e-10);
        Assert.Equal(0.4, fit.Point.Span[1], 1e-10);
        Assert.Equal(unused, fit.Point.Span[2]);
        Assert.Equal(alone.Iterations, fit.Iterations);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1e-9)]
    [InlineData(1e-13)]
    [InlineData(1e-30)]
    public void AParameterWithNoDerivativeAtTheStartIsStillFitted(double unit)
    {
        // The rate has no effect while the amplitude is zero.
        var fit = LevenbergMarquardt.Minimize(Decay(unit), [0, 0.9], 12, null, Token);

        Assert.True(fit.Converged);
        Assert.Equal(5, fit.Point.Span[0] / unit, 1e-10);
        Assert.Equal(0.4, fit.Point.Span[1], 1e-10);
        Assert.InRange(fit.Iterations, 1, 12);
    }

    [Theory]
    [InlineData(1e-100)]
    [InlineData(1e-170)]
    [InlineData(1e-300)]
    public void AnUnusedParameterStillConvergesWhenTheJacobianAlmostVanishes(double factor)
    {
        // The first step leaves the start, where the slope is one. The square of the later slope can underflow.
        var fit = LevenbergMarquardt.Minimize((x, r, j) =>
        {
            var start = x[0] == 1;
            r[0] = start ? 10 : 1 + factor * x[0];
            j[0] = start ? 1 : factor;
            j[1] = 0;
        }, [1, 7], 1, null, Token);

        Assert.Equal(SolverStatus.Converged, fit.Status);
        Assert.Equal(1, fit.Iterations);
        Assert.Equal(1, fit.ResidualNorm, 1e-15);
        Assert.Equal(7, fit.Point.Span[1]);
    }

    [Theory]
    [InlineData(1e-12, 100, false)]
    [InlineData(1e-12, 1, false)]
    [InlineData(1e-12, 100, true)]
    [InlineData(1e-12, 1, true)]
    [InlineData(1, 100, false)]
    [InlineData(1e12, 100, false)]
    public void AnUnusedParameterDoesNotEndTheFitEarlyWhenTheResidualsAreSmall(double unit, double unused, bool numerical)
    {
        var fit = FitDecay(unit, [6 * unit, 0.1, unused], numerical);

        Assert.Equal(SolverStatus.Converged, fit.Status);
        Assert.Equal(8, fit.Point.Span[0] / unit, 1e-6);
        Assert.Equal(Math.Log(2), fit.Point.Span[1], 1e-6);
        Assert.Equal(unused, fit.Point.Span[2]);
    }

    [Theory]
    [InlineData(-40)]
    [InlineData(40)]
    public void AColumnThatIsZeroOnlyAtTheStartTakesTheSameStepsInAnyUnit(int power)
    {
        // The rate has no effect while the amplitude is zero. A power of two changes no rounding error.
        var expected = FitDecay(1, [0, 0.1]);
        var fit = FitDecay(Math.ScaleB(1, power), [0, 0.1]);

        Assert.Equal(SolverStatus.Converged, expected.Status);
        Assert.Equal(Math.Log(2), expected.Point.Span[1], 1e-6);
        Assert.Equal(expected.Iterations, fit.Iterations);
        Assert.Equal(expected.Point.Span[1], fit.Point.Span[1]);
        Assert.Equal(expected.Point.Span[0], Math.ScaleB(fit.Point.Span[0], -power));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1e-12)]
    public void AnUnusedParameterDoesNotEndAFitWithFewerResidualsThanParameters(double unit)
    {
        var fit = LevenbergMarquardt.Minimize((x, r, j) =>
        {
            var value = unit * Math.Exp(x[0] + x[1]);
            r[0] = value - unit;
            j[0] = j[1] = value;
            j[2] = 0;
        }, [1, 1, 100], 1, null, Token);

        Assert.Equal(SolverStatus.Converged, fit.Status);
        Assert.Equal(0, fit.Point.Span[0] + fit.Point.Span[1], 1e-6);
        Assert.Equal(100, fit.Point.Span[2]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnUnusedParameterKeepsItsSignedZero(bool numerical)
    {
        var fit = FitDecay(1, [6, 0.1, -0.0], numerical);

        Assert.True(fit.Iterations > 0);
        Assert.True(double.IsNegative(fit.Point.Span[2]));
        Assert.Equal(0, fit.Point.Span[2]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResidualsThatDependOnNoParameterEndTheFitAtTheStart(bool numerical)
    {
        var options = new LevenbergMarquardtOptions { GradientTolerance = 0 };
        var fit = numerical
            ? LevenbergMarquardt.Minimize((_, r) => r.Fill(2), [5, 0], 3, options, Token)
            : LevenbergMarquardt.Minimize((_, r, j) =>
            {
                r.Fill(2);
                j.Clear();
            }, [5, 0], 3, options, Token);

        Assert.Equal(SolverStatus.Converged, fit.Status);
        Assert.Equal(0, fit.Iterations);
        Assert.Equal([5, 0], fit.Point.ToArray());
        Assert.Equal(Math.Sqrt(12), fit.ResidualNorm, 1e-15);
    }

    // Fits unit × 8, 4, 2, 1 with x₀ exp(−x₁ t) at t = 0, 1, 2, 3. A third parameter has no effect.
    private static LevenbergMarquardtResult FitDecay(double unit, double[] start, bool numerical = false)
    {
        return numerical
            ? LevenbergMarquardt.Minimize((x, r) => Decay(x, r, new double[r.Length * x.Length]), start, 4, null, Token)
            : LevenbergMarquardt.Minimize(Decay, start, 4, null, Token);

        void Decay(ReadOnlySpan<double> x, Span<double> residuals, Span<double> jacobian)
        {
            jacobian.Clear();
            for (var t = 0; t < residuals.Length; t++)
            {
                var decay = Math.Exp(-x[1] * t);
                residuals[t] = x[0] * decay - Math.ScaleB(8 * unit, -t);
                jacobian[t * x.Length] = decay;
                jacobian[t * x.Length + 1] = -t * x[0] * decay;
            }
        }
    }

    [Fact]
    public void NumericalJacobianUsesAvailableSideAtDomainBoundary()
    {
        var invalid = 0;
        var fit = LevenbergMarquardt.Minimize((x, r) =>
        {
            if (x[0] < 0)
            {
                invalid++;
                r[0] = double.NaN;
                return;
            }

            r[0] = x[0] - 2;
        }, [0], 1, null, Token);
        Assert.True(fit.Converged);
        Assert.Equal(2, fit.Point.Span[0], 1e-12);
        Assert.Equal(1, invalid);
    }

    [Fact]
    public void NumericalJacobianRetriesWhenRelativeProbesLoseAllPrecision()
    {
        var fit = LevenbergMarquardt.Minimize((x, r) => r[0] = x[0] - 1, [1e-15], 1, null, Token);
        Assert.True(fit.Converged);
        Assert.Equal(1, fit.Point.Span[0], 1e-12);
        Assert.Equal(0, fit.ResidualNorm, 1e-12);
    }

    [Theory]
    [InlineData(1, 1, -3)]
    [InlineData(1, 2, -5)]
    [InlineData(1e11, 1, -3)]
    [InlineData(1e200, 1, -3)]
    [InlineData(1e-20, 1, -3)]
    public void NumericalJacobianDoesNotProbeRoundingErrorAfterAStepToNearZero(double unit, double start, double solution)
    {
        // The first step is as long as the start, so it lands within rounding of zero, short of the solution.
        var fit = LevenbergMarquardt.Minimize((x, r) =>
        {
            for (var i = 0; i < r.Length; i++)
            {
                r[i] = (x[0] / unit - solution) * (i + 1);
            }
        }, [start * unit], 8, null, Token);

        Assert.True(fit.Converged);
        Assert.Equal(solution, fit.Point.Span[0] / unit, 1e-12);
    }

    [Theory]
    [InlineData(0, 1e-8)]
    [InlineData(3, 1e-8)]
    [InlineData(3, 1e-2)]
    [InlineData(1e6, 6.055454452393343e-6)]
    public void NumericalJacobianSeesEveryRowAfterAStepToNearZero(double offset, double step)
    {
        // Rounding hides a very small change in the first row but not in the second. At the largest offset,
        // rounding also limits the derivative to about five digits.
        var fit = LevenbergMarquardt.Minimize((x, r) =>
        {
            r[0] = offset + x[0] - (offset - 13);
            r[1] = x[0];
        }, [1], 2, new() { DifferenceStep = step }, Token);

        Assert.True(fit.Converged);
        Assert.Equal(-6.5, fit.Point.Span[0], 1e-4);
    }

    [Fact]
    public void NumericalJacobianSeesAChangeBesideALargeConstantAfterAStepToNearZero()
    {
        var fit = LevenbergMarquardt.Minimize((x, r) => r[0] = 1e6 + x[0] - 999987, [1], 1, null, Token);

        Assert.True(fit.Converged);
        Assert.Equal(-13, fit.Point.Span[0], 1e-9);
    }

    [Theory]
    [InlineData(1e-8, 6.055454452393343e-6)]
    [InlineData(1e-11, 6.055454452393343e-6)]
    [InlineData(1e-10, 1e-3)]
    [InlineData(1e-2, 1e-2)]
    public void NumericalJacobianStaysAccurateFarBelowTheStart(double constant, double step)
    {
        // Half saturation at a value far below the start.
        var fit = LevenbergMarquardt.Minimize((x, r) =>
        {
            for (var i = 0; i < r.Length; i++)
            {
                var amount = 0.4 * (i + 1);
                r[i] = amount / (x[0] / constant + amount) - amount / (1 + amount);
            }
        }, [1.7], 9, new() { DifferenceStep = step }, Token);

        Assert.True(fit.Converged);
        Assert.Equal(1, fit.Point.Span[0] / constant, 1e-6);
    }

    [Fact]
    public void NumericalRetryKeepsTheOriginalEstimateIfBothWiderProbesAreInvalid()
    {
        var fit = LevenbergMarquardt.Minimize((x, r) =>
            r[0] = Math.Abs(x[0]) < 1e-12 ? 1 : double.NaN, [1e-15], 1, null, Token);
        Assert.True(fit.Converged);
        Assert.Equal(5, fit.Evaluations);
        Assert.Equal(1, fit.ResidualNorm);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void NumericalRetryRespectsTheEvaluationLimit(int limit)
    {
        var calls = 0;
        var fit = LevenbergMarquardt.Minimize((x, r) =>
        {
            calls++;
            r[0] = x[0] - 1;
        }, [1e-15], 1, new() { MaxEvaluations = limit }, Token);
        Assert.Equal(SolverStatus.EvaluationLimit, fit.Status);
        Assert.Equal(limit, fit.Evaluations);
        Assert.Equal(limit, calls);
        Assert.Equal(1e-15, fit.Point.Span[0]);
    }

    [Fact]
    public void RejectedNonFiniteTrialsDoNotCorruptTheLinearization()
    {
        var invalid = 0;
        var fit = LevenbergMarquardt.Minimize((x, r, j) =>
        {
            if (x[0] <= 0.5)
            {
                invalid++;
                return;
            }

            r[0] = Math.Log(x[0]);
            j[0] = 1 / x[0];
        }, [10], 1, null, Token);

        Assert.True(fit.Converged);
        Assert.True(invalid > 0);
        Assert.Equal(1, fit.Point.Span[0], 1e-10);
        Assert.True(fit.Evaluations > fit.Iterations + 1);
    }

    [Fact]
    public void NoFiniteTrialsStopsAtLastAcceptedPoint()
    {
        var result = LevenbergMarquardt.Minimize((x, r, j) =>
        {
            r[0] = x[0] == 0 ? 1 : double.NaN;
            j[0] = 1;
        }, [0], 1, null, Token);
        Assert.Equal(SolverStatus.NonFiniteValue, result.Status);
        Assert.False(result.Converged);
        Assert.Equal(0, result.Iterations);
        Assert.Equal(0, result.Point.Span[0]);
        Assert.Equal(1, result.Residuals.Span[0]);
    }

    [Fact]
    public void NumericalJacobianFailsWhenNeitherSideIsFinite()
    {
        var fit = LevenbergMarquardt.Minimize((x, r) => r[0] = x[0] == 2 ? 1 : double.PositiveInfinity,
            [2], 1, null, Token);
        Assert.Equal(SolverStatus.NonFiniteValue, fit.Status);
        Assert.Equal(3, fit.Evaluations);
        Assert.Equal(1, fit.Residuals.Span[0]);
    }

    [Fact]
    public void NonFiniteOrIncompleteInitialValuesFailImmediately()
    {
        var missing = LevenbergMarquardt.Minimize((_, r, j) =>
        {
            r.Fill(1);
            j[0] = 2;
        }, [0, 0], 1, null, Token);
        var invalid = LevenbergMarquardt.Minimize((_, r) => r[0] = double.NegativeInfinity, [0], 1, null, Token);
        var partial = LevenbergMarquardt.Minimize((_, r) => r[0] = 1, [0], 2, null, Token);
        foreach (var result in new[] { missing, invalid, partial })
        {
            Assert.Equal(SolverStatus.NonFiniteValue, result.Status);
            Assert.Equal(1, result.Evaluations);
            Assert.False(result.Converged);
        }
    }

    [Fact]
    public void CountsAcceptedStepsAndPreservesLatestIterateOnLimit()
    {
        var fit = LevenbergMarquardt.Minimize(Quadratic, [4], 1, new() { MaxIterations = 1 }, Token);
        Assert.Equal(SolverStatus.IterationLimit, fit.Status);
        Assert.Equal(1, fit.Iterations);
        var x = fit.Point.Span[0];
        Assert.InRange(x, 2.1, 3.99);
        Assert.Equal(x * x - 4, fit.Residuals.Span[0]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void EveryNumericalProbeCountsAgainstTheBudget(int limit)
    {
        var calls = 0;
        var result = LevenbergMarquardt.Minimize((x, r) =>
        {
            calls++;
            r[0] = x[0] * x[0] - 4;
        }, [4], 1, new() { MaxEvaluations = limit }, Token);

        Assert.Equal(SolverStatus.EvaluationLimit, result.Status);
        Assert.Equal(limit, result.Evaluations);
        Assert.Equal(limit, calls);
        var value = result.Point.Span[0];
        Assert.Equal(value * value - 4, result.Residuals.Span[0]);
    }

    [Fact]
    public void RejectedAnalyticTrialConsumesBudgetAndLeavesCurrentResiduals()
    {
        var result = LevenbergMarquardt.Minimize((x, r, j) =>
        {
            r[0] = x[0] == 0 ? 1 : 3;
            j[0] = 1;
        }, [0], 1, new() { MaxEvaluations = 2 }, Token);
        Assert.Equal(SolverStatus.EvaluationLimit, result.Status);
        Assert.Equal(2, result.Evaluations);
        Assert.Equal(0, result.Iterations);
        Assert.Equal(1, result.Residuals.Span[0]);
    }

    [Fact]
    public void CallbackExceptionsPropagate()
    {
        var exception = new ArithmeticException();
        var thrown = Assert.Throws<ArithmeticException>(() =>
            LevenbergMarquardt.Minimize((_, _, _) => throw exception, [1], 1, null, Token));
        Assert.Same(exception, thrown);
    }

    [Fact]
    public void RejectsInvalidInputsBeforeCallingModel()
    {
        static void Never(ReadOnlySpan<double> _, Span<double> __, Span<double> ___) =>
            throw new InvalidOperationException();

        Assert.Throws<ArgumentNullException>(() =>
            LevenbergMarquardt.Minimize((ResidualFunction)null!, [1], 1, null, Token));
        Assert.Throws<ArgumentNullException>(() =>
            LevenbergMarquardt.Minimize((ResidualJacobian)null!, [1], 1, null, Token));
        Assert.Throws<ArgumentException>(() => LevenbergMarquardt.Minimize(Never, [], 1, null, Token));
        Assert.Throws<ArgumentException>(() => LevenbergMarquardt.Minimize(Never, [double.NaN], 1, null, Token));
        Assert.Throws<ArgumentException>(() =>
            LevenbergMarquardt.Minimize(Never, [double.PositiveInfinity], 1, null, Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => LevenbergMarquardt.Minimize(Never, [1], 0, null, Token));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            LevenbergMarquardt.Minimize(Never, [1, 2], int.MaxValue, null, Token));

        LevenbergMarquardtOptions[] invalid =
        [
            new() { MaxIterations = 0 },
            new() { MaxEvaluations = -1 },
            new() { FunctionTolerance = double.NaN },
            new() { GradientTolerance = -1 },
            new() { StepTolerance = double.PositiveInfinity },
            new() { DifferenceStep = 0 },
            new() { DifferenceStep = double.NaN },
            new() { GradientTolerance = 0, FunctionTolerance = 0, StepTolerance = 0 },
        ];
        foreach (var options in invalid)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                LevenbergMarquardt.Minimize(Never, [1], 1, options, Token));
        }
    }

    // Residuals of a exp(-b t) at 12 times against a = 5 units and b = 0.4. Any further parameter is unused.
    private static ResidualJacobian Decay(double unit) => (x, residuals, jacobian) =>
    {
        jacobian.Clear();
        for (var i = 0; i < residuals.Length; i++)
        {
            var time = 0.5 * i;
            var decay = Math.Exp(-x[1] * time);
            residuals[i] = x[0] * decay - 5 * unit * Math.Exp(-0.4 * time);
            jacobian[i * x.Length] = decay;
            jacobian[i * x.Length + 1] = -time * x[0] * decay;
        }
    };

    private static void Quadratic(ReadOnlySpan<double> x, Span<double> residuals, Span<double> jacobian)
    {
        residuals[0] = x[0] * x[0] - 4;
        jacobian[0] = 2 * x[0];
    }
}
