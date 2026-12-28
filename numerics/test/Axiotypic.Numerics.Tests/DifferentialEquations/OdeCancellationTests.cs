// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

public sealed class OdeCancellationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void PreCanceledSolvesDoNotCallAnyFunction()
    {
        var token = new CancellationToken(canceled: true);
        var options = new OdeOptions { Events = [new((_, _) => throw new InvalidOperationException())] };
        var scalar = Assert.Throws<OperationCanceledException>(() =>
            Ode.Solve((_, _) => throw new InvalidOperationException(), 0, 1, 1, options, token));
        var vector = Assert.Throws<OperationCanceledException>(() =>
            Ode.Solve((_, _, _) => Assert.Fail(), 0, [1], 1, options, token));
        Assert.Equal(token, scalar.CancellationToken);
        Assert.Equal(token, vector.CancellationToken);
    }

    [Theory]
    [InlineData(OdeMethod.RK4, 2)]
    [InlineData(OdeMethod.RK4, 4)] // Last derivative of the only step.
    [InlineData(OdeMethod.RK23, 1)] // Initial derivative before the automatic step estimate.
    [InlineData(OdeMethod.RK45, 2)] // Probe for the initial step.
    public void ScalarCancellationDoesNotStartAnotherDerivative(OdeMethod method, int stop)
    {
        using var source = new CancellationTokenSource();
        var calls = 0;
        var options = new OdeOptions { Method = method, InitialStep = method == OdeMethod.RK4 ? 1 : 0 };
        var error = Assert.Throws<OperationCanceledException>(() => Ode.Solve(Rate, 0, 1, 1, options, source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(stop, calls);

        double Rate(double t, double y)
        {
            if (++calls == stop)
            {
                source.Cancel();
            }

            return -y;
        }
    }

    [Fact]
    public void FirstRejectedRetryStopsAtDerivativeEight()
    {
        var options = new OdeOptions
        {
            Method = OdeMethod.RK45,
            InitialStep = 8,
            RelativeTolerance = 1e-7,
            AbsoluteTolerance = 1e-10,
        };
        double[] initial = [1, 0];
        var firstTwo = Ode.Solve(Rates, 0, initial, 8, options with { MaxSteps = 2 }, Token);
        Assert.Equal(OdeStatus.StepLimit, firstTwo.Status);
        Assert.Equal(0, firstTwo.AcceptedSteps);
        Assert.Equal(2, firstTwo.RejectedSteps);
        Assert.Equal(13, firstTwo.Evaluations);

        using var source = new CancellationTokenSource();
        var calls = 0;
        var error = Assert.Throws<OperationCanceledException>(() => Ode.Solve((t, y, dy) =>
        {
            if (++calls == 8)
            {
                source.Cancel();
            }

            Rates(t, y, dy);
        }, 0, initial, 8, options, source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(8, calls);
        Assert.Equal<double[]>([1, 0], initial);
        Assert.True(Ode.Solve(Rates, 0, initial, 8, options, Token).Succeeded);

        static void Rates(double t, ReadOnlySpan<double> y, Span<double> dy)
        {
            dy[0] = y[1];
            dy[1] = -y[0];
        }
    }

    [Theory]
    [InlineData(1)] // Initial event.
    [InlineData(2)] // Accepted endpoint.
    [InlineData(3)] // First interior evaluation during the root search.
    public void EventCancellationStopsBeforeAnyLaterCallback(int stop)
    {
        using var source = new CancellationTokenSource();
        var events = 0;
        var derivatives = 0;
        var options = new OdeOptions
        {
            Method = OdeMethod.Euler,
            InitialStep = 1,
            DenseOutput = false,
            Events = [new(Crossing)],
        };
        var error = Assert.Throws<OperationCanceledException>(() => Ode.Solve((_, _) =>
        {
            derivatives++;
            return 1;
        }, 0, 0, 2, options, source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(stop, events);
        Assert.Equal(stop == 1 ? 0 : 1, derivatives);

        double Crossing(double t, ReadOnlySpan<double> state)
        {
            if (++events == stop)
            {
                if (stop == 3)
                {
                    Assert.True(t > 0 && t < 1);
                }

                source.Cancel();
            }

            return state[0] * state[0] - 0.5;
        }
    }

    [Fact]
    public void CancellationAtTheLastEndpointPreventsReturningTheSolution()
    {
        using var source = new CancellationTokenSource();
        var options = new OdeOptions
        {
            Method = OdeMethod.Euler,
            InitialStep = 1,
            Events = [new((t, _) =>
            {
                if (t == 1)
                {
                    source.Cancel();
                }

                return 1;
            })],
        };
        var error = Assert.Throws<OperationCanceledException>(() =>
            Ode.Solve((_, _) => 1, 0, 0, 1, options, source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
    }

    [Fact]
    public void ACallbackThatThrowsAfterCancelingKeepsItsException()
    {
        using var source = new CancellationTokenSource();
        var failure = new InvalidOperationException();
        var error = Assert.Throws<InvalidOperationException>(() => Ode.Solve((_, _) =>
        {
            source.Cancel();
            throw failure;
        }, 0, 1, 2, options: null, cancellationToken: source.Token));
        Assert.Same(failure, error);
    }

    [Fact]
    public void CompleteCallsKeepBothOriginalSignaturesAndDenseResults()
    {
        Func<Func<double, double, double>, double, double, double, OdeOptions?, OdeSolution> scalar = Ode.Solve;
        Func<OdeFunction, double, ReadOnlySpan<double>, double, OdeOptions?, OdeSolution> vector = Ode.Solve;
        var options = new OdeOptions { Events = [new((_, y) => y[0] - 0.5)] };
        static double Decay(double t, double y) => -y;
        static void Rates(double t, ReadOnlySpan<double> y, Span<double> dy) => dy[0] = -y[0];

        var expected = scalar(Decay, 0, 1, 2, options);
        Assert.Single(expected.Events);
        Check(vector(Rates, 0, [1], 2, options));
        Check(Ode.Solve(Decay, 0, 1, 2, options: options, cancellationToken: Token));
        Check(Ode.Solve(Rates, 0, [1], 2, options, Token));

        void Check(OdeSolution actual)
        {
            Assert.Equal(expected.Status, actual.Status);
            Assert.Equal(expected.Evaluations, actual.Evaluations);
            Assert.Equal(expected.AcceptedSteps, actual.AcceptedSteps);
            Assert.Equal(expected.RejectedSteps, actual.RejectedSteps);
            Assert.Equal(expected.LastErrorNorm, actual.LastErrorNorm);
            Assert.Equal(expected.FinalValue, actual.FinalValue);
            Assert.True(expected.StepTimes.SequenceEqual(actual.StepTimes));
            var hit = Assert.Single(actual.Events);
            Assert.Equal(expected.Events[0].Time, hit.Time);
            Assert.True(expected.Events[0].State.SequenceEqual(hit.State));
            foreach (var time in expected.StepTimes)
            {
                Assert.Equal(expected.Evaluate(time), actual.Evaluate(time));
                Assert.Equal(expected.Evaluate(time / 2), actual.Evaluate(time / 2));
            }
        }
    }
}
