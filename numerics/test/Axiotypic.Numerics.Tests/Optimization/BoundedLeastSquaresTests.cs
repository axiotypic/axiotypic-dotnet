// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

public sealed class BoundedLeastSquaresTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UpperBoundStopsTheFitWithANegativeDerivative(bool analytic)
    {
        var calls = 0;
        void Residual(ReadOnlySpan<double> point, Span<double> residuals)
        {
            Assert.InRange(point[0], 0, 2);
            calls++;
            residuals[0] = point[0] - 3;
        }

        var fit = analytic
            ? LevenbergMarquardt.MinimizeBounded((x, r, j) =>
            {
                Residual(x, r);
                j[0] = 1;
            }, [0], 1, [0], [2])
            : LevenbergMarquardt.MinimizeBounded(Residual, [0], 1, [0], [2]);

        Assert.True(fit.Converged);
        Assert.Equal(2, fit.Point.Span[0]);
        Assert.Equal(ActiveBound.Upper, fit.ActiveBounds.Span[0]);
        Assert.Equal(-2, 2 * fit.Residuals.Span[0]);
        Assert.Equal(0.5, fit.Cost);
        Assert.Equal(calls, fit.Evaluations);
    }

    [Theory]
    [InlineData("interior", true)]
    [InlineData("interior", false)]
    [InlineData("lower", true)]
    [InlineData("lower", false)]
    public void DecayMatchesSciPyInCostAndFeasibleGradient(string name, bool analytic)
    {
        var cases = ReferenceFile.Load("bounded_least_squares.json").GetProperty("cases");
        var example = ReferenceFile.Find(cases, name);
        var y = ReferenceFile.Doubles(example.GetProperty("y"));
        var initial = ReferenceFile.Doubles(example.GetProperty("initial"));
        var expected = ReferenceFile.Doubles(example.GetProperty("point"));
        var gradient = ReferenceFile.Doubles(example.GetProperty("gradient"));
        var active = example.GetProperty("active");
        double[] upper = [double.PositiveInfinity, double.PositiveInfinity];
        var options = new LevenbergMarquardtOptions { FunctionTolerance = 1e-14 };
        var token = TestContext.Current.CancellationToken;

        void Decay(ReadOnlySpan<double> point, Span<double> residuals, Span<double> jacobian)
        {
            Assert.InRange(point[0], 0, double.MaxValue);
            Assert.InRange(point[1], 0, double.MaxValue);
            for (var i = 0; i < y.Length; i++)
            {
                var factor = Math.Exp(-i * point[1]);
                var prediction = point[0] * factor;
                residuals[i] = prediction - y[i];
                if (!jacobian.IsEmpty)
                {
                    jacobian[2 * i] = factor;
                    jacobian[2 * i + 1] = -i * prediction;
                }
            }
        }

        var fit = analytic
            ? LevenbergMarquardt.MinimizeBounded(Decay, initial, y.Length, [0, 0], upper, options, token)
            : LevenbergMarquardt.MinimizeBounded((x, r) => Decay(x, r, []), initial, y.Length, [0, 0], upper,
                options, token);

        Assert.True(fit.Converged, $"{fit.Status} after {fit.Evaluations} calls");
        // Use the same absolute tolerances as the generator's checks against the hand solutions.
        Assert.Equal(example.GetProperty("rss").GetDouble(), 2 * fit.Cost, 1e-12);
        var residuals = new double[y.Length];
        var jacobian = new double[2 * y.Length];
        Decay(fit.Point.Span, residuals, jacobian);
        Assert.Equal(residuals, fit.Residuals.ToArray());
        for (var j = 0; j < 2; j++)
        {
            Assert.Equal(expected[j], fit.Point.Span[j], 1e-7);
            var lower = active[j].GetInt32() == -1;
            Assert.Equal(lower ? ActiveBound.Lower : ActiveBound.None, fit.ActiveBounds.Span[j]);
            if (lower)
            {
                Assert.Equal(0, fit.Point.Span[j]);
            }

            double g = 0;
            for (var i = 0; i < y.Length; i++)
            {
                g += residuals[i] * jacobian[2 * i + j];
            }

            Assert.Equal(gradient[j], g, 1e-6);
            Assert.InRange(lower ? Math.Min(g, 0) : g, -1e-6, 1e-6);
        }
    }

    [Fact]
    public void InfiniteSidesPreserveTheUnconstrainedFit()
    {
        static void Model(ReadOnlySpan<double> x, Span<double> r) => r[0] = x[0] * x[0] - 2;
        var free = LevenbergMarquardt.Minimize(Model, [1], 1, null, TestContext.Current.CancellationToken);
        var fit = LevenbergMarquardt.MinimizeBounded(Model, [1], 1, [double.NegativeInfinity], [double.PositiveInfinity]);
        Assert.True(fit.Converged);
        Assert.Equal(free.Point.Span[0], fit.Point.Span[0]);
        Assert.Equal(free.Evaluations, fit.Evaluations);
        Assert.True(free.ActiveBounds.IsEmpty);
        Assert.Equal(ActiveBound.None, fit.ActiveBounds.Span[0]);
    }

    [Theory]
    [InlineData(1e-200)]
    [InlineData(1e200)]
    public void TheBoundIsIndependentOfOverflowOrUnderflowInTheSquaredCost(double scale)
    {
        var fit = LevenbergMarquardt.MinimizeBounded((x, r, j) =>
        {
            r[0] = scale * (x[0] - 3);
            j[0] = scale;
        }, [0], 1, [0], [2]);
        Assert.True(fit.Converged);
        Assert.Equal(2, fit.Point.Span[0]);
        Assert.Equal(scale, fit.ResidualNorm);
    }

    [Fact]
    public void AClippedStepCanSpanMoreThanTheLargestFiniteDouble()
    {
        // The displacement overflows, but its Jacobian-scaled value is only 20.
        var fit = LevenbergMarquardt.MinimizeBounded((x, r, j) =>
        {
            Assert.InRange(x[0], -1e308, 1e308);
            r[0] = 1e-307 * x[0] - 10000;
            j[0] = 1e-307;
        }, [-1e308], 1, [-1e308], [1e308], new() { MaxEvaluations = 2 }, TestContext.Current.CancellationToken);

        Assert.Equal(SolverStatus.Converged, fit.Status);
        Assert.Equal(1e308, fit.Point.Span[0]);
        Assert.Equal(ActiveBound.Upper, fit.ActiveBounds.Span[0]);
        Assert.Equal(-9990, fit.Residuals.Span[0]);
    }

    [Fact]
    public void AProjectedGradientStepCanSpanMoreThanTheLargestFiniteDouble()
    {
        // The Newton step clips to (1e308, 200), increasing the cost. The gradient step
        // crosses the same interval but increases y. On the upper face, 1.01 (y - 300) = 79.
        var fit = LevenbergMarquardt.MinimizeBounded((x, r, j) =>
        {
            Assert.InRange(x[0], -1e308, 1e308);
            r[0] = 1e-307 * x[0] + (x[1] - 300) - 90;
            r[1] = 0.1 * (x[1] - 200);
            j[0] = 1e-307;
            j[1] = 1;
            j[2] = 0;
            j[3] = 0.1;
        }, [-1e308, 300], 2, [-1e308, double.NegativeInfinity], [1e308, double.PositiveInfinity],
            new() { MaxEvaluations = 4 }, TestContext.Current.CancellationToken);

        Assert.Equal(SolverStatus.Converged, fit.Status);
        Assert.Equal(1e308, fit.Point.Span[0]);
        Assert.Equal(300 + 79 / 1.01, fit.Point.Span[1], 1e-9);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACostChangeBelowToleranceCanReleaseABlockedParameter(bool analytic)
    {
        // At (0, -1) descent in x is blocked. Moving y to 1 reduces the squared norm by
        // only 4e-14, but now increasing x to 1 eliminates the entire remaining residual.
        static void Model(ReadOnlySpan<double> x, Span<double> r)
        {
            r[0] = x[0] * x[1] - 1;
            r[1] = 1e-7 * (x[1] - 1);
        }

        var fit = analytic
            ? LevenbergMarquardt.MinimizeBounded((x, r, j) =>
            {
                Model(x, r);
                j[0] = x[1];
                j[1] = x[0];
                j[2] = 0;
                j[3] = 1e-7;
            }, [0, -1], 2, [0, -2], [2, 2])
            : LevenbergMarquardt.MinimizeBounded(Model, [0, -1], 2, [0, -2], [2, 2]);

        Assert.Equal(SolverStatus.Converged, fit.Status);
        Assert.Equal(ActiveBound.None, fit.ActiveBounds.Span[0]);
        Assert.Equal(1, fit.Point.Span[0], 1e-6);
        Assert.Equal(1, fit.Point.Span[1], 1e-6);
        Assert.InRange(fit.Cost, 0, 1e-20);
    }

    [Fact]
    public void AStepBelowToleranceRechecksBlockedDirectionsBeforeTheIterationLimit()
    {
        // A large third coordinate makes the first step tiny in scaled space.
        var fit = LevenbergMarquardt.MinimizeBounded((x, r, j) =>
        {
            r[0] = x[0] * x[1] - 1;
            r[1] = x[1] - 1;
            r[2] = x[2] - 1e13;
            j.Clear();
            j[0] = x[1];
            j[1] = x[0];
            j[4] = j[8] = 1;
        }, [0, -1, 1e13], 3, [0, -2, 0], [2, 2, double.PositiveInfinity],
            new() { MaxIterations = 1 }, TestContext.Current.CancellationToken);
        Assert.Equal(SolverStatus.IterationLimit, fit.Status);
        Assert.Equal(1, fit.Iterations);
        Assert.Equal(1, fit.Point.Span[1], 1e-10);
    }

    [Fact]
    public void ABlockedParameterCanMoveAfterAnotherParameterChanges()
    {
        // At (0, 4) the gradient in x is positive. Once y falls below 3, x must leave its bound.
        var fit = LevenbergMarquardt.MinimizeBounded((x, r, j) =>
        {
            Assert.InRange(x[0], 0, double.MaxValue);
            r[0] = x[0] + x[1] - 3;
            r[1] = x[1] - 1;
            j[0] = j[1] = j[3] = 1;
            j[2] = 0;
        }, [0, 4], 2, [0, double.NegativeInfinity], [double.PositiveInfinity, double.PositiveInfinity]);

        Assert.True(fit.Converged);
        Assert.Equal(2, fit.Point.Span[0], 1e-10);
        Assert.Equal(1, fit.Point.Span[1], 1e-10);
        Assert.Equal(ActiveBound.None, fit.ActiveBounds.Span[0]);
    }

    [Fact]
    public void AProjectedGradientStepAvoidsAnUphillClippedNewtonStep()
    {
        // The unconstrained solution (12, -11) clips to (10, -11), which increases the cost.
        // With x fixed at 10, the normal equation for y is 1.01 y + 9.11 = 0.
        var fit = LevenbergMarquardt.MinimizeBounded((x, r, j) =>
        {
            Assert.True(x[0] <= 10);
            r[0] = x[0] + x[1] - 1;
            r[1] = 0.1 * (x[1] + 11);
            j[0] = j[1] = 1;
            j[2] = 0;
            j[3] = 0.1;
        }, [10, -10], 2, [double.NegativeInfinity, double.NegativeInfinity], [10, double.PositiveInfinity],
            new() { MaxEvaluations = 4 }, TestContext.Current.CancellationToken);

        Assert.True(fit.Converged);
        Assert.Equal(10, fit.Point.Span[0]);
        Assert.Equal(-9.11 / 1.01, fit.Point.Span[1], 1e-10);
    }

    [Fact]
    public void ProjectionAndProbesUsePrivateCopiesAndLeaveFixedCoordinatesAlone()
    {
        double[] lower = [2, 0];
        double[] upper = [2, 1];
        double[] initial = [7, -3];
        var calls = 0;
        var fit = LevenbergMarquardt.MinimizeBounded((x, r) =>
        {
            Assert.Equal(2, x[0]);
            Assert.InRange(x[1], 0, 1);
            if (calls++ == 0)
            {
                Assert.Equal(0, x[1]);
                lower[0] = -5;
                upper[1] = 6;
            }

            r[0] = x[1] - 4;
        }, initial, 1, lower, upper);

        Assert.True(fit.Converged);
        Assert.Equal(ActiveBound.Fixed, fit.ActiveBounds.Span[0]);
        Assert.Equal(ActiveBound.Upper, fit.ActiveBounds.Span[1]);
        Assert.Equal(1, fit.Point.Span[1]);
        Assert.Equal(7, initial[0]);
        Assert.Equal(-3, initial[1]);
        Assert.Equal(calls, fit.Evaluations);
    }

    [Fact]
    public void AnAllFixedFitNeedsOnlyOneEvaluation()
    {
        var fit = LevenbergMarquardt.MinimizeBounded((x, r) => r[0] = x[0] - 3, [5], 1, [1], [1],
            new() { MaxEvaluations = 1 }, TestContext.Current.CancellationToken);
        Assert.True(fit.Converged);
        Assert.Equal(1, fit.Evaluations);
        Assert.Equal(0, fit.Iterations);
        Assert.Equal(2, fit.Cost);
        Assert.Equal(ActiveBound.Fixed, fit.ActiveBounds.Span[0]);
    }

    [Fact]
    public void OneSidedDifferencesCanResolveAMinimumLessThanOneProbeFromTheBound()
    {
        // For d = x - 1, the cost derivative is 1.5 d + d^3 / 8 - 1e-6.
        // An ordinary forward difference in the second residual gives the wrong sign at d = 0.
        var fit = LevenbergMarquardt.MinimizeBounded((x, r) =>
        {
            Assert.InRange(x[0], 1, 2);
            var d = x[0] - 1;
            r[0] = d - 1e-6;
            r[1] = 1 + 0.25 * d * d;
        }, [1], 2, [1], [2], new() { FunctionTolerance = 0 }, TestContext.Current.CancellationToken);
        Assert.True(fit.Converged);
        Assert.Equal(ActiveBound.None, fit.ActiveBounds.Span[0]);
        Assert.Equal(1e-6 / 1.5, fit.Point.Span[0] - 1, 3e-8);
    }

    [Fact]
    public void AOneUlpIntervalAllowsOnlyTheTwoEndpoints()
    {
        var upper = Math.BitIncrement(1.0);
        var fit = LevenbergMarquardt.MinimizeBounded((x, r) =>
        {
            Assert.InRange(x[0], 1, upper);
            r[0] = x[0] - upper;
        }, [1], 1, [1], [upper]);
        Assert.True(fit.Converged);
        Assert.Equal(upper, fit.Point.Span[0]);
        Assert.Equal(0, fit.Cost);
    }

    [Fact]
    public void InvalidBoundsFailBeforeAnyEvaluation()
    {
        static void Check(double[] lower, double[] upper, string parameter)
        {
            Assert.Throws<ArgumentException>(parameter, () => LevenbergMarquardt.MinimizeBounded(
                (x, r) => throw new InvalidOperationException(), [1], 1, lower, upper));
        }

        Check([], [1], "lowerBounds");
        Check([1], [2, 3], "upperBounds");
        Check([double.NaN], [1], "lowerBounds");
        Check([0], [double.NaN], "upperBounds");
        Check([2], [1], "upperBounds");
        Check([double.PositiveInfinity], [double.PositiveInfinity], "lowerBounds");
        Check([double.NegativeInfinity], [double.NegativeInfinity], "upperBounds");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void CancellationStopsBeforeTheNextCallback(int cancelAfter)
    {
        using var source = new CancellationTokenSource();
        if (cancelAfter == 0)
        {
            source.Cancel();
        }

        var calls = 0;
        var error = Assert.Throws<OperationCanceledException>(() => LevenbergMarquardt.MinimizeBounded((x, r) =>
        {
            r[0] = x[0] - 3;
            if (++calls == cancelAfter)
            {
                source.Cancel();
            }
        }, [1], 1, [0], [2], options: null, source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(cancelAfter, calls);
    }

    [Fact]
    public void ExhaustingTheBudgetDuringDifferentiationKeepsTheLastAcceptedResiduals()
    {
        var calls = 0;
        var fit = LevenbergMarquardt.MinimizeBounded((x, r) =>
        {
            calls++;
            r[0] = x[0] - 3;
        }, [1], 1, [0], [2], new() { MaxEvaluations = 2 }, TestContext.Current.CancellationToken);
        Assert.Equal(SolverStatus.EvaluationLimit, fit.Status);
        Assert.Equal(2, calls);
        Assert.Equal(calls, fit.Evaluations);
        Assert.Equal(1, fit.Point.Span[0]);
        Assert.Equal(-2, fit.Residuals.Span[0]);
        Assert.Equal(ActiveBound.None, fit.ActiveBounds.Span[0]);
    }

    [Fact]
    public void ARejectedNonfiniteTrialCountsAndCannotReplaceTheStart()
    {
        var fit = LevenbergMarquardt.MinimizeBounded((x, r, j) =>
        {
            r[0] = x[0] == 0 ? -3 : double.NaN;
            j[0] = 1;
        }, [0], 1, [0], [2], new() { MaxEvaluations = 2 }, TestContext.Current.CancellationToken);
        Assert.Equal(SolverStatus.EvaluationLimit, fit.Status);
        Assert.Equal(2, fit.Evaluations);
        Assert.Equal(0, fit.Iterations);
        Assert.Equal(ActiveBound.Lower, fit.ActiveBounds.Span[0]);
        Assert.Equal(-3, fit.Residuals.Span[0]);
    }

    [Fact]
    public void AnExhaustedBudgetPreventsTheOppositeProbe()
    {
        var calls = 0;
        var fit = LevenbergMarquardt.MinimizeBounded((x, r) =>
        {
            calls++;
            r[0] = x[0] <= 1.000001 ? x[0] - 0.999999 : double.NaN;
        }, [1], 1, [0.999999], [2], new() { MaxEvaluations = 3 }, TestContext.Current.CancellationToken);
        Assert.Equal(SolverStatus.EvaluationLimit, fit.Status);
        Assert.Equal(3, calls);
        Assert.Equal(calls, fit.Evaluations);
        Assert.Equal(1, fit.Point.Span[0]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void TwoNonfiniteProbesLeaveAUsableSecantOnTheOtherSide(int sign)
    {
        var lower = sign > 0 ? 0.999999 : -2;
        var upper = sign > 0 ? 2 : -0.999999;
        var calls = 0;
        var fit = LevenbergMarquardt.MinimizeBounded((x, r) =>
        {
            Assert.InRange(x[0], lower, upper);
            calls++;
            var value = sign * x[0];
            r[0] = value <= 1.000001 ? value - 0.999999 : double.NaN;
        }, [sign], 1, [lower], [upper]);

        Assert.Equal(SolverStatus.Converged, fit.Status);
        Assert.Equal(sign * 0.999999, fit.Point.Span[0]);
        Assert.Equal(0, fit.Cost);
        Assert.Equal(5, calls);
        Assert.Equal(calls, fit.Evaluations);
    }

    [Fact]
    public void NonfiniteValuesAtTheOnlyAvailableProbesStopTheFit()
    {
        var fit = LevenbergMarquardt.MinimizeBounded((x, r) => r[0] = x[0] == 0 ? 1 : double.NaN,
            [0], 1, [0], [double.PositiveInfinity]);
        Assert.Equal(SolverStatus.NonFiniteValue, fit.Status);
        Assert.Equal(1, fit.Residuals.Span[0]);
    }
}
