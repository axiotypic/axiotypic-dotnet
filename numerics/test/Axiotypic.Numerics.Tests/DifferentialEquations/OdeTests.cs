// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

public sealed class OdeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ValidatesProblemBeforeCallingTheDerivative()
    {
        Assert.Throws<ArgumentNullException>(() => Ode.Solve(null!, 0, 1, 1, null, Token));
        Assert.Throws<ArgumentNullException>(() => Ode.Solve(null!, 0, [1], 1, null, Token));
        Assert.Throws<ArgumentOutOfRangeException>("initialValue", () => Ode.Solve((_, y) => y, 0, double.NaN, 1, null, Token));
        Assert.Throws<ArgumentException>(() => Ode.Solve(Unexpected, 0, [], 1, null, Token));
        Assert.Throws<ArgumentException>(() => Ode.Solve(Unexpected, 0, [1, double.NaN], 1, null, Token));
        Assert.Throws<ArgumentException>(() => Ode.Solve(Unexpected, 0, [double.PositiveInfinity], 1, null, Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ode.Solve(Unexpected, double.NaN, [1], 1, null, Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ode.Solve(Unexpected, 0, [1], double.NegativeInfinity, null, Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ode.Solve(Unexpected, -double.MaxValue, [1], double.MaxValue, null, Token));

        static void Unexpected(double time, ReadOnlySpan<double> y, Span<double> dy) => Assert.Fail();
    }

    [Fact]
    public void RejectsInvalidMethodStepTolerancesLimitsAndEvents()
    {
        OdeOptions[] invalid =
        [
            new() { Method = (OdeMethod)99 },
            new() { Method = OdeMethod.Midpoint },
            new() { InitialStep = -1 },
            new() { InitialStep = double.NaN },
            new() { MaxStep = 0 },
            new() { MaxStep = double.NaN },
            new() { MinStep = double.NegativeInfinity },
            new() { MinStep = 2, MaxStep = 1 },
            new() { AbsoluteTolerance = -1 },
            new() { RelativeTolerance = double.NaN },
            new() { AbsoluteTolerance = 0, RelativeTolerance = 0 },
            new() { AbsoluteTolerances = new double[] { 1, 2 } },
            new() { AbsoluteTolerances = new double[] { double.PositiveInfinity } },
            new() { AbsoluteTolerances = new double[] { 0 }, RelativeTolerance = 0 },
            new() { MaxSteps = 0 },
            new() { MaxEvaluations = -1 },
            new() { Events = null! },
            new() { Events = [null!] },
            new() { Events = [new(null!)] },
            new() { Events = [new((_, y) => y[0], (OdeEventDirection)17)] },
        ];
        foreach (var options in invalid)
        {
            Assert.ThrowsAny<ArgumentException>(() => Ode.Solve((_, _) => throw new InvalidOperationException(),
                0, 1, 1, options, Token));
        }
    }

    [Fact]
    public void ZeroIntervalRetainsInitialStateWithoutEvaluations()
    {
        double[] initial = [1, 2];
        var result = Ode.Solve((_, _, _) => Assert.Fail(), 7, initial, 7, null, Token);
        initial[0] = -1;
        Assert.True(result.Succeeded);
        Assert.Equal(0, result.Evaluations);
        Assert.Equal(0, result.AcceptedSteps);
        Assert.Equal(0, result.RejectedSteps);
        Assert.Null(result.LastErrorNorm);
        Assert.Equal([7.0], result.StepTimes.ToArray());
        Assert.Equal([1.0, 2], result.FinalState.ToArray());
        Assert.Throws<InvalidOperationException>(() => result.Evaluate(7));
        Assert.Throws<InvalidOperationException>(() => result.FinalValue);
        double[] samples = new double[4];
        result.Evaluate([7, 7], samples);
        Assert.Equal([1.0, 2, 1, 2], samples);
    }

    [Theory]
    [InlineData(OdeMethod.Euler, 0, 1)]
    [InlineData(OdeMethod.Midpoint, 0, 2)]
    [InlineData(OdeMethod.RK4, 0, 4)]
    [InlineData(OdeMethod.RK23, 1, 3)]
    [InlineData(OdeMethod.RK45, 1, 6)]
    public void EvaluationLimitRetainsLastCompleteStep(OdeMethod method, int start, int cost)
    {
        var options = new OdeOptions { Method = method, InitialStep = 0.25, MaxEvaluations = start + 2 * cost - 1 };
        var calls = 0;
        var result = Ode.Solve((_, _) =>
        {
            calls++;
            return 1;
        }, 0, 1, 2, options, Token);
        Assert.False(result.Succeeded);
        Assert.Equal(OdeStatus.EvaluationLimit, result.Status);
        Assert.Equal(1, result.AcceptedSteps);
        Assert.Equal(start + cost, calls);
        Assert.Equal(calls, result.Evaluations);
        Assert.Equal(0.25, result.FinalTime);
        Assert.Equal(1.25, result.FinalValue);
        Assert.Equal(1.125, result.Evaluate(0.125));
        Assert.Throws<ArgumentOutOfRangeException>(() => result.Evaluate(0.5));
    }

    [Fact]
    public void InitialProbeAndRejectedTrialsConsumeTheirBudgets()
    {
        var noProbe = Ode.Solve((_, y) => y, 0, 1, 1, new OdeOptions { MaxEvaluations = 1 }, Token);
        Assert.Equal(OdeStatus.EvaluationLimit, noProbe.Status);
        Assert.Equal(1, noProbe.Evaluations);
        Assert.Equal(0, noProbe.FinalTime);
        var options = new OdeOptions { InitialStep = 1, MaxSteps = 1, RelativeTolerance = 1e-12 };
        var limited = Ode.Solve((_, y) => 10 * y, 0, 1, 1, options, Token);
        Assert.Equal(OdeStatus.StepLimit, limited.Status);
        Assert.Equal(1, limited.RejectedSteps);
        Assert.Equal(0, limited.AcceptedSteps);
        Assert.Null(limited.LastErrorNorm);
        Assert.Equal(1, limited.FinalValue);
        var underflow = Ode.Solve((_, y) => 10 * y, 0, 1, 1, options with { MinStep = 1 }, Token);
        Assert.Equal(OdeStatus.StepSizeUnderflow, underflow.Status);
        Assert.Equal(0, underflow.FinalTime);
    }

    [Theory]
    [InlineData(OdeMethod.RK4)]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void TimeGridRespectsRepresentableStepsAtLargeOrigins(OdeMethod method)
    {
        var options = new OdeOptions { Method = method, InitialStep = 3, MaxStep = 3 };
        foreach (var sign in new[] { 1, -1 })
        {
            var start = sign * 1e16;
            var result = Ode.Solve((_, _) => 1, start, 0, start + sign * 6, options, Token);
            Assert.Equal(OdeStatus.Converged, result.Status);
            Assert.Equal(3, result.AcceptedSteps);
            Assert.Equal(6 * sign, result.FinalValue);
            var impossible = Ode.Solve((_, _) => 1, start + sign * 2, 0, start + sign * 4,
                options with { MaxStep = 1 }, Token);
            Assert.Equal(OdeStatus.StepSizeUnderflow, impossible.Status);
            Assert.Equal(0, impossible.AcceptedSteps);
        }
    }

    [Fact]
    public void SubnormalSlopesContributeToTheEmbeddedError()
    {
        var h = Math.ScaleB(1, 1020);
        var unit = h * double.Epsilon;
        var options = new OdeOptions
        {
            Method = OdeMethod.RK23,
            InitialStep = h,
            RelativeTolerance = 0,
            AbsoluteTolerance = 8 * unit,
        };
        // The four slopes are 0, 16, 36 and 64 units. The embedded estimates
        // differ by 8/3 units, which must survive until multiplication by h.
        double Derivative(double t, double _) => 64 * double.Epsilon * (t / h) * (t / h);
        var result = Ode.Solve(Derivative, 0, 0, h, options, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(64.0 / 3, result.FinalValue / unit, 1e-13);
        Assert.Equal(1.0 / 3, result.LastErrorNorm!.Value, 1e-14);
        var tight = Ode.Solve(Derivative, 0, 0, h, options with { AbsoluteTolerance = unit, MaxSteps = 1 }, Token);
        Assert.Equal(OdeStatus.StepLimit, tight.Status);
        Assert.Equal(1, tight.RejectedSteps);
    }

    [Theory]
    [InlineData(OdeMethod.Midpoint, 64)]
    [InlineData(OdeMethod.RK4, 64)]
    [InlineData(OdeMethod.RK23, 64)]
    [InlineData(OdeMethod.RK45, 90)]
    public void SubnormalSlopesSurviveLongStepsAndDenseOutput(OdeMethod method, int units)
    {
        var h = Math.ScaleB(1, 1020);
        var amplitude = units * double.Epsilon;
        var options = new OdeOptions { Method = method, InitialStep = h, RelativeTolerance = 0, AbsoluteTolerance = 1e-20 };
        var result = Ode.Solve((time, _) => amplitude * (time / h), 0, 0, h, options, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(1, result.AcceptedSteps);
        Assert.Equal(0.5, result.FinalValue / (amplitude * h), 1e-14);
        Assert.Equal(0.125, result.Evaluate(h / 2) / (amplitude * h), 1e-14);
    }

    [Theory]
    [InlineData(OdeMethod.Midpoint)]
    [InlineData(OdeMethod.RK4)]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void EachComponentUsesItsOwnSlopeScale(OdeMethod method)
    {
        var result = Ode.Solve(static (t, _, dy) =>
        {
            dy[0] = double.MaxValue;
            dy[1] = 720 * double.Epsilon * t;
        }, 0, [0, 0], -1, new OdeOptions { Method = method, InitialStep = 1 }, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(-double.MaxValue, result.FinalState[0]);
        Assert.Equal(360 * double.Epsilon, result.FinalState[1]);
        Span<double> sample = stackalloc double[2];
        result.Evaluate(-0.5, sample);
        Assert.Equal(-double.MaxValue / 2, sample[0]);
        Assert.Equal(90 * double.Epsilon, sample[1]);
    }

    [Theory]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void RejectedRoundedStepNeedsAShorterPermittedRetry(OdeMethod method)
    {
        const double Start = 1e16 + 2;
        var options = new OdeOptions { Method = method, InitialStep = 3, MinStep = 3, MaxStep = 4 };
        var result = Ode.Solve((_, y) => y, Start, 1, Start + 8, options, Token);
        Assert.Equal(OdeStatus.StepSizeUnderflow, result.Status);
        Assert.Equal(1, result.RejectedSteps);
        Assert.Equal(0, result.AcceptedSteps);
        Assert.Equal(Start, result.FinalTime);
    }

    [Theory]
    [InlineData(OdeMethod.RK4)]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void RoundedStepsRespectBothBoundsExceptForAShortFinalStep(OdeMethod method)
    {
        var options = new OdeOptions { Method = method, InitialStep = 3, MinStep = 3, MaxStep = 3 };
        foreach (var sign in new[] { 1, -1 })
        {
            const double Start = 1e16;
            var impossible = Ode.Solve((_, _) => 1, Start, 0, Start + sign * 6, options, Token);
            Assert.Equal(OdeStatus.StepSizeUnderflow, impossible.Status);
            Assert.Equal(0, impossible.AcceptedSteps);
            Assert.Equal(Start, impossible.FinalTime);

            // At this origin adding 3 rounds to a step of 2. A step of 4 fits,
            // followed by a last step below MinStep to land exactly on target.
            var t = Start + sign * 2;
            var result = Ode.Solve((_, _) => 1, t, 0, t + sign * 6, options with { MaxStep = 4 }, Token);
            Assert.Equal(OdeStatus.Converged, result.Status);
            Assert.Equal([t, t + sign * 4, t + sign * 6], result.StepTimes.ToArray());
            Assert.Equal(6 * sign, result.FinalValue);
        }
    }

    [Fact]
    public void CallbackFailuresAndIncompleteWritesCannotReturnSuccess()
    {
        var partial = Ode.Solve(static (_, _, dy) => dy[0] = 1, 0, [1, 2], 1, null, Token);
        Assert.Equal(OdeStatus.NonFiniteDerivative, partial.Status);
        Assert.Equal(1, partial.Evaluations);
        Assert.Equal([1.0, 2], partial.FinalState.ToArray());
        var error = new InvalidOperationException();
        Assert.Same(error, Assert.Throws<InvalidOperationException>(() => Ode.Solve((_, _) => throw error, 0, 1, 1, null, Token)));
    }

    [Fact]
    public void InterpolationValidatesEveryQueryBeforeWriting()
    {
        var result = Ode.Solve((_, y) => -y, 0, 1, 1, null, Token);
        double[] data = [0.5, 0, -1];
        Assert.Throws<ArgumentException>(() => result.Evaluate(data.AsSpan(0, 2), data));
        Assert.Throws<ArgumentException>(() => result.Evaluate([0.1, 0.2], data.AsSpan(0, 1)));
        Assert.Throws<ArgumentException>(() => result.Evaluate(0.25, []));
        Assert.Throws<ArgumentOutOfRangeException>("times", () => result.Evaluate([0.2, double.NaN], data));
        Assert.Throws<ArgumentOutOfRangeException>("times", () => result.Evaluate([0.2, 2], data));
        Assert.Throws<ArgumentOutOfRangeException>("time", () => result.Evaluate(2, data));
        Assert.Equal([0.5, 0, -1], data);
        var sparse = Ode.Solve((_, _) => 1, 1, 3, 0, new OdeOptions { DenseOutput = false }, Token);
        Assert.True(sparse.StepTimes.IsEmpty);
        Assert.Equal(3, sparse.Evaluate(1));
        Assert.Equal(2, sparse.Evaluate(0), 1e-14);
        Assert.Throws<InvalidOperationException>(() => sparse.Evaluate(0.5));
    }

    [Theory]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void LotkaVolterraConservesItsFirstIntegral(OdeMethod method)
    {
        var result = Ode.Solve(static (_, y, dy) =>
        {
            dy[0] = y[0] * (1.5 - y[1]);
            dy[1] = y[1] * (y[0] - 3);
        }, 0, [4, 2], 20, new OdeOptions { Method = method, RelativeTolerance = 1e-9, AbsoluteTolerance = 1e-12 }, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Span<double> state = stackalloc double[2];
        for (var i = 0; i <= 200; i++)
        {
            result.Evaluate(i * 0.1, state);
            Assert.Equal(Invariant(4, 2), Invariant(state[0], state[1]), 1e-7);
        }

        static double Invariant(double x, double y) => x - 3 * Math.Log(x) + y - 1.5 * Math.Log(y);
    }

    [Fact]
    public void DenseSolutionCanBeSampledConcurrentlyWithoutFurtherDerivativeCalls()
    {
        var calls = 0;
        var result = Ode.Solve((_, y) =>
        {
            calls++;
            return -0.5 * y;
        }, 0, 1, 10, null, Token);
        Assert.True(result.Succeeded);
        Parallel.For(0, 100, i =>
        {
            var t = i / 10.0;
            Assert.Equal(Math.Exp(-0.5 * t), result.Evaluate(t), 5e-7);
        });
        Assert.Equal(result.Evaluations, calls);
    }

    [Theory]
    [InlineData(OdeMethod.Euler)]
    [InlineData(OdeMethod.Midpoint)]
    [InlineData(OdeMethod.RK4)]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void ComponentsWithTheSameEquationKeepTheSameBitsAtEveryPosition(OdeMethod method)
    {
        // Five kinds of component rotate through every position of a vector, so vectors mix ordinary,
        // subnormal, zero and very large slopes. The last component falls beyond the whole vectors.
        double[] starts = [1.5, 3e-310, 0, -1.7e308, -2.5];
        double[] rates = [-0.5, -1, 0, -0.25, 0.75];
        var initial = new double[37];
        for (var i = 0; i < initial.Length; i++)
        {
            initial[i] = starts[i % starts.Length];
        }

        var options = new OdeOptions
        {
            Method = method,
            InitialStep = method is OdeMethod.RK23 or OdeMethod.RK45 ? 0 : 1.0 / 16,
        };
        var result = Ode.Solve((t, y, dy) =>
        {
            for (var i = 0; i < y.Length; i++)
            {
                dy[i] = rates[i % rates.Length] * y[i];
            }
        }, 0, initial, 1, options, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        var samples = new double[initial.Length];
        result.Evaluate(0.3, samples);
        for (var i = starts.Length; i < initial.Length; i++)
        {
            var kind = i % starts.Length;
            Assert.Equal(BitConverter.DoubleToInt64Bits(result.FinalState[kind]),
                BitConverter.DoubleToInt64Bits(result.FinalState[i]));
            Assert.Equal(BitConverter.DoubleToInt64Bits(samples[kind]), BitConverter.DoubleToInt64Bits(samples[i]));
        }
    }
}
