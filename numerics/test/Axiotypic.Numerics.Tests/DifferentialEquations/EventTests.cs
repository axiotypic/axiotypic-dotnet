// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

public sealed class EventTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheLastInteriorSampleCanExcludeTheSmallerEndpointResidual()
    {
        // The endpoint residuals are -2.25 and 1.75. The interior value 3 excludes the
        // right endpoint, even though its absolute residual was the smallest of the three.
        var end = Math.ScaleB(1, 53);
        var start = end - 2;
        var solution = Ode.Solve((_, _) => 1, start, 0, end, new()
        {
            Method = OdeMethod.Euler,
            InitialStep = 2,
            Events = [new((_, y) => (y[0] - 0.25) * (3 - y[0]) * (3 - y[0]), IsTerminal: true)],
        }, Token);
        Assert.Equal(OdeStatus.TerminalEvent, solution.Status);
        Assert.InRange(solution.FinalTime, start, start + 1);
    }

    [Fact]
    public void AFailedFinalInteriorCheckDiscardsTheStep()
    {
        var end = Math.ScaleB(1, 53);
        var solution = Ode.Solve((_, _) => 1, end - 2, 0, end, new()
        {
            Method = OdeMethod.Euler,
            InitialStep = 2,
            Events = [new((t, _) => t == end - 1 ? double.NaN : t - (end - 1))],
        }, Token);
        Assert.Equal(OdeStatus.NonFiniteEvent, solution.Status);
        Assert.Equal(0, solution.AcceptedSteps);
        Assert.Empty(solution.Events);
    }

    [Fact]
    public void InterleavedInitialEventsRemainInOrderBeforeLaterCrossings()
    {
        var solution = Ode.Solve((_, _) => 1, 0, 0, 1, new()
        {
            InitialStep = 1,
            Events =
            [
                new((t, _) => t - 0.75),
                new((t, _) => t, OdeEventDirection.Rising),
                new((t, _) => t),
                new((t, _) => -t, OdeEventDirection.Falling),
                new((t, _) => t),
                new((t, _) => t - 0.25),
            ],
        }, Token);
        Assert.Equal([1, 2, 3, 4, 5, 0], solution.Events.Select(static hit => hit.EventIndex));
        Assert.Equal([0, 0, 0, 0, 0.25, 0.75], solution.Events.Select(static hit => hit.Time));
    }

    [Fact]
    public void ABracketTwoSpacingsWideCanContainAnExactRoot()
    {
        var end = Math.ScaleB(1, 53);
        var solution = Ode.Solve((_, _) => 1, end - 2, 0, end, new()
        {
            Method = OdeMethod.Euler,
            InitialStep = 2,
            Events = [new((t, _) => t - (end - 1), IsTerminal: true)],
        }, Token);
        Assert.Equal(OdeStatus.TerminalEvent, solution.Status);
        Assert.Equal(end - 1, solution.FinalTime);
        Assert.Equal(1, solution.FinalValue);
    }

    [Fact]
    public void TheSolverUsesTheEventsItValidated()
    {
        var events = new ChangingEvents();
        var solution = Ode.Solve((_, _) => 1, 0, 0, 1, new() { InitialStep = 1, Events = events }, Token);
        Assert.Equal(0.5, Assert.Single(solution.Events).Time);
    }

    private sealed class ChangingEvents : IReadOnlyList<OdeEvent>
    {
        private int _reads;

        public int Count => 1;

        public OdeEvent this[int index] => ++_reads == 1 ? new((t, _) => t - 0.5) : null!;

        public IEnumerator<OdeEvent> GetEnumerator()
        {
            yield return this[0];
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public void ACallerCannotClearTheRecordedEvents()
    {
        var options = new OdeOptions { Events = [new((t, _) => t - 1)] };
        var result = Ode.Solve((_, _) => 1, 0, 0, 2, options, Token);
        Assert.Single(result.Events);
        var list = Assert.IsAssignableFrom<System.Collections.IList>(result.Events);
        Assert.Same(list, list.SyncRoot);
        Assert.Throws<NotSupportedException>(list.Clear);
    }

    [Theory]
    [InlineData(OdeMethod.Midpoint)]
    [InlineData(OdeMethod.RK4)]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void ProjectileRecordsTheApexAndStopsOnReturningToGround(OdeMethod method)
    {
        var options = new OdeOptions
        {
            Method = method,
            InitialStep = 0.75,
            MaxStep = 0.75,
            Events =
            [
                new((_, y) => y[0], OdeEventDirection.Falling, IsTerminal: true),
                new((_, y) => y[1], OdeEventDirection.Falling),
            ],
        };
        var flight = Ode.Solve(Gravity, 0, [0, 10], 3, options, Token);

        Assert.True(flight.Succeeded);
        Assert.Equal(OdeStatus.TerminalEvent, flight.Status);
        Assert.Equal(3, flight.AcceptedSteps);
        Assert.Equal(2, flight.Events.Count);
        var apex = flight.Events[0];
        Assert.Equal(1, apex.EventIndex);
        Assert.Equal(1, apex.Time, 1e-14);
        Assert.Equal(5, apex.State[0], 1e-13);
        Assert.Equal(0, apex.State[1], 1e-13);
        var impact = flight.Events[1];
        Assert.Equal(0, impact.EventIndex);
        Assert.Equal(2, impact.Time, 1e-14);
        Assert.Equal(0, impact.State[0], 1e-13);
        Assert.Equal(-10, impact.State[1], 1e-13);
        Assert.Equal(impact.Time, flight.FinalTime);
        Assert.Equal(impact.Time, flight.StepTimes[^1]);
        Assert.True(impact.State.SequenceEqual(flight.FinalState));

        // The final polynomial was formed on [1.5, 2.25] and truncated to [1.5, 2].
        Span<double> state = stackalloc double[2];
        flight.Evaluate(1.75, state);
        Assert.Equal(2.1875, state[0], 1e-13);
        Assert.Equal(-7.5, state[1], 1e-13);
        Assert.Throws<ArgumentOutOfRangeException>(() => flight.Evaluate(2.1, new double[2]));

        static void Gravity(double t, ReadOnlySpan<double> y, Span<double> dy)
        {
            dy[0] = y[1];
            dy[1] = -10;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MultipleEventsInOneStepRespectDirectionTiesAndTheFirstTerminal(bool reverse)
    {
        var start = reverse ? 1 : 0;
        var end = 1 - start;
        var direction = reverse ? OdeEventDirection.Falling : OdeEventDirection.Rising;
        var options = new OdeOptions
        {
            Method = OdeMethod.Euler,
            InitialStep = 1,
            DenseOutput = false,
            Events =
            [
                new((_, y) => y[0] - end, direction, IsTerminal: true),
                new((_, y) => y[0] - 0.5, direction, IsTerminal: true),
                new((_, y) => y[0] - (reverse ? 0.75 : 0.25), direction),
                new((t, _) => t - 0.5, direction),
                new((t, _) => 0.375 - t, direction, IsTerminal: true),
            ],
        };
        var solution = Ode.Solve((_, _) => 1, start, start, end, options, Token);
        Assert.Equal(OdeStatus.TerminalEvent, solution.Status);
        Assert.Equal(1, solution.Evaluations);
        Assert.Equal(0.5, solution.FinalTime);
        Assert.Equal(0.5, solution.FinalValue);
        Assert.Equal(3, solution.Events.Count);
        Assert.Equal(2, solution.Events[0].EventIndex);
        Assert.Equal(reverse ? 0.75 : 0.25, solution.Events[0].State[0]);
        Assert.Equal(1, solution.Events[1].EventIndex);
        Assert.Equal(3, solution.Events[2].EventIndex);
        Assert.Equal(solution.Events[1].Time, solution.Events[2].Time);
        Assert.True(solution.StepTimes.IsEmpty);
    }

    [Theory]
    [InlineData(OdeMethod.Euler)]
    [InlineData(OdeMethod.Midpoint)]
    [InlineData(OdeMethod.RK4)]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void EventsDoNotDependOnDenseOutput(OdeMethod method)
    {
        var options = new OdeOptions
        {
            Method = method,
            InitialStep = 0.25,
            Events = [new((_, y) => y[0] - 0.1), new((_, y) => y[0]), new((_, y) => y[1] + 0.5)],
        };
        var dense = Solve(options);
        var sparse = Solve(options with { DenseOutput = false });
        Assert.InRange(dense.Events.Count, 9, 30);
        Assert.Equal(dense.Events.Select(static hit => (hit.EventIndex, hit.Time, hit.State[0], hit.State[1])),
            sparse.Events.Select(static hit => (hit.EventIndex, hit.Time, hit.State[0], hit.State[1])));

        static OdeSolution Solve(OdeOptions options) =>
            Ode.Solve(static (_, y, dy) => (dy[0], dy[1]) = (y[1], -y[0]), 0, [1, 0], 10, options);
    }

    [Fact]
    public void BracketRefinementReusesEndpointValuesWithoutCallingTheDerivative()
    {
        var times = new HashSet<double>();
        var options = new OdeOptions
        {
            Method = OdeMethod.Euler,
            InitialStep = 2,
            Events = [new(Residual, IsTerminal: true)],
        };
        var solution = Ode.Solve((_, _) => 1, 0, 0, 2, options, Token);
        Assert.Equal(OdeStatus.TerminalEvent, solution.Status);
        Assert.Equal(Math.Sqrt(2), solution.FinalTime, 5e-16);
        Assert.Equal(1, solution.Evaluations);
        Assert.True(times.Count > 2);

        double Residual(double t, ReadOnlySpan<double> y)
        {
            Assert.True(times.Add(t));
            Assert.Equal(t, y[0]);
            return y[0] * y[0] - 2;
        }
    }

    [Theory]
    [InlineData(OdeMethod.RK4)]
    [InlineData(OdeMethod.RK23)]
    [InlineData(OdeMethod.RK45)]
    public void ASimpleCrossingTakesFewEventCallsToTheNearestTime(OdeMethod method)
    {
        var calls = 0;
        var result = Ode.Solve(static (_, y, dy) => (dy[0], dy[1]) = (y[1], -y[0]), 0, [1, 0], 40, new()
        {
            Method = method,
            InitialStep = method == OdeMethod.RK4 ? 0.0625 : 0,
            Events = [new((_, y) =>
            {
                calls++;
                return y[0];
            })],
        }, Token);
        Assert.Equal(13, result.Events.Count);
        Assert.InRange(calls - 1 - result.AcceptedSteps, 13, 13 * 8);
        foreach (var hit in result.Events)
        {
            // The slope is at most one, so one spacing of doubles in time bounds the residual.
            Assert.Equal(0, hit.State[0], Math.BitIncrement(hit.Time) - hit.Time + 1e-16);
        }
    }

    [Theory]
    [InlineData(0, 1e-280, 4e-281)]
    [InlineData(1e13, 1, 0.0625)]
    public void EventLocationResolvesShortBracketsAtDifferentTimeScales(double start, double step, double offset)
    {
        var target = start + offset;
        var result = Ode.Solve((_, _) => 0, start, 1, start + step, new()
        {
            Method = OdeMethod.Euler,
            InitialStep = step,
            Events = [new((t, _) => t - target, IsTerminal: true)],
        }, Token);
        Assert.Equal(OdeStatus.TerminalEvent, result.Status);
        Assert.Equal(target, result.FinalTime);
    }

    [Theory]
    [InlineData(-1, OdeEventDirection.Falling)]
    [InlineData(1, OdeEventDirection.Rising)]
    public void InitialDirectedHitsWaitForTheFirstEndpointAndKeepDeclarationOrder(int end, OdeEventDirection direction)
    {
        var result = Ode.Solve((_, _) => 1, 0, 0, end, new()
        {
            Method = OdeMethod.Euler,
            InitialStep = 1,
            Events =
            [
                new((_, y) => y[0], direction, IsTerminal: true),
                new((_, y) => y[0]),
                new((_, y) => -y[0], direction),
            ],
        }, Token);
        Assert.Equal(OdeStatus.TerminalEvent, result.Status);
        Assert.Equal(0, result.FinalTime);
        Assert.Equal(0, result.AcceptedSteps);
        Assert.Equal(2, result.Events.Count);
        Assert.Equal(0, result.Events[0].EventIndex);
        Assert.Equal(1, result.Events[1].EventIndex);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void InitialUndirectedTerminalNeedsNoDerivativeCalls(int end)
    {
        var result = Ode.Solve((_, _) => throw new InvalidOperationException(), 0, 2, end,
            new() { Events = [new((_, y) => y[0] - 2, IsTerminal: true)] }, Token);
        Assert.Equal(OdeStatus.TerminalEvent, result.Status);
        Assert.Equal(0, result.Evaluations);
        Assert.Equal(0, result.FinalTime);
        Assert.Equal(2, Assert.Single(result.Events).State[0]);
    }

    [Fact]
    public void ASharedZeroOrAPlateauIsRecordedOnlyOnArrival()
    {
        var result = Ode.Solve((_, _) => 1, 0, 0, 4, new()
        {
            Method = OdeMethod.Euler,
            InitialStep = 1,
            Events =
            [
                new((t, _) => Math.Min(t - 1, 0), OdeEventDirection.Rising),
                new((t, _) => t - 2),
                new((_, _) => 0),
                new((t, _) => t - 4, IsTerminal: true),
            ],
        }, Token);
        Assert.Equal(OdeStatus.TerminalEvent, result.Status);
        Assert.Equal(4, result.Events.Count);
        Assert.Equal(0, result.Events[0].Time);
        Assert.Equal(1, result.Events[1].Time);
        Assert.Equal(2, result.Events[2].Time);
        Assert.Equal(4, result.Events[3].Time);
    }

    [Theory]
    [InlineData(1e-60)]
    [InlineData(1e-310)]
    public void ACrossingVeryCloseToZeroIsLocated(double time)
    {
        // A sign has no slope to interpolate, so each iteration can only halve the bracket.
        var result = Ode.Solve((_, _) => 1, 0, 0, 1, new() { Events = [new((_, y) => y[0] >= time ? 1 : -1)] }, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(1, Assert.Single(result.Events).Time / time, 1e-12);
    }

    [Fact]
    public void ReducingMaxStepSeparatesCrossingsOfASingleEvent()
    {
        var options = new OdeOptions
        {
            Method = OdeMethod.RK4,
            InitialStep = 4,
            Events = [new((t, _) => double.CosPi(t))],
        };
        Assert.Empty(Ode.Solve((_, _) => 0, 0, 1, 4, options, Token).Events);
        var result = Ode.Solve((_, _) => 0, 0, 1, 4, options with { MaxStep = 0.25 }, Token);
        Assert.Equal(4, result.Events.Count);
        for (var i = 0; i < result.Events.Count; i++)
        {
            Assert.Equal(i + 0.5, result.Events[i].Time);
        }
    }

    [Fact]
    public void RejectedStepsDoNotInvokeEvents()
    {
        var calls = 0;
        var result = Ode.Solve((_, y) => -y, 0, 1, 3, new()
        {
            InitialStep = 3,
            Events = [new((_, _) => ++calls)],
        }, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.True(result.RejectedSteps > 0);
        Assert.Equal(result.AcceptedSteps + 1, calls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(0.5)]
    public void NonFiniteEventAtStartEndpointOrDuringRefinementDiscardsTheWholeStep(double badTime)
    {
        var result = Ode.Solve((_, _) => 1, 0, 1, 1, new()
        {
            Method = OdeMethod.Euler,
            InitialStep = 1,
            Events = [new((t, _) => t - 0.25), new((t, _) => t == badTime ? double.NaN : t - 0.5)],
        }, Token);
        Assert.Equal(OdeStatus.NonFiniteEvent, result.Status);
        Assert.Empty(result.Events);
        Assert.Equal(0, result.AcceptedSteps);
        Assert.Equal(0, result.FinalTime);
        Assert.Equal(1, result.FinalValue);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OverflowDuringEventRefinementCannotProduceASuccessfulInfiniteState(bool dense)
    {
        // All four RK stages and the final state are finite. The cubic at t = 1/2
        // exceeds the representable range, even though this event uses only time.
        var options = new OdeOptions
        {
            Method = OdeMethod.RK4,
            InitialStep = 1,
            DenseOutput = dense,
            Events = [new((t, _) => t - 0.5, IsTerminal: true)],
        };
        var result = Ode.Solve((t, _) => (0.125 + 0.875 * t - 2 * t * t) * double.MaxValue,
            0, 0.92 * double.MaxValue, 1, options, Token);
        Assert.Equal(OdeStatus.NonFiniteEvent, result.Status);
        Assert.False(result.Succeeded);
        Assert.Empty(result.Events);
        Assert.Equal(0, result.AcceptedSteps);
        Assert.Equal(0, result.FinalTime);
        Assert.Equal(0.92 * double.MaxValue, result.FinalValue);
    }

    [Fact]
    public void EventCallbackExceptionsPropagateFromRefinement()
    {
        var failure = new InvalidOperationException("Interior event evaluation failed.");
        var options = new OdeOptions
        {
            Method = OdeMethod.Euler,
            InitialStep = 1,
            Events = [new((t, _) => t == 0.5 ? throw failure : t - 0.5)],
        };
        var error = Assert.Throws<InvalidOperationException>(() => Ode.Solve((_, _) => 1, 0, 1, 1, options, Token));
        Assert.Same(failure, error);
    }
}
