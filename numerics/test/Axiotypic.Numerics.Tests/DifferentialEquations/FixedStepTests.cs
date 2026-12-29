// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

public sealed class FixedStepTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(OdeMethod.Euler, 1, 2.0)]
    [InlineData(OdeMethod.Midpoint, 2, 3.0)]
    [InlineData(OdeMethod.RK4, 4, 3.4166666666666665)]
    public void StagesUseTheCorrectTimesAndProvisionalStates(OdeMethod method, int stages, double expected)
    {
        var calls = new List<(double Time, double State)>();
        var result = Ode.Solve(Rate, 0, 1, 1, new OdeOptions { Method = method, InitialStep = 1 }, Token);

        (double, double)[] samples = [(0, 1), (0.5, 1.5), (0.5, 2), (1, 3.5)];
        Assert.Equal(samples[..stages], calls);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(stages, result.Evaluations);
        Assert.Equal(1, result.AcceptedSteps);
        Assert.Equal(0, result.RejectedSteps);
        Assert.Equal(expected, result.FinalValue, 1e-15);

        double Rate(double time, double state)
        {
            calls.Add((time, state));
            return time + state;
        }
    }

    [Theory]
    [InlineData(OdeMethod.Euler, 1)]
    [InlineData(OdeMethod.Midpoint, 2)]
    [InlineData(OdeMethod.RK4, 4)]
    public void HalvingTheStepRecoversTheOrderOnANonautonomousEquation(OdeMethod method, int order)
    {
        // y' = 2 t y, y(0) = 1 gives y(t) = exp(t²).
        var coarse = Error(32);
        foreach (var steps in new[] { 64, 128, 256 })
        {
            var fine = Error(steps);
            Assert.Equal(order, Math.Log2(coarse / fine), 0.05);
            coarse = fine;
        }

        double Error(int steps)
        {
            var options = new OdeOptions { Method = method, InitialStep = 1.0 / steps, DenseOutput = false };
            var result = Ode.Solve(static (t, y) => 2 * t * y, 0, 1, 1, options);
            Assert.Equal(OdeStatus.Converged, result.Status);
            Assert.Equal(steps, result.AcceptedSteps);
            return Math.Abs(result.FinalValue - Math.E);
        }
    }

    [Theory]
    [InlineData(OdeMethod.Euler, 1)]
    [InlineData(OdeMethod.Midpoint, 2)]
    [InlineData(OdeMethod.RK4, 4)]
    public void BackwardIntegrationShortensOnlyTheLastStep(OdeMethod method, int stages)
    {
        var options = new OdeOptions { Method = method, MaxStep = 0.375, MinStep = 0.25 };
        var times = new List<double>();
        var result = Ode.Solve((t, _) =>
        {
            times.Add(t);
            return 2;
        }, 1.125, 3, -0.125, options, Token);

        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(-0.125, result.FinalTime);
        Assert.Equal(0.5, result.FinalValue);
        Assert.Equal(4, result.AcceptedSteps);
        Assert.Equal(0, result.RejectedSteps);
        Assert.Equal(4 * stages, result.Evaluations);
        Assert.Equal(result.Evaluations, times.Count);
        Assert.Equal([1.125, 0.75, 0.375, 0], times.Where((_, i) => i % stages == 0));
        Assert.All(times, t => Assert.InRange(t, -0.125, 1.125));
    }

    [Theory]
    [InlineData(1, 0, 1.0 / 3, 3)]
    [InlineData(3, 0, 0.3, 10)]
    [InlineData(0, 0.9, 0.3, 3)]
    [InlineData(0, 0.90000001, 0.3, 4)]
    [InlineData(1.7e9, 1.7e9 + 1, 0.1, 10)]
    [InlineData(1.7e9 + 1, 1.7e9, 0.1, 10)]
    [InlineData(2461000.5, 2461010.5, 0.01, 1000)]
    [InlineData(0.1, 0.15000000000000002, 0.01, 5)]
    [InlineData(53, 85.9, 0.7, 47)]
    [InlineData(-0.366, -0.4, 0.001, 34)]
    public void FinalGridPointDoesNotRequireASpuriousExtraStep(double start, double end, double step, int steps)
    {
        // Without an initial step, a fixed method uses the largest one.
        foreach (var options in new[]
        {
            new OdeOptions { Method = OdeMethod.RK4, InitialStep = step, MaxSteps = steps },
            new OdeOptions { Method = OdeMethod.RK4, MaxStep = step, MaxSteps = steps },
            new OdeOptions { Method = OdeMethod.RK4, MinStep = step, MaxStep = step, MaxSteps = steps },
        })
        {
            var result = Ode.Solve(static (_, _) => 1, start, 0, end, options, Token);
            Assert.Equal(OdeStatus.Converged, result.Status);
            Assert.Equal(end, result.FinalTime);
            Assert.Equal(end - start, result.FinalValue, 1e-15);
            Assert.Equal(steps, result.AcceptedSteps);
            Assert.Equal(4 * steps, result.Evaluations);
        }
    }

    [Theory]
    [InlineData(OdeMethod.Euler, 0.013)]
    [InlineData(OdeMethod.Midpoint, 3.1e-5)]
    [InlineData(OdeMethod.RK4, 1e-10)]
    public void CoupledComponentsAdvanceFromTheSameStage(OdeMethod method, double tolerance)
    {
        double[] initial = [1, 0];
        var options = new OdeOptions { Method = method, InitialStep = 1.0 / 128, DenseOutput = false };
        var result = Ode.Solve(Oscillator, 0, initial, 4, options, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(512, result.AcceptedSteps);
        Assert.Equal([1.0, 0.0], initial);
        Assert.Equal(Math.Cos(4), result.FinalState[0], tolerance);
        Assert.Equal(-Math.Sin(4), result.FinalState[1], tolerance);

        static void Oscillator(double time, ReadOnlySpan<double> y, Span<double> dy)
        {
            Assert.Equal(2, y.Length);
            Assert.Equal(2, dy.Length);
            dy[0] = y[1];
            dy[1] = -y[0];
        }
    }

    [Theory]
    [InlineData(OdeMethod.Euler, 2)]
    [InlineData(OdeMethod.Midpoint, 4)]
    [InlineData(OdeMethod.RK4, 7)]
    [InlineData(OdeMethod.RK4, 8)]
    public void NonFiniteStageLeavesTheLastCompleteStepIntact(OdeMethod method, int badCall)
    {
        var options = new OdeOptions { Method = method, InitialStep = 0.25 };
        var calls = 0;
        var result = Ode.Solve((_, _) => ++calls == badCall ? double.PositiveInfinity : 2,
            0, 1, 1, options, Token);
        Assert.Equal(OdeStatus.NonFiniteDerivative, result.Status);
        Assert.Equal(badCall, calls);
        Assert.Equal(calls, result.Evaluations);
        Assert.Equal(1, result.AcceptedSteps);
        Assert.Equal(0.25, result.FinalTime);
        Assert.Equal(1.5, result.FinalValue);
    }

    [Fact]
    public void Rk4PreservesFiniteUpdatesWhenTheUnnormalizedSumOverflows()
    {
        var options = new OdeOptions { Method = OdeMethod.RK4, InitialStep = 0.25 };
        var result = Ode.Solve(static (_, _) => double.MaxValue, 0, 0, 0.25, options, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(double.MaxValue / 4, result.FinalValue);
        Assert.Equal(double.MaxValue / 8, result.Evaluate(0.125));
    }

    [Theory]
    [InlineData(OdeMethod.Midpoint)]
    [InlineData(OdeMethod.RK4)]
    public void SubnormalTimeStepPreservesTheHalfStepState(OdeMethod method)
    {
        var options = new OdeOptions { Method = method, InitialStep = double.Epsilon };
        var states = new List<double>();
        var result = Ode.Solve((_, y) =>
        {
            states.Add(y);
            return double.MaxValue;
        }, 0, 0, double.Epsilon, options, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(double.Epsilon * double.MaxValue / 2, states[1]);
        Assert.Equal(double.Epsilon * double.MaxValue, result.FinalValue);
    }
}
