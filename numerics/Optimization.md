# Optimization and root finding

The solvers are part of `Axiotypic.Numerics`. Import `Axiotypic.Numerics.Optimization`.
The deterministic solvers use double precision and call your function synchronously.
For mini-batches, compute a gradient and pass it to an SGD or Adam step.

| What you need | Method | Assumptions |
| --- | --- | --- |
| [Loss and gradient](#batch-losses) | `Losses` | Finite predictions or logits and one target per row |
| [Mini-batch updates](#stochastic-gradient-updates) | `Optimizers.Sgd` or `Optimizers.Adam` | One gradient per step in the same order as the parameters |
| A local minimum in one or more unconstrained variables | `Lbfgs.Minimize` | A smooth, deterministic objective and its gradient |
| A local minimum with individual parameter bounds | `LbfgsB.Minimize` | The same objective and gradient, with a lower and upper bound for each variable |
| A nonlinear least-squares fit | `LevenbergMarquardt.Minimize` | Smooth, deterministic residuals and an optional Jacobian |
| [A fit with parameter bounds](#nonlinear-least-squares-with-bounds) | `LevenbergMarquardt.MinimizeBounded` | The same residuals, with a closed interval for each parameter |
| A minimum on a closed interval | `ScalarMinimization.Brent` | A continuous, unimodal function, finite at both ends and throughout the interval |
| A zero inside a bracket | `RootFinding.Brent` | A continuous function with opposite signs at the ends or a zero at an endpoint |
| A zero with predictable interval reduction | `RootFinding.Bisection` | The same assumptions as Brent–Dekker |

## Batch losses

Each call returns a `double` loss and writes the derivative with respect to each **score**. Use `float` or `double` for
scores and gradients. [Generic code can check the type first](#choose-a-precision-in-generic-code). By default
`LossReduction.Mean` divides both by the number of observations, including for a short final batch. Use
`LossReduction.Sum` for a summed objective such as a negative log likelihood.

| Method | Per-observation loss | Derivative before reduction |
| --- | --- | --- |
| `HalfSquaredError` | Half the squared difference between prediction and target | Prediction minus target |
| `BinaryCrossEntropyFromLogits` | Negative log probability of label 0 or 1 | Sigmoid of the logit minus the label |
| `CrossEntropyFromLogits` | Negative log probability of the selected class | Row softmax minus the one-hot label |

For a linear predictor, multiply the score gradient by the transposed design to obtain
the **parameter** gradient. This binary classifier starts at zero with a mean loss of
log(2). Its first step leaves the intercept at zero and raises the slope to 0.05.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Optimization;

var x = new ReadOnlyTensorSpan<double>([1, -1, 1, 1], [2, 2]);
var state = Optimizers.Sgd(0.1).Start<double>([0, 0]);
Span<double> scores = stackalloc double[2];
Span<double> gradient = stackalloc double[2];
Matrix.MultiplyVector(x, state.Parameters, scores);
double loss = Losses.BinaryCrossEntropyFromLogits(scores, [0, 1], scores);
Matrix.MultiplyVector(x, scores, gradient, 1, 0, transpose: true);
state.Step(gradient);
```

For multiple classes, pass a rank-two tensor of shape [observations, classes] and one
zero-based integer label per row. The example has two tied classes in each row.

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Numerics.Optimization

let evaluate () =
    let shape = [| 2n; 2n |]
    let logits = ReadOnlyTensorSpan<single>(Array.zeroCreate<single> 4, ReadOnlySpan<nativeint>(shape))
    let output = Array.zeroCreate<single> 4
    let gradient = TensorSpan<single>(output, ReadOnlySpan<nativeint>(shape))
    let loss = Losses.CrossEntropyFromLogits(&logits, ReadOnlySpan<int>([| 0; 1 |]), &gradient)
    loss, output

let loss, output = evaluate ()
// output holds [| -0.25f; 0.25f; 0.25f; -0.25f |]
```

- Supply a nonempty batch and at least two classes for multiclass loss. The gradient must
  match the score shape. It may overwrite the exact score view, as in the C# example.
  Use separate storage for targets and labels. Partial overlap and broadcast outputs are invalid.
- Pass raw logits. The binary calculation uses the signed margin. The multiclass calculation shifts each row by
  its maximum and keeps the leading exponential separate, preserving small losses and derivatives when the winning
  probability rounds to one. Both calculations scale tiny probabilities before summing or averaging them so that
  individual terms can contribute even when they would round to zero on their own.
- The kernels check shapes, labels, overlap and finite inputs before writing. A loss outside
  double range returns positive infinity. A squared-error derivative too large for the output
  throws `OverflowException` before writing. Check the returned loss before updating a model.

See the [NumPy and SciPy reference cases](test/Axiotypic.Numerics.Tests/ReferenceValues/losses.py),
[Bayesian gradient comparison](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/LossGradientTests.cs)
and [performance measurements](benchmarks/Losses-performance.md).

## Stochastic gradient updates

Start a separate state for each fit. Supply the derivative of a loss to **minimize**.
For a mean loss, divide by the actual batch size once. The [batch losses](#batch-losses) do this by default.
Accumulate contributions from repeated uses of a shared weight into one gradient slot.

The following step freezes an intercept and clips the trainable gradient `[3, -4]` to length 1. The original norm is 5.
Both examples update the slopes to about `[-0.25, 0.25]`. The frozen gradient of 99 has no effect.

```csharp
using Axiotypic.Numerics.Optimization;

var rule = Optimizers.Adam(learningRate: 0.01);
var state = rule.Start<float>([2, 0, 0], [new(1, Frozen: true), new(2)]);
double norm = state.Step([99, 3, -4], learningRate: 0.25, maxGradientNorm: 1);
float[] coefficients = state.Parameters.ToArray();
var saved = state.Copy();
```

```fsharp
open System
open Axiotypic.Numerics.Optimization

let rule = Optimizers.Adam(0.01)
let blocks = [| ParameterBlock(1, true); ParameterBlock(2, false) |]
let initial = [| 2.f; 0.f; 0.f |]
let state = rule.Start(ReadOnlySpan<single>(initial), ReadOnlySpan<ParameterBlock>(blocks))
let gradient = [| 99.f; 3.f; -4.f |]
let norm = state.Step(ReadOnlySpan<single>(gradient), Nullable 0.25, Nullable 1.0)
let coefficients = state.Parameters.ToArray()
let saved = state.Copy()
```

### State and replay

- `Start` copies finite `float` or `double` parameters and the block layout. The default is
  one trainable block. Otherwise the positive block lengths must cover the vector in order,
  with at least one trainable block. The layout stays fixed for the life of the state.
- `Step` checks the entire gradient for finite entries, computes the Euclidean norm over trainable slots and applies
  one common clipping factor before updating any moments. A norm beyond the range of `double` returns positive infinity.
  Clipping still works. An invalid input or overflowing update leaves the state unchanged.
- `Parameters` is a borrowed read-only view. Use it before the next step or call `ToArray()` for an independent
  scoring snapshot. `Copy()` makes an independent in-memory continuation including the rule, parameters, history and
  `StepCount`. Use separate copies for parallel runs.
- The caller chooses the batch, stopping condition and learning rate schedule.
  A rate supplied to `Step` applies once. To reproduce a run, also preserve the data order,
  next batch and random source state. Alternatively, derive each batch from a fixed
  seed and its logical step, as in the [Philox replay test](test/Axiotypic.Numerics.Tests/Optimization/StochasticOptimizerTests.cs).

### Update rules

With clipped gradient g and step size η, SGD accumulates velocity v = μv + g from
zero and subtracts ηv. Set `momentum` to zero for plain SGD.

[Adam](https://arxiv.org/abs/1412.6980) defaults to η = 0.001, β₁ = 0.9, β₂ = 0.999 and ε = 1e−8. For bias-corrected
mean m and root mean square r, each step subtracts `η × m / (r + ε)`. The correction uses the running sum of geometric
weights, avoiding subtraction of nearly equal powers. When gradients have opposite signs, Adam combines them before
normalizing the mean where possible. This keeps cancellation errors from dominating later steps when r is small.
Storing the root mean square avoids squaring an extreme gradient. If the quotient alone would overflow or underflow,
the update combines its scale with the learning rate before applying it.

History and norm calculations use double precision. Each accepted update rounds
the parameters to their declared precision.

The [reference tests](test/Axiotypic.Numerics.Tests/Optimization/StochasticOptimizerReferenceTests.cs) compare every
step with NumPy using explicit bias correction. SciPy checks Gaussian and logistic gradients by finite differences. See
the [step benchmarks](benchmarks/Stochastic-optimizers-performance.md) for timing and memory use.

## Choose a precision in generic code

The losses and `Start` accept any type that meets their generic constraint, but they calculate only with `float` and
`double`. For another type, such as `Half`, they throw `NotSupportedException`. Generic code can ask first. Neither
question needs data, an optimizer or a state.

| Question | What it covers |
| --- | --- |
| `Losses.IsSupported<T>()` | The three [batch losses](#batch-losses) |
| `StochasticOptimizer.IsSupported<T>()` | `Start`, for both SGD and Adam |

Each answer covers only the operations in its row. Ask about each kind that you use, because other parts of Numerics
support other types.

This step moves each estimate from zero halfway to its target. It chooses the precision before it allocates a gradient.
`Half` is not supported, so the calculation uses `double`.

```csharp
using System.Numerics;
using Axiotypic.Numerics.Optimization;

double[] estimates = Step<Half>([1, -3]); // [0.5, -1.5]

static double[] Step<T>(double[] targets) where T : struct, IFloatingPointIeee754<T>
{
    if (!Losses.IsSupported<T>() || !StochasticOptimizer.IsSupported<T>())
    {
        return Step<double>(targets);
    }

    var values = Array.ConvertAll(targets, T.CreateChecked);
    var gradient = new T[values.Length];
    var state = Optimizers.Sgd(0.5).Start<T>(new T[values.Length]);
    Losses.HalfSquaredError(state.Parameters, values, gradient, LossReduction.Sum);
    state.Step(gradient);
    return Array.ConvertAll(state.Parameters.ToArray(), double.CreateChecked);
}
```

```fsharp
open System
open System.Numerics
open Axiotypic.Numerics.Optimization

let rec step<'T when 'T: struct and 'T: (new: unit -> 'T) and 'T :> ValueType and 'T :> IFloatingPointIeee754<'T>>
    (targets: double array)
    : double array =
    if not (Losses.IsSupported<'T>() && StochasticOptimizer.IsSupported<'T>()) then
        step<double> targets
    else
        let values = targets |> Array.map (fun target -> 'T.CreateChecked target)
        let gradient = Array.zeroCreate<'T> values.Length
        let state = Optimizers.Sgd(0.5).Start(ReadOnlySpan<'T>(Array.zeroCreate<'T> values.Length))
        Losses.HalfSquaredError(state.Parameters, ReadOnlySpan<'T>(values), gradient.AsSpan(), LossReduction.Sum)
        |> ignore
        state.Step(ReadOnlySpan<'T>(gradient)) |> ignore
        state.Parameters.ToArray() |> Array.map (fun value -> Double.CreateChecked value)

let estimates = step<Half> [| 1.0; -3.0 |] // [| 0.5; -1.5 |]
```

## L-BFGS

The callback returns the objective and overwrites every element of the gradient span in
parameter order. For example, the following loss has its minimum at `(2, -1)`.

```csharp
using Axiotypic.Numerics.Optimization;

static double Loss(ReadOnlySpan<double> point, Span<double> gradient)
{
    var x = point[0] - 2;
    var y = point[1] + 1;
    gradient[0] = 2 * x;
    gradient[1] = 4 * y;
    return x * x + 2 * y * y;
}

var options = new LbfgsOptions { HistorySize = 3, GradientTolerance = 1e-8 };
var fit = Lbfgs.Minimize(Loss, [0, 0], options);
if (!fit.Converged)
{
    throw new InvalidOperationException($"Stopped after {fit.Evaluations} calls with {fit.Status}.");
}

var estimate = fit.Point.Span;
```

The same callback works from F#.

```fsharp
open System
open Axiotypic.Numerics.Optimization

let loss =
    ObjectiveGradient(fun point gradient ->
        let x = point[0] - 2.0
        let y = point[1] + 1.0
        gradient[0] <- 2.0 * x
        gradient[1] <- 4.0 * y
        x * x + 2.0 * y * y)

let options = LbfgsOptions(HistorySize = 3, GradientTolerance = 1e-8)
let fit = Lbfgs.Minimize(loss, ReadOnlySpan<float>([| 0.0; 0.0 |]), options)
if not fit.Converged then failwithf "Search stopped with %A" fit.Status
```

L-BFGS approximates the inverse Hessian using recent changes in the parameters and their gradients. The two-loop
recursion costs O(nm) time and storage for n parameters and m saved pairs. Each search owns its result vector and rents
temporary storage from the array pool. The initial vector is copied. Never retain references to the callback buffers.

The line search checks the strong Wolfe conditions with sufficient decrease coefficient `1e-4` and curvature coefficient
`0.9`. Near the minimum, the rounding error of a summed loss can be larger than the change from one step to the next. If
the predicted decrease is within `2^-46 * abs(previous loss)` and the absolute change is within
`2^-40 * abs(previous loss)`, the search uses the slopes at the two ends of the step instead of the two losses. For a
quadratic loss, half the sum of those slopes times the step is the exact change. The curvature condition still applies.
If the computed loss rises, the search also evaluates the point halfway along the step. It keeps the step only if the
three slopes together show a decrease. That extra call counts toward `MaxEvaluations`.

A long sum with many equal terms, such as the loss for one yes-or-no predictor, can have a larger rounding error. So near
the end of a search both limits are `2^-30 * abs(previous loss)`. The end is when the predicted decrease is at most
`2^-10` of the decrease since the initial point. If the computed loss rises on a step that needs these wider limits, its
three slopes must also lie close to a straight line. A search that starts very close to the minimum has little decrease
to compare with, so it can still fail on such a loss.

The gradient has rounding error too. If that error is above `GradientTolerance`, the search seldom converges. It stops
with `Stagnation` after 100 steps judged by their slopes without progress. Progress is a new smallest gradient norm. A
fall in the computed loss counts too, unless the loss has risen since that norm was reached, because noise can also
lower it. The last point can still be close to the minimum. Sum the gradient more accurately, or raise the tolerance.

The rounding error of a plain sum grows with the number of terms. If it changes the loss by more than these limits, the
search can end with `LineSearchFailed` or `Stagnation` close to the minimum. First look for cancellation in the loss and
remove it. For a long sum, or one whose terms have both signs, keep what each addition loses and add it at the end:

```csharp
double sum = 0, lost = 0;
foreach (var term in terms)
{
    var next = sum + term;
    lost += Math.Abs(sum) >= Math.Abs(term) ? sum - next + term : term - next + sum;
    sum = next;
}

var loss = sum + lost;
```

If the loss still has too much error but the gradient does not, search again from the last point x₀ with
gradient g₀, and return `(g₀ + g)·(x − x₀) / 2` in place of the loss. This is the change in a quadratic, so
it is only valid near the minimum. Reject a trial if its true loss rises by more than the rounding error. The
[mixed-model solver](../site/guides/regression/limits-of-mixed-models.qmd#derivatives-and-rounding) does this.

After a trial overshoots, interpolation chooses the next step between the best step so far and the overshoot. The search
bisects that bracket instead if the overshoot gave a non-finite value or the bracket has barely shrunk. Until a trial
in the current search has reduced the loss enough, it divides a step that gives a non-finite value by ten, because the
domain can be far smaller than that step. An objective can therefore return infinity or NaN outside its domain.

Far from a minimum, the saved pairs can describe the wrong curvature. When a line search along a quasi-Newton direction
fails, the solver drops the pairs and tries steepest descent once from the same point. A second failure in a row ends
the search. The extra trials count toward `MaxEvaluations`.

| Option | Default | Effect |
| --- | ---: | --- |
| `HistorySize` | 10 | Maximum number of correction pairs |
| `GradientTolerance` | 1e-6 | Stop when the largest absolute gradient component is at most this value |
| `MaxIterations` | 1,000 | Limit on accepted steps |
| `MaxEvaluations` | 10,000 | Total objective calls including the start and rejected trials |
| `MaxLineSearchEvaluations` | 40 | Limit on trial steps per search direction, without the midpoints |
| `InitialStep` | `null` | Largest change in any parameter on the first trial. `null` uses 1, or the absolute value of the parameter with the steepest slope if that is larger |

Supply a nonempty, finite starting vector. Use consistent scales for the parameters and choose a gradient tolerance
appropriate to the units and magnitude of the loss. For maximum likelihood estimation, minimize the negative log
likelihood and supply its gradient. Fit positive parameters in log coordinates when appropriate and apply the
chain rule. For a nonconvex loss, compare several starting points. A small gradient alone cannot distinguish a
local minimum from a saddle point.

### Choose the first step

`Converged` means that the gradient is small, not that the point is a minimum. The gradient is also small where the loss
is level. If the nearest minimum is much narrower than the first step, the search can jump over it and stop on level
ground. Set `InitialStep` to no more than about the width of the narrowest minimum that matters, in the units of the
parameters:

```csharp
// The loss is about 1 on the left and 0.5 on the right of a narrow valley near 0.1.
static double Valley(ReadOnlySpan<double> point, Span<double> gradient)
{
    var z = (point[0] - 0.1) / 0.05;
    var valley = 5 * Math.Exp(-0.5 * z * z);
    var step = 1 / (1 + Math.Exp(-(point[0] - 0.1) / 0.02));
    gradient[0] = valley * z / 0.05 - 0.5 * step * (1 - step) / 0.02;
    return 1 - 0.5 * step - valley;
}

var missed = Lbfgs.Minimize(Valley, [-0.05]); // Converged at 0.95, where the loss is 0.5
var found = Lbfgs.Minimize(Valley, [-0.05], new() { InitialStep = 0.01 }); // Converged at 0.103, where it is -4.26
```

The same length applies if the solver drops its saved pairs and tries steepest descent again. A short first step costs
little, because each trial doubles the last until the search has gone far enough. But it can double at most 39 times with
the default `MaxLineSearchEvaluations`. A length below about `1e-10` of the distance to the minimum can therefore fail
with `LineSearchFailed`. Later steps can still be long, so a short first step does not ensure that the search finds the
nearest minimum. L-BFGS-B uses the option in the same way, but keeps every parameter within its bounds.

### Set the gradient to zero with `Fill`

An objective often sets the gradient to zero, then loops over the rows and adds to it. If the loop calls `Math.Exp` or
`Math.Log`, start with `gradient.Fill(0)`, not `gradient.Clear()`. Call the math function directly, not through a
delegate made from it.

Code analysis rule [CA1855](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1855) suggests
the reverse, so suppress it there.

```csharp
#pragma warning disable CA1855 // On .NET 11, Clear slows the calls to Math.Exp that follow.
gradient.Fill(0);
#pragma warning restore CA1855
```

On .NET 11.0.1, `Clear` leaves the processor in a state that slows these functions when the span has 9 to 128 `double`
values. The [integration benchmarks](benchmarks/Integration-performance.md#integrands-that-call-native-code) explain the
cause. This table gives the time in seconds of one run of the No-U-Turn sampler (NUTS) on a Poisson log density written
by hand, with 5,000 rows, 20 parameters and 400 transitions. The draws are the same in every case.

| Build | `Fill(0)`, direct calls | `Clear`, direct calls | `Fill(0)`, delegate | `Clear`, delegate |
| --- | ---: | ---: | ---: | ---: |
| JIT with default settings | 0.67 | 0.67 | 3.21 | 3.25 |
| JIT without profile-guided optimization | 0.66 | 3.17 | 0.68 | 3.27 |
| Native AOT with `IlcInstructionSet=native` | 0.66 | 3.19 | 0.66 | 3.28 |

In the Linux test, the default JIT inlined `Fill` into the density, which then used 256-bit registers.
It emitted `vzeroupper` to clear their upper halves before the direct call to `Math.Exp`, but omitted it before
the delegate call. That explains why the delegate was slow even after `Fill(0)`.

The figures are from 31 December 2026 on a shared virtual machine with an Intel Xeon at 2.1 GHz and Linux. Each is the
median of five processes, which each gave the median of three runs. Other processors and systems can differ. To repeat
the comparison, follow [these steps](../notes/performance/aot-jit-comparison/Reproduce.md#compare-ways-to-reset-a-gradient).

## L-BFGS-B

Use the same objective and gradient as for L-BFGS. To constrain the example above to
`x <= 1` and `y >= -2`, supply one lower and one upper bound for each parameter.

```csharp
var bounded = LbfgsB.Minimize(Loss, [0, 0],
    [double.NegativeInfinity, -2], [1, double.PositiveInfinity], options);
if (!bounded.Converged)
{
    throw new InvalidOperationException($"Search stopped with {bounded.Status}.");
}

var optimum = bounded.Point.Span; // (1, -1)
```

Equal finite bounds fix a parameter. With any finite bound, the solver copies the bounds and projects the starting
vector onto the box before the first callback. It keeps every trial feasible. Write every component of the gradient,
including derivatives for fixed parameters. With all bounds infinite, the search uses `Lbfgs.Minimize` directly.

The solver follows the projected steepest descent path to the first local minimum of its quadratic model, the
generalized Cauchy point. It then uses conjugate gradients to refine the step in the free coordinates. The line
search can accept a feasible endpoint when the objective is still decreasing there. If a search with saved pairs
fails and evaluations remain, the solver drops the pairs and retries. With n parameters and m saved pairs, the model
can take O(nm²) time. Sorting the times at which coordinates reach their bounds takes O(n log n) time. Storage
grows linearly with n for a fixed `HistorySize`.

For a bounded search, `LbfgsOptions.GradientTolerance` applies to `ProjectedGradientNorm`, the infinity norm of
`x - project(x - gradient)`. At the example optimum the first derivative is −2. Increasing x would reduce the loss but
would leave the box, so that component contributes zero to the projected norm. A narrow box also limits the projected
norm. If no side of the box is wider than the tolerance, the search returns the projected starting point as converged
after one call. Choose the tolerance in light of both parameter ranges and loss scaling.

## Nonlinear least squares

`LevenbergMarquardt.Minimize` seeks a local minimum of half the sum of squared
residuals. For example, fit the decay curve `a * exp(-b * t)` at times 0, 1, 2 and 3.

```csharp
using Axiotypic.Numerics.Optimization;

double[] observed = [8, 4, 2, 1];

void Decay(ReadOnlySpan<double> point, Span<double> residuals, Span<double> jacobian)
{
    for (var i = 0; i < observed.Length; i++)
    {
        var factor = Math.Exp(-point[1] * i);
        var prediction = point[0] * factor;
        residuals[i] = prediction - observed[i];
        jacobian[2 * i] = factor;
        jacobian[2 * i + 1] = -i * prediction;
    }
}

var fit = LevenbergMarquardt.Minimize(Decay, [6, 0.5], observed.Length);
if (!fit.Converged)
{
    throw new InvalidOperationException($"Fit stopped with {fit.Status}.");
}

var parameters = fit.Point.Span; // (8, log(2))
var residualSumOfSquares = 2 * fit.Cost;
```

For m observations and n parameters, fill all m residuals and all m × n derivatives. The Jacobian is row-major, with
the derivative of residual i with respect to parameter j at `i * n + j`. Use the same sign convention for residuals and
derivatives. For weighted least squares, multiply each residual and the corresponding row of derivatives by the square
root of its weight. The returned `Residuals` belong to the returned `Point`. `ResidualNorm` is their Euclidean norm.

If derivatives are unavailable, supply just the residuals. Central differences usually cost two extra calls per
parameter at each linearization. When only one perturbed point gives finite residuals, the solver uses a one-sided
difference. Each call counts toward the evaluation budget. The solver skips a probe outside the finite range of
`double` without calling the function.

Each perturbation is `DifferenceStep` times the absolute parameter, or times one at zero. A step of the fit can cancel
nearly all of a parameter and leave only rounding error. A perturbation relative to that would measure rounding, not a
derivative. The solver then uses the size from before that step, with a relative step no larger than the default. For a
nonzero parameter smaller in magnitude than `DifferenceStep`, rounding can still erase every difference. The solver then
tries the absolute `DifferenceStep` once.

```csharp
void Residuals(ReadOnlySpan<double> point, Span<double> residuals)
{
    for (var i = 0; i < observed.Length; i++)
    {
        residuals[i] = point[0] * Math.Exp(-point[1] * i) - observed[i];
    }
}

var numerical = LevenbergMarquardt.Minimize(Residuals, [6, 0.5], observed.Length);
```

To let a caller stop a long fit, pass options (or `null` for the defaults) and a `CancellationToken` as the last two
arguments. Both forms of `Minimize` accept them. The example asks the fit to stop after ten seconds.

```csharp
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
var limited = LevenbergMarquardt.Minimize(Decay, [6, 0.5], observed.Length, null, timeout.Token);
```

```fsharp
open System
open System.Threading
open Axiotypic.Numerics.Optimization

let fitWithin (limit: TimeSpan) (model: ResidualFunction) (start: float array) count =
    use timeout = new CancellationTokenSource(limit)
    LevenbergMarquardt.Minimize(model, ReadOnlySpan<float>(start), count, null, timeout.Token)
```

The solver checks the token before and after each callback, including difference probes, and between trial steps. It
cannot interrupt a callback that is running, but a slow callback can check the same token. A canceled fit throws
`OperationCanceledException` with the caller's token and returns no partial result. It never reports cancellation as a
`SolverStatus`. To keep the last accepted point after a limit, set `MaxEvaluations` or `MaxIterations` instead.

The trust region uses Jacobian column norms to scale each parameter. A parameter counts toward the step tolerance
only once a residual has depended on it. If its derivatives stay zero, it keeps its starting value. Each linearization
uses column-pivoted Householder QR. Givens rotations update the triangular system as the damping changes. This dense
method needs O(mn + n²) storage. If the Jacobian lacks full column rank, several parameter vectors may give the same
predictions. Check identifiability before interpreting individual estimates.

| `LevenbergMarquardtOptions` | Default | Effect |
| --- | ---: | --- |
| `GradientTolerance` | 1e-10 | Maximum absolute cosine between the residual vector and a Jacobian column |
| `FunctionTolerance` | 1e-12 | Relative tolerance on actual and predicted cost changes |
| `StepTolerance` | 1e-12 | Relative step tolerance in scaled parameter space |
| `DifferenceStep` | ≈ 6.06e-6 | Difference step times the absolute parameter value, using one for a zero parameter and the earlier size after a cancellation |
| `MaxIterations` | 1,000 | Maximum accepted steps |
| `MaxEvaluations` | 10,000 | Total callback budget, including numerical differentiation and rejected trials |

Zero disables the function or step test. With `GradientTolerance` set to zero, the gradient test passes only at
an exact zero. Keep at least one tolerance positive. A zero residual ends the fit immediately. Convergence can
also occur on a flat part of a nonlinear model. Compare the costs from different starting points.

### Nonlinear least squares with bounds

Use `MinimizeBounded` to keep the amplitude and decay rate nonnegative. With the callbacks above, both fits give
the same interior solution. If the observations rise instead, for example `[1, 2, 3, 4]`, the best decay curve is
constant at 2.5. The rate is exactly zero and `ActiveBounds.Span[1]` is `ActiveBound.Lower`.

```csharp
double[] upper = [double.PositiveInfinity, double.PositiveInfinity];
var analyticFit = LevenbergMarquardt.MinimizeBounded(Decay, [6, 0], observed.Length, [0, 0], upper);
var numericalFit = LevenbergMarquardt.MinimizeBounded(Residuals, [6, 0], observed.Length, [0, 0], upper);
```

In F#, the same two overloads can fit a single parameter. The residual is `x - 3`. At the solution of 2 the derivative
of its square is −2. Any feasible move away from this upper bound increases the cost.

```fsharp
open System
open Axiotypic.Numerics.Optimization

let fitBoth () =
    let model = ResidualFunction(fun point residuals -> residuals[0] <- point[0] - 3.0)
    let analytic =
        ResidualJacobian(fun point residuals jacobian ->
            model.Invoke(point, residuals)
            jacobian[0] <- 1.0)
    let start = ReadOnlySpan<float>([| 0.0 |])
    let lower = ReadOnlySpan<float>([| 0.0 |])
    let upper = ReadOnlySpan<float>([| 2.0 |])
    let first = LevenbergMarquardt.MinimizeBounded(analytic, start, 1, lower, upper)
    let second = LevenbergMarquardt.MinimizeBounded(model, start, 1, lower, upper)
    first, second
```

Supply one lower and one upper bound per parameter. Use negative infinity for a missing lower bound and positive
infinity for a missing upper bound. Equal finite endpoints fix a parameter. The solver copies the bounds and moves
each finite starting value into its interval before the first callback. Every trial and difference probe stays inside
the box. Numerical derivatives skip fixed coordinates. Near a limit, the solver fits a quadratic through the current
value and two probes on the side with more room. If both probes give non-finite residuals, the solver tries the other
side when it has room and the evaluation budget permits. A single finite probe gives a secant. An analytic callback
must fill every Jacobian column, including fixed columns.

For the cost gradient `g = Jᵀr`, a positive component at a lower bound or a negative one at an upper bound points to
descent outside the box. The solver leaves those parameters and fixed parameters out of the scaled gradient test and
step. Before stopping on a small accepted step or cost change, the solver rechecks blocked directions at the new
point. If a parameter can now leave its bound and its scaled gradient exceeds the tolerance, the fit continues.
With numerical derivatives the extra probes count toward the evaluation budget.

The free columns use the same scaling as the unconstrained fit. When a step crosses a bound, the solver compares the
predicted cost decrease of the clipped step with that of a projected gradient step. This is a local method for
individual bounds.

Check `Status` before interpreting `Point`. Each entry of `ActiveBounds` reports exact equality with a limit as
`Lower`, `Upper` or `Fixed`, and `None` otherwise. The array is empty for `Minimize`. Twice `Cost` gives the residual
sum of squares. `Evaluations` counts every callback, including probes and rejected trials. On `EvaluationLimit` or
`IterationLimit` the point and residuals are the last accepted pair, or the projected start and its residuals.

A non-finite initial evaluation stops the fit with `NonFiniteValue`. A non-finite trial shrinks the trust region.
If only one probe gives finite residuals the derivative uses that side. If no usable probe gives finite residuals
the fit stops with `NonFiniteValue`. To interrupt the fit, pass options (or `null` for defaults) and a
`CancellationToken` as the last two arguments. Cancellation is checked before and after callbacks and between trials.
It throws `OperationCanceledException` and returns no partial result.

## Scalar searches

```csharp
using Axiotypic.Numerics.Optimization;

var options = new ScalarSolverOptions { AbsoluteTolerance = 1e-10, RelativeTolerance = 0 };
var root = RootFinding.Brent(x => Math.Cos(x) - x, 0, 1, options);
var bisected = RootFinding.Bisection(x => Math.Cos(x) - x, 0, 1, options);
var minimum = ScalarMinimization.Brent(x => x + 2 / x, 0.1, 10, options);
```

The first two calls solve `cos(x) = x` near 0.7390851332. The third minimizes `x + 2/x` at the square root of two. Both
Brent methods use interpolation, with different safeguards for each task.

- **Roots.** Brent–Dekker tries a secant or inverse quadratic step, falling back to bisection when a step is unsafe
  or makes too little progress. Bisection samples the rounded midpoint. An exact zero ends the search immediately,
  including at an endpoint. Otherwise, the result reports the final endpoint with the smaller absolute residual.
  A sign change across a discontinuity can converge to a point where the function has no zero. A root of even
  multiplicity may have no sign change. Where the function is flat at its root, as (x − 3)³ is, Brent–Dekker can need
  about twice as many calls as bisection.
- **Minima.** Brent's minimizer tries the vertex of a parabola through three samples and uses golden-section steps
  when interpolation is unsuitable. It evaluates the lower and upper bounds first, so a monotone function can return an
  endpoint exactly. Isolate a single minimum and choose a scale that preserves differences in function values. Ties on a
  flat region away from the minimum can discard the optimum.

Use finite bounds with `lowerBound < upperBound`. The default tolerance on position is `1e-12 + 1e-12 * abs(X)`. The two
terms use `AbsoluteTolerance` and `RelativeTolerance` respectively. Each must be finite and non-negative, with at least
one positive. Use an absolute tolerance appropriate to the scale of the problem near zero.

The root search stops when the interval width meets the tolerance. The minimizer stops when the distances from the best
sample to both bounds meet it. A side with no interior representable value needs no more work. Always check `Value` if a
small function residual matters. Near a smooth minimum, distinct positions can round to the same objective value, so the
final interval alone cannot certify the error in the estimate.

Each search allows 200 iterations and 500 evaluations by default. An endpoint call uses
one evaluation. Each subsequent interior call counts as both an iteration and an evaluation.
`X`, `Value`, `LowerBound` and `UpperBound` describe the final sample and interval.

## Interpreting the result

Check `Converged` before using the result. `Status` records the stopping reason.
Invalid arguments throw before the search begins. Exceptions from callbacks propagate.

| Status | Interpretation |
| --- | --- |
| `Converged` | The method reached its stopping criterion. |
| `IterationLimit`, `EvaluationLimit` | The search ran out of work. Inspect the last estimate, tolerance and scale before raising a limit. |
| `InvalidBracket` | The endpoint values have the same nonzero sign. Supply a bracket containing a sign change. |
| `NonFiniteValue` | A scalar search reports the offending sample. Vector solvers stop on invalid starting evaluations and can retry invalid trial steps. |
| `LineSearchFailed` | L-BFGS or L-BFGS-B exhausted its line search budget without finding an acceptable step. Check the gradient, the objective's domain and its rounding error. |
| `Stagnation` | The solver cannot make further representable progress. L-BFGS and L-BFGS-B also report this if rounding error keeps the gradient above the tolerance. |
| `NotStarted` | A default-initialized scalar result. |

On a budget limit the minimizer reports the best sample seen and the root solver reports
its best current endpoint. Vector solvers report the last accepted point on failure,
or the starting point if no step succeeded, after projection for bounded fits.

## Validation

The .NET tests read [checked-in JSON](test/Axiotypic.Numerics.Tests/ReferenceValues).
Regenerate the values from the repository root with the locked Python environment.

```shell
cd numerics/test/Axiotypic.Numerics.Tests/ReferenceValues
uv run --locked lbfgs.py
uv run --locked lbfgsb.py
uv run --locked levenberg_marquardt.py
uv run --locked bounded_least_squares.py
uv run --locked nist_nonlinear.py
uv run --locked optimization_models.py
uv run --locked scalar_minimization.py
uv run --locked root_finding.py
uv run --locked root_finding_problems.py
uv run --locked losses.py
uv run --locked stochastic_optimizers.py
```

- SciPy's L-BFGS-B with no bounds supplies unconstrained solutions for chained Rosenbrock functions and least-squares
  designs, including rank deficiency. NumPy's `lstsq` independently checks the minimum-norm fits obtained from zero.
- L-BFGS-B tests compare bounded Rosenbrock and least-squares solutions with SciPy. For small linear problems, an
  independent NumPy calculation enumerates feasible faces of the box and solves for their free coordinates.
- Nonlinear least-squares tests compare both derivative modes with SciPy's `least_squares(method="lm")` using
  complex-step derivatives. NumPy's `lstsq` checks the linear cases, including designs with columns on different scales.
- Bounded decay fits compare both derivative modes with
  [SciPy's `least_squares`](https://docs.scipy.org/doc/scipy/reference/generated/scipy.optimize.least_squares.html)
  using `method="trf"` and complex-step derivatives. The generator checks the residual sums, parameters and cost
  gradients against hand calculations. SciPy counts numerical derivative calls separately from its evaluation limit.
- Gaussian likelihood tests compare the fitted coefficients and log scale with NumPy least squares and SciPy's normal
  log density. Both root methods solve the scale score equation, while the scalar minimizer fits the same log scale
  directly. Logistic tests cover fits with and without a penalty, including separated responses. SciPy solves the score
  equations. Central differences check the gradients at the start and at the fitted point. A Poisson fit with a log link
  must reach SciPy's solution from a grid of distant starting points.
- The scalar minimization cases compare positions and values with SciPy's `minimize_scalar`, explicitly
  checking endpoints, and with independently calculated optima.
- Root tests compare both methods with SciPy's `brentq` and `bisect`, and polynomial zeros with NumPy's `roots`. Both
  methods also solve 199 [published problems](../docs/numerical-validation.md#what-the-root-finding-check-does) whose
  roots mpmath confirms.

### NIST nonlinear regression

The [NIST StRD collection](https://www.itl.nist.gov/div898/strd/nls/nls_main.shtml) supplies 27 models,
2,176 observations and two starting vectors per model. The generator reads the original files online, or
from a local directory with `--nist-directory PATH`. The .NET tests run offline. They check the analytic
Jacobians by central differences and recover the published parameter standard errors using the Jacobian
pseudoinverse at each certified solution. Nelson fits the logarithm of the response. For Rat43 the
[certified table](https://www.itl.nist.gov/div898/strd/nls/data/LINKS/v-ratkowsky3.shtml) gives 11 residual degrees of
freedom, consistent with 15 observations and four parameters. The raw file lists nine.

| Solver and starting point | Check against the certified coefficients and residual sum of squares |
| --- | --- |
| Levenberg–Marquardt, analytic Jacobian, start 2 | All 27 models |
| Levenberg–Marquardt, numerical Jacobian, start 2 | All 27 models |
| Levenberg–Marquardt, analytic Jacobian, start 1 | All 27 models |
| Levenberg–Marquardt, analytic Jacobian, start 1, with an unused parameter | Coefficients of all 27 models |
| L-BFGS-B, start 2 | 17 positive-parameter models with bounds that contain the certified fit |

The Levenberg–Marquardt tests use tighter tolerances than the defaults and allow 3,000 accepted steps. The unused
parameter adds a zero column to the Jacobian. Lanczos1 has a residual sum of squares near `1.43e-25`, so its comparison
includes a small absolute tolerance for rounding in the residuals.

The bounded tests express each parameter in units of its starting value, constrain it
to between 0.01 and 4 times that value and scale the loss by the initial sum of squares.
These are test constraints. NIST certifies the unconstrained fit.

See [timings, evaluation counts and allocations](benchmarks/Optimization-performance.md).
