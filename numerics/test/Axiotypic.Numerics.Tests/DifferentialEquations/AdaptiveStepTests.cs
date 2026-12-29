// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

public sealed class AdaptiveStepTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void AnAdaptiveInitialGuessCanRoundBackToTheStart(OdeMethod method)
    {
        const double Start = 1e16;
        var result = Ode.Solve((_, _) => 1, Start, 0, Start + 2, new() { Method = method, InitialStep = 1 }, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(1, result.AcceptedSteps);
        Assert.Equal(2, result.FinalValue);
    }

    [Fact]
    public void RelativeErrorCanRejectAStepWhenBothErrorAndScaleRoundToZero()
    {
        // In units of double.Epsilon the RK23 slopes are 0, 4, 9 and 16. The rounded endpoint is 3,
        // so the embedded error 1/3 exceeds the scale 3/16.
        var result = Ode.Solve(static (t, _) => 64 * double.Epsilon * t * t, 0, 0, 0.5, new()
        {
            Method = OdeMethod.RK23,
            InitialStep = 0.5,
            RelativeTolerance = 1.0 / 16,
            AbsoluteTolerance = 0,
            MaxSteps = 1,
        }, Token);
        Assert.Equal(OdeStatus.StepLimit, result.Status);
        Assert.Equal(1, result.RejectedSteps);
        Assert.Equal(0, result.AcceptedSteps);
    }

    [Fact]
    public void DormandPrinceNormalizesTheErrorBeforeTheScaleOverflows()
    {
        // The fifth-order rule integrates t^4 exactly. Over this short step the error in units of
        // MaxValue is 71/270000 divided by 16 and the scale is 1 + 1/80.
        var result = Ode.Solve(static (t, _) => Math.Pow(16 * t, 4) * double.MaxValue, 0, 0, 1.0 / 16, new()
        {
            InitialStep = 1.0 / 16,
            RelativeTolerance = 1,
            AbsoluteTolerance = double.MaxValue,
        }, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(1, result.AcceptedSteps);
        Assert.Equal(71.0 / 270000 / 16 / (1 + 1.0 / 80), result.LastErrorNorm!.Value, 1e-16);
    }

    [Fact]
    public void ErrorNormCanHaveAnOverflowingScale()
    {
        // In units of MaxValue the embedded error is 1/24 and the scale is 1/4 + 5/6.
        var result = Ode.Solve(static (t, _) => double.MaxValue * t * t, 0, double.MaxValue / 2, 1, new()
        {
            Method = OdeMethod.RK23,
            InitialStep = 1,
            RelativeTolerance = 1,
            AbsoluteTolerance = double.MaxValue / 4,
        }, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(1.0 / 26, result.LastErrorNorm!.Value, 1e-15);
    }

    [Theory]
    [InlineData(OdeMethod.RK23, 1)]
    [InlineData(OdeMethod.RK23, -1)]
    [InlineData(OdeMethod.RK45, 1)]
    [InlineData(OdeMethod.RK45, -1)]
    public void RetryCanUseTheSmallestRepresentableStep(OdeMethod method, int direction)
    {
        // The four-unit trial leaves the domain. Shrinking by a factor of five would round back to start,
        // but two steps of one spacing each stay in the domain.
        const double Start = 1e16;
        var target = Start + direction * 4;
        var options = new OdeOptions { Method = method, InitialStep = 4, RelativeTolerance = 0, AbsoluteTolerance = 1 };
        var result = Ode.Solve(Rate, Start, 1, target, options, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(1, result.RejectedSteps);
        Assert.Equal([Start, Start + direction * 2, target], result.StepTimes.ToArray());
        Assert.Equal(Ode.Solve(Rate, Start, 1, target, options with { MaxStep = 2 }, Token).FinalValue, result.FinalValue);

        double Rate(double t, double y) => y < 0 ? double.NaN : -direction * 0.4375 * y;
    }

    [Fact]
    public void DormandPrinceStagesCanUseAWeightedSlopeBeyondTheFiniteRange()
    {
        // The fifth stage slope exceeds MaxValue. Its increment fits, and the fifth-order rule
        // integrates this quartic exactly. Include both whole vectors and a scalar remainder.
        var options = new OdeOptions
        {
            InitialStep = 0.25,
            MinStep = 0.25,
            AbsoluteTolerance = 1e306,
            RelativeTolerance = 0,
        };
        var result = Ode.Solve(static (t, _, dy) =>
        {
            var factor = 1 - 2 * Math.Pow(4 * t, 4);
            for (var i = 0; i < dy.Length; i++)
            {
                dy[i] = i % 2 == 0 ? factor * double.MaxValue : factor;
            }
        }, 0, new double[37], 0.25, options, Token);

        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(1, result.AcceptedSteps);
        for (var i = 0; i < result.FinalState.Length; i++)
        {
            Assert.Equal(0.15, result.FinalState[i] / (i % 2 == 0 ? double.MaxValue : 1), 1e-14);
        }
    }

    [Theory]
    [InlineData(OdeMethod.RK23, 3)]
    [InlineData(OdeMethod.RK45, 5)]
    public void HalvingTheMaximumStepRecoversTheHigherOrderFormula(OdeMethod method, int order)
    {
        var coarse = Error(32);
        var fine = Error(64);
        Assert.Equal(order, Math.Log2(coarse / fine), 0.12);

        double Error(int count)
        {
            var options = new OdeOptions
            {
                Method = method,
                InitialStep = 2.0 / count,
                MaxStep = 2.0 / count,
                RelativeTolerance = 0,
                AbsoluteTolerance = 1,
                DenseOutput = false,
            };
            var result = Ode.Solve(static (_, y) => y, 0, 1, 2, options);
            Assert.Equal(OdeStatus.Converged, result.Status);
            Assert.Equal(count, result.AcceptedSteps);
            Assert.Equal(0, result.RejectedSteps);
            return Math.Abs(Math.Exp(2) - result.FinalValue);
        }
    }

    [Theory]
    [InlineData(OdeMethod.RK23, 2, 1.0 / 24)]
    [InlineData(OdeMethod.RK45, 4, 71.0 / 270000)]
    public void EmbeddedErrorUsesTheScaledRootMeanSquare(OdeMethod method, int power, double error)
    {
        // One unit step for t^power is exact in the higher order quadrature.
        // The lower order formula gives an error determined by its moment of that order.
        var options = new OdeOptions
        {
            Method = method,
            InitialStep = 1,
            RelativeTolerance = 0,
            AbsoluteTolerance = 1e-15,
            AbsoluteTolerances = new double[] { 1, 2, 3 },
        };
        var times = new List<double>();
        var result = Ode.Solve((t, _, derivative) =>
        {
            times.Add(t);
            derivative[0] = Math.Pow(t, power);
            derivative[1] = -3 * derivative[0];
            derivative[2] = 0;
        }, 0, [0, 0, 1], 1, options, Token);

        double[] expectedTimes = method == OdeMethod.RK23 ? [0, 0.5, 0.75, 1] : [0, 0.2, 0.3, 0.8, 8.0 / 9, 1, 1];
        Assert.Equal(expectedTimes, times);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(1, result.AcceptedSteps);
        Assert.Equal(1.0 / (power + 1), result.FinalState[0], 1e-15);
        Assert.Equal(-3.0 / (power + 1), result.FinalState[1], 1e-15);
        Assert.Equal(1, result.FinalState[2]);
        Assert.Equal(error * Math.Sqrt((1 + 1.5 * 1.5) / 3), result.LastErrorNorm ?? double.NaN, 1e-15);
    }

    [Theory]
    [InlineData(OdeMethod.RK23, 3)]
    [InlineData(OdeMethod.RK45, 6)]
    public void RetriesReuseTheInitialDerivativeAndNeverAdvanceTheState(OdeMethod method, int callsPerAttempt)
    {
        var options = new OdeOptions
        {
            Method = method,
            InitialStep = 2,
            RelativeTolerance = 1e-9,
            AbsoluteTolerance = 1e-12,
        };
        var calls = 0;
        var result = Ode.Solve((_, y) =>
        {
            calls++;
            return y;
        }, 0, 1, 2, options, Token);

        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.True(result.RejectedSteps > 0);
        Assert.Equal(result.AcceptedSteps + 1, result.StepTimes.Length);
        Assert.Equal(1 + callsPerAttempt * (result.AcceptedSteps + result.RejectedSteps), calls);
        Assert.Equal(calls, result.Evaluations);
        Assert.Equal(Math.Exp(2), result.FinalValue, 5e-8);
        Assert.InRange(result.LastErrorNorm ?? double.NaN, 0, 1);
    }

    [Theory]
    [InlineData(OdeMethod.RK23, 3)]
    [InlineData(OdeMethod.RK45, 6)]
    public void AutomaticProbeAndStagesStayInsideTheBackwardInterval(OdeMethod method, int callsPerAttempt)
    {
        var options = new OdeOptions { Method = method, MaxStep = 0.125 };
        var times = new List<double>();
        var result = Ode.Solve((t, _) =>
        {
            times.Add(t);
            return 1;
        }, 2, 1000, 1.5, options, Token);

        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(2, times[0]);
        Assert.InRange(times[1], 1.875, Math.BitDecrement(2));
        Assert.All(times, t => Assert.InRange(t, 1.5, 2));
        Assert.Equal(2 + callsPerAttempt * result.AcceptedSteps, result.Evaluations);
        Assert.Equal(times.Count, result.Evaluations);
        Assert.Equal(0, result.RejectedSteps);
        Assert.Equal(999.5, result.FinalValue, 1e-12);
        for (var i = 1; i < result.StepTimes.Length; i++)
        {
            Assert.InRange(result.StepTimes[i - 1] - result.StepTimes[i], double.Epsilon, 0.125);
        }
    }

    [Theory]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void TighteningTolerancesImprovesTheLogisticSolution(OdeMethod method)
    {
        // y(0) = 1/10, y' = y (1 - y).
        var expected = 1 / (1 + 9 * Math.Exp(-3));
        var loose = new OdeOptions { Method = method, RelativeTolerance = 1e-3, AbsoluteTolerance = 1e-5 };
        var tight = loose with { RelativeTolerance = 1e-10, AbsoluteTolerance = 1e-12 };
        var coarse = Ode.Solve(static (_, y) => y * (1 - y), 0, 0.1, 3, loose, Token);
        var fine = Ode.Solve(static (_, y) => y * (1 - y), 0, 0.1, 3, tight, Token);
        Assert.Equal(OdeStatus.Converged, coarse.Status);
        Assert.Equal(OdeStatus.Converged, fine.Status);
        Assert.True(fine.AcceptedSteps > coarse.AcceptedSteps);
        Assert.True(Math.Abs(fine.FinalValue - expected) < Math.Abs(coarse.FinalValue - expected));
        Assert.Equal(expected, fine.FinalValue, 1e-9);
    }

    [Theory]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void RelativeOnlyControlAllowsAZeroComponent(OdeMethod method)
    {
        var options = new OdeOptions { Method = method, AbsoluteTolerance = 0 };
        var result = Ode.Solve(static (_, _, dy) =>
        {
            dy[0] = 0;
            dy[1] = 1;
        }, 0, [0, 0], 1, options, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(0, result.RejectedSteps);
        Assert.Equal(0, result.LastErrorNorm);
        Assert.Equal(0, result.FinalState[0]);
        Assert.Equal(1, result.FinalState[1], 1e-15);
    }

    [Theory]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void ConstantDerivativesPreserveFiniteExtremeValues(OdeMethod method)
    {
        var options = new OdeOptions { Method = method, InitialStep = 0.25 };
        var result = Ode.Solve(static (_, _) => double.MaxValue, 0, 0, 0.25, options, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(1, result.AcceptedSteps);
        Assert.Equal(0, result.LastErrorNorm);
        Assert.Equal(double.MaxValue / 4, result.FinalValue);
        Assert.Equal(double.MaxValue / 8, result.Evaluate(0.125));
    }

    [Theory]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void OppositeExtremeSlopesCancelWithoutOverflow(OdeMethod method)
    {
        // The exact solution is MaxValue * t * (1 - t), and each slope is finite.
        var options = new OdeOptions { Method = method, InitialStep = 1, AbsoluteTolerance = 1e300 };
        var result = Ode.Solve(static (t, _) => double.MaxValue * (1 - 2 * t), 0, 0, 1, options, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(1, result.AcceptedSteps);
        Assert.Equal(0, result.FinalValue / double.MaxValue, 1e-14);
        Assert.Equal(0.25, result.Evaluate(0.5) / double.MaxValue, 1e-14);
    }

    [Theory]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void AutomaticSelectionCanTakeASingleRepresentableTimeIncrement(OdeMethod method)
    {
        const double Start = 1e16;
        var target = Math.BitIncrement(Start);
        var result = Ode.Solve(static (_, _) => 1, Start, 0, target, new OdeOptions { Method = method }, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(1, result.AcceptedSteps);
        Assert.Equal(target - Start, result.FinalValue);
        Assert.Equal(target, result.FinalTime);
    }

    [Theory]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void AutomaticSelectionPreservesSubnormalIntervals(OdeMethod method)
    {
        var result = Ode.Solve(static (_, _) => double.MaxValue, 0, 0, -double.Epsilon,
            new OdeOptions { Method = method }, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(1, result.AcceptedSteps);
        Assert.Equal(-double.Epsilon * double.MaxValue, result.FinalValue);
        Assert.Equal(-double.Epsilon, result.FinalTime);
    }

    // The solutions stay positive, but trial stages reach states where the root or logarithm is NaN.
    // SciPy's solve_ivp shortens the step too, and gives these values with the same tolerances.
    [Theory]
    [InlineData(OdeMethod.RK45, 2.5378049418e-5)]
    [InlineData(OdeMethod.RK23, 7.590076713e-6)]
    public void ATrialBelowZeroShortensTheStepForASquareRoot(OdeMethod method, double expected)
    {
        var options = new OdeOptions { Method = method, RelativeTolerance = 1e-3, AbsoluteTolerance = 1e-6 };
        var result = Ode.Solve(static (_, y) => -Math.Sqrt(y), 0, 1, 1.99, options, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.True(result.RejectedSteps > 0);
        Assert.Equal(expected, result.FinalValue, 1e-12);
    }

    [Theory]
    [InlineData(OdeMethod.RK45, 1000, 1e-3, 1e-6, 0, 1.0001090888808)]
    [InlineData(OdeMethod.RK45, 20, 1e-6, 1e-9, 0.5, 1.0000000646742377)]
    [InlineData(OdeMethod.RK23, 20, 1e-6, 1e-9, 0.5, 1.0000005846047)]
    public void ATrialBelowZeroShortensTheStepForALogarithm(OdeMethod method, double rate, double relative,
        double absolute, double initialStep, double expected)
    {
        var options = new OdeOptions
        {
            Method = method,
            RelativeTolerance = relative,
            AbsoluteTolerance = absolute,
            InitialStep = initialStep,
        };
        var result = Ode.Solve((_, y) => -rate * Math.Log(y), 0, 2, 1, options, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.True(result.RejectedSteps > 0);
        Assert.Equal(expected, result.FinalValue, 1e-11);
    }

    [Theory]
    [InlineData(OdeMethod.RK23, 10, 1e-4)]
    [InlineData(OdeMethod.RK45, 10, 1e-4)]
    [InlineData(OdeMethod.RK23, 1000, 2e-3)]
    [InlineData(OdeMethod.RK45, 1000, 2e-3)]
    public void ASolutionThatReachesTheEdgeOfTheDomainStopsThere(OdeMethod method, double edge, double tolerance)
    {
        // A short step rounds away in the first component, but not in the second.
        var result = Ode.Solve((_, y, dy) =>
        {
            dy[0] = -(1 + Math.Sqrt(y[0] - edge));
            dy[1] = 1;
        }, 0, [edge + 5, 0], 30, new OdeOptions { Method = method }, Token);
        Assert.Equal(OdeStatus.NonFiniteDerivative, result.Status);
        Assert.InRange(result.Evaluations, 1, 1500);
        Assert.Equal(edge, result.FinalState[0], tolerance);
        Assert.Equal(2 * (Math.Sqrt(5) - Math.Log(1 + Math.Sqrt(5))), result.FinalTime, tolerance);
    }

    [Theory]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void ASolutionThatTouchesTheEdgeOfTheDomainContinues(OdeMethod method)
    {
        // y = 10 + (t - 1.3)^2 reaches the edge at 1.3, where the slope is zero.
        var result = Ode.Solve((t, y) => y < 10 ? double.NaN : 2 * (t - 1.3), 0, 10 + 1.3 * 1.3, 4,
            new OdeOptions { Method = method }, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.True(result.RejectedSteps > 0);
        Assert.Equal(10 + 2.7 * 2.7, result.FinalValue, 1e-5);
    }

    [Theory]
    [InlineData(OdeMethod.RK23, 0, 0)]
    [InlineData(OdeMethod.RK45, 0, 0)]
    [InlineData(OdeMethod.RK23, 1, 0.25)]
    [InlineData(OdeMethod.RK45, 1, 0.25)]
    public void ADerivativeThatIsNeverFiniteStopsAtTheSmallestStep(OdeMethod method, double start, double initialStep)
    {
        var calls = 0;
        var result = Ode.Solve((t, _) =>
        {
            calls++;
            return t == start ? 1 : double.NaN;
        }, start, 1, start + 3, new OdeOptions { Method = method, InitialStep = initialStep }, Token);
        Assert.Equal(OdeStatus.NonFiniteDerivative, result.Status);
        Assert.Equal(calls, result.Evaluations);
        Assert.InRange(calls, 3, 1000);
        Assert.Equal(0, result.AcceptedSteps);
        Assert.Equal(start, result.FinalTime);
        Assert.Equal(1, result.FinalValue);
        Assert.Null(result.LastErrorNorm);
    }
}
