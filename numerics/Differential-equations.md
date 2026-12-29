# Ordinary differential equations

Use `Axiotypic.Numerics.DifferentialEquations` to solve a non-stiff initial-value problem y′ = f(t, y) from a known
state. Time and state components are real, double-precision numbers. These explicit methods support integration in
either direction. For a definite integral of a known function, see [numerical integration](Integration.md).

## Choose a method

| `OdeMethod` | Step and solution order | Dense polynomial | Derivative calls per complete attempt |
| --- | --- | --- | ---: |
| `Euler` | Fixed, first | Linear | 1 |
| `Midpoint` | Fixed, second | Quadratic | 2 |
| `RK4` | Fixed, classical fourth | Cubic | 4 |
| `RK23` | Adaptive, Bogacki–Shampine 3(2) | Cubic | 3 |
| `RK45` (default) | Adaptive, Dormand–Prince 5(4) | Quartic | 6 |

Start with RK45 for a smooth problem. RK23 costs less per step but usually needs more steps for tight tolerances. The
adaptive methods also call the derivative at the start and at most once more to choose an automatic initial step.
They reuse the final derivative of an accepted step and keep the starting derivative when retrying a rejected step.

For a fixed grid set `InitialStep` to a positive magnitude or supply a finite `MaxStep`. The last step can be shorter to
reach the requested time exactly. Halve the step and compare solutions to check accuracy. Fixed methods have no embedded
error estimate. Excessive step counts can indicate a [stiff problem](#stiff-problems). These solvers do not switch to an
implicit method.

## Scalar decay

For y′ = −y/2 with y(0) = 1 the analytical solution is exp(−t/2).

```csharp
using Axiotypic.Numerics.DifferentialEquations;

var options = new OdeOptions { RelativeTolerance = 1e-10, AbsoluteTolerance = 1e-12 };
var solution = Ode.Solve((t, y) => -0.5 * y, 0, 1, 10, options);
if (!solution.Succeeded)
{
    throw new InvalidOperationException($"Stopped at {solution.FinalTime} with {solution.Status}.");
}

double atFive = solution.Evaluate(5);
double[] values = new double[3];
solution.Evaluate([10, 0, 3], values);
```

Pass the initial time, initial value and target time in that order. To integrate backward, supply a target earlier than
the initial time. A zero-length interval requires no derivative evaluations.

## Systems and events

A system callback reads the state and writes every component of the derivative. For a projectile under constant gravity
use height and vertical velocity. The apex occurs when velocity crosses zero downwards. Stop when height crosses zero
downwards, ignoring the launch from ground level.

```csharp
using Axiotypic.Numerics.DifferentialEquations;

var options = new OdeOptions
{
    MaxStep = 0.25,
    AbsoluteTolerances = new double[] { 1e-8, 1e-9 },
    Events =
    [
        new OdeEvent((t, y) => y[1], OdeEventDirection.Falling),
        new OdeEvent((t, y) => y[0], OdeEventDirection.Falling, IsTerminal: true),
    ],
};
var flight = Ode.Solve((t, y, dy) =>
{
    dy[0] = y[1];
    dy[1] = -9.81;
}, 0, [0, 18], 10, options);

if (flight.Status == OdeStatus.TerminalEvent)
{
    var peakHeight = flight.Events[0].State[0];
    var impactTime = flight.FinalTime;
    var impactVelocity = flight.FinalState[1];
}
```

Each occurrence records the index of the event in `Events`, its time and a snapshot of the state. Direction refers to
the order in which the solver visits the endpoints, including during backward integration. Undirected initial zeros
count immediately. A directed initial zero needs the first accepted step to establish its direction. If that step passes
a second zero, the event can be reported at the initial time with the wrong direction. Use a small `InitialStep` or
`MaxStep` to avoid that. A shared endpoint zero counts on arrival only. Events are reported in integration order through
the first terminal time, with equal times ordered by declaration.

Use continuous event functions. The solver checks the endpoints of each accepted step and refines a bracket on the
dense polynomial using [Brent's method](Optimization.md#scalar-searches). This calls the event function without
repeating derivative evaluations. A step can capture at most one crossing per function. Several crossings inside one
step or an interior zero without a sign change can go undetected. Limit `MaxStep` to separate crossings. Event accuracy
depends on the interpolated solution. The solver checks the full trial endpoint and can evaluate events beyond the
first terminal time in that step. A non-finite event value anywhere in the search discards the step and its crossings.

## Error control and stopping

For adaptive steps the two formulas estimate the local error in each component. The scale is the absolute tolerance plus
the relative tolerance times the larger absolute value of that component at the two endpoints. The solver accepts a step
when the root mean square of the scaled errors is at most one. The higher-order formula advances the state.

| Option | Default | Meaning |
| --- | ---: | --- |
| `RelativeTolerance` | 1e-6 | Common relative tolerance |
| `AbsoluteTolerance` | 1e-9 | Absolute tolerance in state units |
| `AbsoluteTolerances` | Empty | One absolute tolerance per component, overriding the scalar setting |
| `InitialStep` | 0 | Automatic for adaptive methods, otherwise use `MaxStep` |
| `MinStep` | 0 | Lower bound except when reaching the target or a terminal event |
| `MaxStep` | Infinity | Upper bound on the proposed step magnitude |
| `MaxSteps` | 100,000 | Total attempts including rejected steps |
| `MaxEvaluations` | 1,000,000 | Total derivative calls, including initialization but excluding events |
| `DenseOutput` | True | Retain accepted step times and interpolation data |

The bounds apply to the difference between successive representable times. For example, near 1e16 the spacing is 2. A
requested step of 3 can round to 2 or 4. If neither fits the bounds, the solver returns `StepSizeUnderflow` at the last
accepted time. The final step can be shorter than `MinStep` to reach the target or stop at a terminal event.

Fixed steps end on a grid anchored at the initial time. To keep rounding from shifting the grid, the solver allows a
step to fall outside the bounds by about one part in a billion of the step size. It also allows one spacing of doubles
at the larger absolute time limit if that spacing is at most 1/1,024 of the step size.

Tolerances must be finite and non-negative, with at least one positive per component. Use a positive absolute tolerance
near zero. `LastErrorNorm` gives the scaled estimate for the last accepted adaptive step before any event truncation.
It is absent for fixed steps and before the first acceptance. Local error control cannot guarantee a global error bound.
Repeat a solve with tighter tolerances to check sensitive results.

`Succeeded` covers `Converged` and `TerminalEvent`. Check `Status` to distinguish these. `StepLimit`, `EvaluationLimit`
and `StepSizeUnderflow` indicate exhausted work or step-size limits. `NonFiniteDerivative` covers incomplete derivative
writes, non-finite values and overflowing states. `NonFiniteEvent` indicates a non-finite event value or interpolated
state during event location. `EventLocationFailed` indicates that root refinement failed.

A trial stage can leave the domain of an equation, such as one with a square root or logarithm, while the solution
stays inside. An adaptive method rejects that trial and shortens the step. It stops with `NonFiniteDerivative` if the
initial derivative is non-finite, a failed trial cannot be shortened further, or trials keep failing while time hardly
advances. This can happen when the solution reaches or just touches the edge of the domain. A work limit can stop
retries earlier. Fixed-step methods stop at the first failure.

The result retains the last accepted time and state. The solver copies the initial state, per-component tolerances and
event list before calling any derivative or event function. Invalid inputs throw before those calls. Exceptions from
callbacks propagate to the caller.

## Cancel a solve

Pass a `CancellationToken` after the options to stop a scalar or vector solve. Pass `null` for the default options.
The call is synchronous. If the application needs to keep handling input, it can schedule the solve on a worker and
await the result as described in [Cancellation and progress](../docs/cancellation-and-progress.md).

```csharp
using Axiotypic.Numerics.DifferentialEquations;

static OdeSolution Decay(CancellationToken token) =>
    Ode.Solve((t, y) => -0.5 * y, 0, 1, 10, options: null, cancellationToken: token);
```

```fsharp
open System
open Axiotypic.Numerics.DifferentialEquations

let decay (token: Threading.CancellationToken) =
    let rate = Func<float, float, float>(fun _ y -> -0.5 * y)
    Ode.Solve(rate, 0.0, 1.0, 10.0, options = null, cancellationToken = token)
```

A pre-canceled call invokes no callbacks. The solver checks after each attempt, including a rejection, and before
returning. It also checks before calling each derivative or event function, even while locating a crossing within
a step. A callback already running can delay the stop. If the function does costly work in a loop, capture the same
token and call `token.ThrowIfCancellationRequested()` between batches.

When the solver observes cancellation it throws `OperationCanceledException` with the supplied token. It returns
no partial solution. Exceptions thrown by callbacks still propagate. Without a stop request, numerical failures
and work limits still give the statuses described above.

## Stiff problems

A problem is stiff when some parts of its solution settle much faster than others. An explicit method must keep each
step short enough for the fastest part, even after that part has settled. Otherwise small errors grow from step to step.
The solve can then need far more steps than the shape of the solution suggests, and stop with `StepLimit` or
`EvaluationLimit`.

A long or rapidly changing problem can reach the same limits without being stiff. As a check, solve a shorter range
twice, the second time with both tolerances 100 times smaller. If accuracy decides the step size, RK45 typically needs
about 2.5 times as many steps. If the solver still takes many small steps and the count hardly changes, check
`MaxStep` and consider stiffness. On a mildly stiff problem, stability can decide the step size at loose tolerances
and accuracy at tight ones. Robertson's chemical reactions are a standard example of a very stiff problem.

```csharp
using Axiotypic.Numerics.DifferentialEquations;

OdeFunction reactions = (t, y, dy) =>
{
    dy[0] = -0.04 * y[0] + 1e4 * y[1] * y[2];
    dy[2] = 3e7 * y[1] * y[1];
    dy[1] = -dy[0] - dy[2];
};
var tight = new OdeOptions { RelativeTolerance = 1e-8, AbsoluteTolerance = 1e-11 };
var usual = Ode.Solve(reactions, 0, [1, 0, 0], 40);          // about 40,500 attempted steps
var tighter = Ode.Solve(reactions, 0, [1, 0, 0], 40, tight); // about 40,300, consistent with stiffness
var ratio = (double)(tighter.AcceptedSteps + tighter.RejectedSteps) / (usual.AcceptedSteps + usual.RejectedSteps);
```

RK45 is still accurate on this problem, but slow. If the time is acceptable, raise both limits.

```csharp
var raised = new OdeOptions { MaxSteps = 10_000_000, MaxEvaluations = 100_000_000, DenseOutput = false };
var final = Ode.Solve(reactions, 0, [1, 0, 0], 1000, raised); // Converged, after about 2,000,000 attempted steps
```

```fsharp
open System
open Axiotypic.Numerics.DifferentialEquations

let reactions = OdeFunction(fun _ y dy ->
    dy[0] <- -0.04 * y[0] + 1e4 * y[1] * y[2]
    dy[2] <- 3e7 * y[1] * y[1]
    dy[1] <- -dy[0] - dy[2])
let raised = OdeOptions(MaxSteps = 10_000_000, MaxEvaluations = 100_000_000, DenseOutput = false)
let final = Ode.Solve(reactions, 0.0, ReadOnlySpan<float>([| 1.0; 0.0; 0.0 |]), 1000.0, raised)
```

- **Estimate the work first.** `FinalTime` shows how far a stopped solve got. With the default limits this one stops
  near t = 85, which suggests about 1,200,000 steps to reach t = 1,000. It needs more, because it becomes stiffer on the
  way.
- **Turn off dense output.** It would keep almost 300 MB here.
- **Keep the absolute tolerance well below every component that matters.** Here `y[1]` never exceeds 0.00004. With an
  absolute tolerance of 1e-6 and a relative tolerance of 1e-3, it becomes negative. The calculated values then grow
  without limit, and the solver stops with `StepSizeUnderflow`.
- **Know when to use another solver.** Raising the limits does not help enough if the equations are slow to evaluate, or
  if you solve them many times, as in a fit. An implicit method suits those, and this library has none. SciPy's
  [`solve_ivp`](https://docs.scipy.org/doc/scipy/reference/generated/scipy.integrate.solve_ivp.html) has several, such
  as `Radau` and `BDF`.

## Sampling the solution

Use `FinalValue` for a scalar, or `FinalState` for all components. With dense output, `StepTimes` includes the initial
time and each accepted endpoint. `Evaluate(time, destination)` writes a single state. The batch overload writes
one contiguous state per requested time, in caller order, into a disjoint destination. Queries outside the interval
reached are rejected. The solution can be sampled concurrently with independent destinations. At extreme magnitudes an
interpolated value can overflow even when both endpoints are finite.

Dense output stores 48 bytes per component plus 16 bytes for the step length and endpoint time per accepted step,
before storage overhead. Set `DenseOutput = false` to discard each step's polynomial after locating events. Only the
initial and final times can then be queried. The solver still stores a state snapshot for each event it records.

## F# example

```fsharp
open System
open Axiotypic.Numerics.DifferentialEquations

let rates = OdeFunction(fun _ y dy ->
    dy[0] <- y[1]
    dy[1] <- -y[0])
let zero = OdeEvent(OdeEventFunction(fun _ y -> y[0]), OdeEventDirection.Falling, true)
let options = OdeOptions(Method = OdeMethod.RK4, InitialStep = 0.01, Events = [| zero |])
let result = Ode.Solve(rates, 0.0, ReadOnlySpan<float>([| 1.0; 0.0 |]), 5.0, options)
if result.Status <> OdeStatus.TerminalEvent then failwithf "Stopped with %A" result.Status
let firstCrossing = result.FinalTime // approximately pi/2
```

## Validation

The .NET tests use checked-in [reference data](test/Axiotypic.Numerics.Tests/ReferenceValues/ode.json).
To regenerate from the repository root run the following commands.

```shell
cd numerics/test/Axiotypic.Numerics.Tests/ReferenceValues
uv run --locked ode.py
```

The generator checks SciPy DOP853 trajectories against analytical solutions where available, compares single-step dense
output with SciPy RK23 and RK45, and uses independent NumPy matrix powers for fixed steps. Projectile cases check event
states and times with and without drag. Additional tests cover convergence order, conservation, step rejection, work
limits and rounding. See the [performance measurements](benchmarks/Differential-equations-performance.md).
