// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

public sealed class DenseOutputTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AFiniteCubicValueCanHaveAnOverflowingWeightedSlope()
    {
        // In units of MaxValue the stages are 1, 1, 1, -1. The cubic at t = 1/2 is 7/12,
        // even though its average slope from zero is 7/6.
        var options = new OdeOptions { Method = OdeMethod.RK4, InitialStep = 1 };
        var solution = Ode.Solve(Rate, 0, 0, 1, options, Token);
        Assert.Equal(OdeStatus.Converged, solution.Status);
        Assert.Equal(7.0 / 12, solution.Evaluate(0.5) / double.MaxValue, 1e-14);

        var stopped = Ode.Solve(Rate, 0, 0, 1, options with
        {
            DenseOutput = false,
            Events = [new((t, _) => t - 0.5, IsTerminal: true)],
        }, Token);
        Assert.Equal(OdeStatus.TerminalEvent, stopped.Status);
        Assert.Equal(0.5, stopped.FinalTime);
        Assert.Equal(solution.Evaluate(0.5), stopped.FinalValue);

        static double Rate(double t, double y) => Math.Min(1, 3 - 4 * t) * double.MaxValue;
    }

    [Theory]
    [InlineData(OdeMethod.Euler, 1)]
    [InlineData(OdeMethod.Midpoint, 2)]
    [InlineData(OdeMethod.RK4, 3)]
    [InlineData(OdeMethod.RK23, 3)]
    [InlineData(OdeMethod.RK45, 4)]
    public void SingleStepReproducesPolynomialsOfTheInterpolationDegree(OdeMethod method, int degree)
    {
        // Accept one large step in either direction to isolate interpolation from step control.
        var options = new OdeOptions { Method = method, InitialStep = 2, AbsoluteTolerance = 10 };
        foreach (var start in new[] { -1.0, 1.0 })
        {
            var solution = Ode.Solve((t, _) => degree * Math.Pow(t, degree - 1),
                start, Math.Pow(start, degree), -start, options, Token);
            Assert.Equal(OdeStatus.Converged, solution.Status);
            Assert.Equal(1, solution.AcceptedSteps);
            for (var i = -16; i <= 16; i++)
            {
                var t = i / 16.0;
                Assert.Equal(Math.Pow(t, degree), solution.Evaluate(t), 3e-14);
            }
        }
    }

    [Fact]
    public void ClassicalRungeKuttaUsesTheFourthStageForItsFinalSlope()
    {
        // y' = y with h = 1 has stages 1, 3/2, 7/4, 11/4 and increment 41/24.
        var solution = Ode.Solve((_, y) => y, 0, 1, 1, new() { Method = OdeMethod.RK4, InitialStep = 1 }, Token);
        Assert.Equal(157.0 / 96, solution.Evaluate(0.5), 1e-15);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BatchQueriesKeepCallerOrderComponentsAndSnapshots(bool backwards)
    {
        var calls = 0;
        var start = backwards ? 2.0 : 0.0;
        double[] initial = [start * start, 2 * start, 42];
        var solution = Ode.Solve(Derivative, start, initial, 2 - start,
            new() { Method = OdeMethod.RK4, InitialStep = 0.25 }, Token);
        Array.Fill(initial, double.NaN);
        var evaluations = calls;
        double[] times = [0.625, 2, 0.5, 0.625, 0, 1.8125, 1.5];
        var output = new double[3 * times.Length + 1];
        output[^1] = -7;
        solution.Evaluate(times, output);
        for (var i = 0; i < times.Length; i++)
        {
            Assert.Equal(times[i] * times[i], output[3 * i], 1e-14);
            Assert.Equal(2 * times[i], output[3 * i + 1]);
            Assert.Equal(42, output[3 * i + 2]);
        }

        Assert.Equal(-7, output[^1]);
        Assert.Equal(8, solution.AcceptedSteps);
        Assert.Equal(evaluations, calls);

        void Derivative(double t, ReadOnlySpan<double> y, Span<double> dy)
        {
            calls++;
            dy[0] = y[1];
            dy[1] = 2;
            dy[2] = 0;
        }
    }

    [Theory]
    [InlineData(OdeMethod.Euler)]
    [InlineData(OdeMethod.Midpoint)]
    [InlineData(OdeMethod.RK4)]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void LargeConstantSlopeKeepsRepresentableInteriorValuesFinite(OdeMethod method)
    {
        // h*f overflows even though every state lies within the finite range.
        var solution = Ode.Solve((_, _) => 1e308, 0, -1e308, 2,
            new() { Method = method, InitialStep = 2 }, Token);
        Assert.Equal(OdeStatus.Converged, solution.Status);
        Assert.Equal(1, solution.AcceptedSteps);
        Assert.Equal(-5e307, solution.Evaluate(0.5));
        Assert.Equal(0, solution.Evaluate(1));
        Assert.Equal(5e307, solution.Evaluate(1.5));
    }

    [Fact]
    public void OppositeMidpointSlopesCanDifferByMoreThanTheFiniteRange()
    {
        var solution = Ode.Solve((t, _) => (1 - 4 * t) * double.MaxValue, 0, 0, 1,
            new() { Method = OdeMethod.Midpoint, InitialStep = 1 }, Token);
        Assert.Equal(0.125 * double.MaxValue, solution.Evaluate(0.25));
        Assert.Equal(0, solution.Evaluate(0.5));
    }

    [Theory]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void DenseHistoryIncludesOnlyAcceptedStepsAndLeavesTheSolveUnchanged(OdeMethod method)
    {
        var options = new OdeOptions
        {
            Method = method,
            InitialStep = 3,
            AbsoluteTolerance = 1e-10,
            RelativeTolerance = 1e-9,
        };
        var dense = Ode.Solve((_, y) => -y, 0, 1, 3, options, Token);
        var sparse = Ode.Solve((_, y) => -y, 0, 1, 3, options with { DenseOutput = false }, Token);
        Assert.True(dense.RejectedSteps > 0);
        Assert.Equal(sparse.FinalValue, dense.FinalValue);
        Assert.Equal(sparse.Evaluations, dense.Evaluations);
        Assert.Equal(dense.AcceptedSteps + 1, dense.StepTimes.Length);
        Assert.True(sparse.StepTimes.IsEmpty);
        for (var i = 1; i < dense.StepTimes.Length; i++)
        {
            var left = dense.StepTimes[i - 1];
            var right = dense.StepTimes[i];
            Assert.True(left < right);
            var t = left + 0.3 * (right - left);
            Assert.Equal(Math.Exp(-t), dense.Evaluate(t), 3e-9);
        }
    }
}
