# Optimization and root finding

The solvers are part of `Axiotypic.Numerics`. Import `Axiotypic.Numerics.Optimization`.
All methods use double precision and call your function synchronously.

| What you need | Method | Assumptions |
| --- | --- | --- |
| A local minimum in one or more unconstrained variables | `Lbfgs.Minimize` | A smooth, deterministic objective and its gradient |
| A local minimum with individual parameter bounds | `LbfgsB.Minimize` | The same objective and gradient, with a lower and upper bound for each variable |
| A nonlinear least-squares fit | `LevenbergMarquardt.Minimize` | Smooth, deterministic residuals and an optional Jacobian |
| A minimum on a closed interval | `ScalarMinimization.Brent` | A continuous, unimodal function, finite at both ends and throughout the interval |
| A zero inside a bracket | `RootFinding.Brent` | A continuous function with opposite signs at the ends or a zero at an endpoint |
| A zero with predictable interval reduction | `RootFinding.Bisection` | The same assumptions as Brent–Dekker |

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

L-BFGS approximates the inverse Hessian using recent changes in the parameters and their
gradients. The two-loop recursion costs O(nm) time and storage for n parameters and m
saved pairs. Each search owns its result vector and rents temporary storage from the array
pool. The initial vector is copied. Never retain references to the callback buffers.

The line search checks the strong Wolfe conditions with sufficient decrease coefficient
`1e-4` and curvature coefficient `0.9`. A summed loss can round up slightly even when the
gradient has almost vanished. If the predicted decrease and absolute change are both
within `2^-50 * abs(previous loss)`, a trial can also pass the decrease test by halving the
gradient infinity norm. The curvature condition still applies.

Far from a minimum, the saved pairs can describe the wrong curvature. When a line search
along a quasi-Newton direction fails, the solver drops the pairs and tries steepest descent
once from the same point. A second failure in a row ends the search. The extra trials count
towards `MaxEvaluations`.

| Option | Default | Effect |
| --- | ---: | --- |
| `HistorySize` | 10 | Maximum number of correction pairs |
| `GradientTolerance` | 1e-6 | Stop when the largest absolute gradient component is at most this value |
| `MaxIterations` | 1,000 | Limit on accepted steps |
| `MaxEvaluations` | 10,000 | Total objective calls including the start and rejected trials |
| `MaxLineSearchEvaluations` | 40 | Limit on trial steps per search direction |

Supply a nonempty, finite starting vector. Use consistent scales for the parameters and choose
a gradient tolerance appropriate to the units and magnitude of the loss. For maximum
likelihood estimation, minimize the negative log likelihood and supply its gradient.
Fit positive parameters in log coordinates
when appropriate and apply the chain rule. For a nonconvex loss, compare several starting
points. A small gradient alone cannot distinguish a local minimum from a saddle point.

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

Equal finite bounds fix a parameter. The solver projects the finite starting vector onto
the box before the first call and keeps every trial feasible. Write every component of
the gradient, including derivatives for fixed parameters. With all bounds infinite,
the search uses `Lbfgs.Minimize` directly.

The solver follows the projected steepest descent path to the first local minimum of
its quadratic model, the generalized Cauchy point. It then uses conjugate gradients to
refine the step in the free coordinates. The line search can accept a feasible endpoint
when the objective is still decreasing there. As in L-BFGS, a failed search drops the
saved pairs and tries once more. Storage grows linearly with the number of parameters
for a fixed `HistorySize`. With n parameters and m saved pairs, an iteration can take
O(nm²) time against O(nm) for L-BFGS, so a long history costs more here.

For a bounded search, `LbfgsOptions.GradientTolerance` applies to
`ProjectedGradientNorm`, the infinity norm of `x - project(x - gradient)`. At the
example optimum the first derivative is −2. Increasing x would reduce the loss but
would leave the box, so that component contributes zero to the projected norm. A
narrow box also limits the projected norm. Choose the tolerance in light of both
parameter ranges and loss scaling.

## Nonlinear least squares

`LevenbergMarquardt.Minimize` finds a local minimum of half the sum of squared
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

For m observations and n parameters, fill all m residuals and all m × n derivatives.
The Jacobian is row-major, with the derivative of residual i with respect to parameter j
at `i * n + j`. Use the same sign convention for residuals and derivatives. For weighted
least squares, multiply each residual and the corresponding row of derivatives by the
square root of its weight. The returned `Residuals` belong to the returned `Point`.
`ResidualNorm` is their Euclidean norm.

If derivatives are unavailable, supply just the residuals. Central differences usually
cost two extra calls per parameter at each linearization. When only one perturbed
point gives finite residuals, the solver uses a one-sided difference.
For a nonzero parameter smaller in magnitude than `DifferenceStep`, rounding can erase
every difference. The solver then tries the absolute `DifferenceStep` once. All probes
count towards the evaluation budget.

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

The trust region uses Jacobian column norms to scale each parameter. Each linearization
uses column-pivoted Householder QR. Givens rotations update the triangular system as
the damping changes. This dense method needs O(mn + n²) storage. If the Jacobian lacks
full column rank, several parameter vectors may give the same predictions. Check
identifiability before interpreting individual estimates. For parameter bounds, minimize
the squared loss with L-BFGS-B and supply the gradient `Jᵀr` for the half-squared loss.

| `LevenbergMarquardtOptions` | Default | Effect |
| --- | ---: | --- |
| `GradientTolerance` | 1e-10 | Maximum absolute cosine between the residual vector and a Jacobian column |
| `FunctionTolerance` | 1e-12 | Relative tolerance on actual and predicted cost changes |
| `StepTolerance` | 1e-12 | Relative step tolerance in scaled parameter space |
| `DifferenceStep` | ≈ 6.06e-6 | Difference step times the absolute parameter value, using one for a zero parameter |
| `MaxIterations` | 1,000 | Maximum accepted steps |
| `MaxEvaluations` | 10,000 | Total callback budget, including numerical differentiation and rejected trials |

Set a stopping tolerance to zero to disable that test. Keep at least one tolerance
positive. A zero residual ends the fit immediately. Convergence can also occur on a
flat part of a nonlinear model. Compare the costs from different starting points.

## Scalar searches

```csharp
using Axiotypic.Numerics.Optimization;

var options = new ScalarSolverOptions { AbsoluteTolerance = 1e-10, RelativeTolerance = 0 };
var root = RootFinding.Brent(x => Math.Cos(x) - x, 0, 1, options);
var bisected = RootFinding.Bisection(x => Math.Cos(x) - x, 0, 1, options);
var minimum = ScalarMinimization.Brent(x => x + 2 / x, 0.1, 10, options);
```

The first two calls solve `cos(x) = x` near 0.7390851332. The third minimizes
`x + 2/x` at the square root of two. Both Brent methods use interpolation, with
different safeguards for each task.

- **Roots.** Brent–Dekker tries a secant or inverse quadratic step, falling back to
  bisection when a step is unsafe or makes too little progress. Bisection always halves
  the bracket. An exact zero ends the search immediately, including at an endpoint.
  Otherwise, the result reports the final endpoint with the smaller absolute residual.
  A sign change across a discontinuity can converge to a point where the function has no
  zero. A root of even multiplicity may have no sign change.
- **Minima.** Brent's minimizer tries the vertex of a parabola through three samples
  and uses golden-section steps when interpolation is unsuitable. It evaluates the
  lower and upper bounds first, so a monotone function can return an endpoint exactly.
  Isolate a single minimum and choose a scale that preserves differences in function
  values. Ties on a flat region away from the minimum can discard the optimum.

Use finite bounds with `lowerBound < upperBound`. The default tolerance on position is
`1e-12 + 1e-12 * abs(X)`. The two terms use `AbsoluteTolerance` and `RelativeTolerance`
respectively. Each must be finite and non-negative, with at least one positive. Use an
absolute tolerance appropriate to the scale of the problem near zero.

The root search stops when the interval width meets the tolerance. The minimizer stops
when the distances from the best sample to both bounds meet it. A side with no interior
representable value needs no more work. Always check `Value` if a small function residual
matters. Near a smooth minimum, distinct positions can round to the same objective value,
so the final interval alone cannot certify the error in the estimate.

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
| `LineSearchFailed` | L-BFGS or L-BFGS-B exhausted its line search budget, including on the retry without saved pairs. Check the gradient and the objective's domain. |
| `Stagnation` | The solver cannot make further representable progress. |
| `NotStarted` | A default-initialized scalar result. |

On a budget limit the minimizer reports the best sample seen and the root solver reports
its best current endpoint. Vector solvers report the last accepted point on failure,
or the starting point if no step succeeded, after projection for L-BFGS-B.

## Validation

The .NET tests read [checked-in JSON](test/Axiotypic.Numerics.Tests/ReferenceValues).
Regenerate the values from the repository root with the locked Python environment.

```shell
cd numerics/test/Axiotypic.Numerics.Tests/ReferenceValues
uv run --locked lbfgs.py
uv run --locked lbfgsb.py
uv run --locked levenberg_marquardt.py
uv run --locked nist_nonlinear.py
uv run --locked optimization_models.py
uv run --locked scalar_minimization.py
uv run --locked root_finding.py
```

- SciPy's L-BFGS-B with no bounds supplies unconstrained solutions for chained Rosenbrock
  functions and least-squares designs, including rank deficiency. NumPy's `lstsq` independently
  checks the minimum-norm fits obtained from zero.
- L-BFGS-B tests compare bounded Rosenbrock and least-squares solutions with SciPy.
  For small linear problems, an independent NumPy calculation enumerates feasible faces
  of the box and solves for their free coordinates.
- Nonlinear least-squares tests compare both derivative modes with SciPy's
  `least_squares(method="lm")` using complex-step derivatives. NumPy's `lstsq`
  checks the linear cases, including designs with columns on different scales.
- Gaussian likelihood tests compare the fitted coefficients and log scale with NumPy least
  squares and SciPy's normal log density. Both root methods solve the scale score equation,
  while the scalar minimizer fits the same log scale directly. Logistic tests cover fits with
  and without a penalty, including separated responses. SciPy solves the score equations.
  Central differences check the gradients at the start and at the fitted point. A Poisson
  fit with a log link must reach SciPy's solution from a grid of distant starting points.
- The scalar minimization cases compare positions and values with SciPy's `minimize_scalar`, explicitly
  checking endpoints, and with independently calculated optima. Root tests compare both
  methods with SciPy's `brentq` and `bisect`, and polynomial zeros with NumPy's `roots`.

### NIST nonlinear regression

The [NIST StRD collection](https://www.itl.nist.gov/div898/strd/nls/nls_main.shtml) supplies
27 models, 2,176 observations and two starting vectors per model. The generator reads the
original files online, or from a local directory with `--nist-directory PATH`. The .NET tests
run offline. They check the analytic Jacobians by central differences and recover the published
parameter standard errors using the Jacobian pseudoinverse at each certified solution.
Nelson fits the logarithm of the response. For Rat43 the
[certified table](https://www.itl.nist.gov/div898/strd/nls/data/LINKS/v-ratkowsky3.shtml)
gives 11 residual degrees of freedom, consistent with 15 observations and four parameters.
The raw file lists nine.

| Solver and starting point | Check against the certified coefficients and residual sum of squares |
| --- | --- |
| Levenberg–Marquardt, analytic Jacobian, start 2 | All 27 models |
| Levenberg–Marquardt, numerical Jacobian, start 2 | All 27 models |
| Levenberg–Marquardt, analytic Jacobian, start 1 | 26 models, with a separate progress check for MGH10 |
| L-BFGS-B, start 2 | 17 positive-parameter models with bounds that contain the certified fit |

The Levenberg–Marquardt tests use tighter tolerances than the defaults and allow 3,000
accepted steps. On MGH10 the first starting vector is 100 times the second and the fit
reaches the iteration limit. The test requires at least a thousandfold reduction in
residual norm there and verifies the returned residuals at the reported point. A restart
from the second published vector recovers the certified fit.
Lanczos1 has a residual sum of squares near `1.43e-25`, so its comparison includes a small
absolute tolerance for rounding in the residuals.

The bounded tests express each parameter in units of its starting value, constrain it
to between 0.01 and 4 times that value and scale the loss by the initial sum of squares.
These are test constraints. NIST certifies the unconstrained fit.

See [timings, evaluation counts and allocations](benchmarks/Optimization-performance.md).
