# Numerical integration

`Axiotypic.Numerics.Integration` is part of the `Axiotypic.Numerics` package. All methods use double precision. Choose a
method according to the data you have and whether you can evaluate the integrand at new points.

| Input | Method | Result |
| --- | --- | --- |
| Samples on a path, including repeated coordinates | `Integrate.Trapezoid` | Signed area under straight line segments |
| Smooth samples on a monotone grid | `Integrate.Simpson` | Signed area under local quadratic interpolants |
| Running totals | `Integrate.CumulativeTrapezoid`, `Integrate.CumulativeSimpson` | One value per input sample, starting at zero |
| Function on a finite interval, equally spaced evaluations | `Integrate.Trapezoid`, `Integrate.Simpson` | Fine-grid integral and an error estimate from a coarser grid |
| Smooth function with a fixed evaluation budget | `Integrate.GaussLegendre` | Integral using the specified number of nodes |
| Smooth function with two orders for comparison | `Integrate.EstimateGaussLegendre` | Higher-order integral and the absolute difference between orders |
| Function on a finite or infinite interval, with a target tolerance | `Integrate.GaussKronrod` | Adaptive integral, estimated absolute error, work counts and status |

## Sampled data

```csharp
using Axiotypic.Numerics.Integration;

double[] time = [0, 0.5, 2];
double[] readings = [0, 0.25, 4];
var linear = Integrate.Trapezoid(readings, time);  // 3.25
var quadratic = Integrate.Simpson(readings, time); // 8/3
Span<double> running = stackalloc double[3];
Integrate.CumulativeSimpson(readings, time, running); // [0, 1/24, 8/3]

double[] squares = [0, 1, 4, 9, 16];
var area = Integrate.Simpson(squares, dx: 1); // 64/3
```

Pass the observations first, as in NumPy and SciPy. For a series, pass `series.AsReadOnlySpan()`. Supply at least one
sample. One sample gives zero area and two samples give a trapezoid. Supply either a finite spacing `dx` (default 1)
or one finite coordinate per sample. The routines never sort the coordinates. Decreasing coordinates give signed
areas in the direction of traversal.

- **Trapezoids** allow the path to double back. A vertical segment adds zero area.
- **Simpson** needs nonzero spacing or strictly monotone coordinates. Each pair of intervals uses one quadratic through
  the three samples. On a uniform grid with an even number of intervals this also integrates cubics exactly in real
  arithmetic. If one interval remains, the last three samples determine its quadratic.
- **Cumulative Simpson** uses the same parabolas. At the middle of a pair the area
  uses the next observation too. Repeatedly calling `Simpson` on prefixes can give
  different intermediate values. This matches the
  [SciPy cumulative convention](https://docs.scipy.org/doc/scipy/reference/generated/scipy.integrate.cumulative_simpson.html)
  with `initial=0` on increasing grids.

Cumulative methods can return an array or write into a separate destination span with at least as many elements as the
input. They leave any extra elements untouched. A NaN propagates into areas that use it and into subsequent totals. A
lone infinite sample makes the trapezoid areas that use it infinite, or NaN if one has no width. The Simpson methods can
give NaN for it at any width, because they subtract samples. The sampled rules use compensated summation. If a Simpson
weight overflows on an irregular grid, the calculation can allocate integer storage to recover a finite area. The rules
cannot estimate variation between the supplied points without additional assumptions.

## Fixed evaluation grids

```csharp
using Axiotypic.Numerics.Integration;

var trapezoids = Integrate.Trapezoid(Math.Sin, 0, Math.PI, intervals: 128);
var parabolas = Integrate.Simpson(Math.Sin, 0, Math.PI, intervals: 128);
var gauss = Integrate.GaussLegendre(Math.Sin, 0, Math.PI, order: 16);
var paired = Integrate.EstimateGaussLegendre(Math.Sin, 0, Math.PI, order: 16);
```

The first two calls evaluate both endpoints and all interior grid points exactly once. Both default to 64 intervals.
The fine grid has n intervals and the coarse grid reuses every other sample. The result is a `QuadratureEstimate` with
`Value`, `EstimatedAbsoluteError` and `Evaluations`. If a sample, the result or its error estimate is non-finite, the
fixed rules that return a `QuadratureEstimate` report NaN for both value and error and retain the call count.

| Rule | Allowed n | Estimated absolute error |
| --- | --- | --- |
| Trapezoid | Positive multiple of 2 | Absolute change between grids divided by 3 |
| Simpson | Positive multiple of 4 | Absolute change between grids divided by 15 |

These Richardson estimates assume the leading error term is proportional to the spacing raised to power two or four
respectively. They work best when the integrand is smooth and the spacing already resolves the important features.

An order n Gauss–Legendre rule integrates polynomials through degree 2n − 1 exactly in real arithmetic.
`GaussLegendreRule.Create(n)` exposes the symmetric `Nodes` and positive `Weights` on [−1, 1] as read-only spans. Rules
are cached by order, from 1 through 256. `GaussLegendre` maps them onto the requested interval. On very narrow intervals
a node can round to an endpoint. The default order is 16. `EstimateGaussLegendre` requires n ≥ 2 and also evaluates the
rule of order floor(n/2), so the example uses 24 calls.

## Adaptive integration

```csharp
using Axiotypic.Numerics.Integration;

var options = new IntegrationOptions { AbsoluteTolerance = 1e-12, RelativeTolerance = 1e-12 };
var result = Integrate.GaussKronrod(x => Math.Exp(-x * x),
    double.NegativeInfinity, double.PositiveInfinity, options);
if (!result.Converged)
{
    throw new InvalidOperationException($"Stopped after {result.Evaluations} calls with {result.Status}.");
}

var integral = result.Value; // sqrt(pi)
var error = result.EstimatedAbsoluteError;
```

The same API works from F#.

```fsharp
open System
open Axiotypic.Numerics.Integration

let density = Func<float, float>(fun x -> exp (-x))
let result = Integrate.GaussKronrod(density, 0.0, infinity)
if not result.Converged then failwithf "Integration stopped with %A" result.Status
```

Each subinterval uses a seven-point Gauss rule embedded in a 15-point Kronrod rule. Both use the same
15 function evaluations. The local error estimate uses the rule difference, the integral of the absolute
deviation from the mean and a roundoff floor based on the integral of the absolute value. See the
[QUADPACK 7/15 rule](https://www.netlib.org/quadpack/dqk15.f) for the error heuristic. The solver bisects the
subinterval with the largest estimated error and replaces its contribution with those of its two children.
A split costs 30 calls. Before it returns, it adds up the remaining subintervals again, so no rounding error
from a replaced one is left.

The first estimate can meet the absolute tolerance only because its nodes barely touch a peak. Both rules are then near
zero, and so is their difference. If they differ by at least a 200th of the absolute deviation, the solver tries a split
before it accepts the estimate. On the whole real line, it checks each tail separately.
[QUADPACK](https://www.netlib.org/quadpack/dqagse.f) has the same check, but adds the two tails together first.

A semi-infinite interval uses `x = a ± t/(1-t)` for 0 < t < 1, with Jacobian `1/(1-t)²`. At the first split, the half
nearest infinity switches to `s = 1-t`, with `x = a ± (1-s)/s` and absolute Jacobian `1/s²`. This keeps the nodes
distinct during deep refinement of slowly decaying tails. The whole real line uses two independent tails from zero.
Integrands must be integrable on each tail. This routine does not compute a Cauchy principal value.

| `IntegrationOptions` | Default | Meaning |
| --- | ---: | --- |
| `AbsoluteTolerance` | 1e-10 | Error target in the units of the integral |
| `RelativeTolerance` | 1e-10 | Error target as a fraction of the absolute integral |
| `MaxIntervals` | 1,024 | Maximum active subintervals |
| `MaxEvaluations` | 100,000 | Maximum callback count |

The solver accepts a total estimated error at most `max(AbsoluteTolerance, RelativeTolerance * abs(Value))`. Keep at
least one tolerance positive. Use an absolute tolerance when the integral may be near zero. For a density, or another
integrand that is never negative, set `AbsoluteTolerance` to 0, so that a small first estimate cannot meet it. Without
an absolute tolerance, an integral that is zero because its parts cancel does not converge, and usually stops with
`RoundoffLimit`.

The first estimate takes 15 calls for one interval, or 30 for the two tails of the whole line. The default
`MaxIntervals` allows at most 1,023 splits of one interval, or 1,022 of two tails, at up to 30 calls each. The solver
therefore stops by 30,705 calls, before the default `MaxEvaluations`. To limit the calls, set `MaxEvaluations` below
that. Do not work out the calls from `Subintervals`. If only the left half of a range is wide enough to sample, the
split fails after 15 calls and adds no subinterval.

| `IntegrationStatus` | Interpretation |
| --- | --- |
| `Converged` | The solver accepted the estimate, and its error met the tolerance. |
| `IntervalLimit`, `EvaluationLimit` | The next complete step would exceed the budget. The error can still be within the tolerance. |
| `RoundoffLimit` | A node reached an endpoint, including after mapping an infinite tail, or repeated refinements stalled near the roundoff floor. |
| `NonFiniteValue` | The integrand or a quadrature calculation produced a non-finite value. |
| `NotStarted` | A default-initialized result. |

Use `Converged` to decide whether to retry, not the estimated error alone. If the two rules disagree on a first estimate
and a work limit leaves no room to split it, the status is `IntervalLimit` or `EvaluationLimit`, even when the error is
within the tolerance.

On a work or precision limit, inspect the last complete estimate and its `Subintervals` count. If the first complete
estimate was impossible, or a sample was non-finite, the adaptive result has NaN for the value and error.

All function rules take deterministic callbacks. Exceptions propagate. Reversing the integration limits reverses the
sign. Equal finite limits return zero without calling the function. Only the adaptive rule accepts infinite limits.

**Error estimates are heuristic.** Both rules can miss a narrow peak, especially on a very wide interval. Split the
integral at known discontinuities, peaks and interior singularities. Check difficult results at a second tolerance or
against a different method.

**Peaks far from zero.** The first nodes on an infinite range lie mostly near zero, or near the finite limit. If every
one of them misses the peak, the result is 0 with the status `Converged`, whatever the tolerance. If they barely touch
it, one split may not be enough. At the default tolerances, the solver finds a normal density with mean 35 and standard
deviation 1. With mean 36, it returns about 1e-11 with the status `Converged`. Split at the peak, which puts nodes on
both sides of it.

```csharp
// A normal density with mean 1000 and standard deviation 1. In one call, the result is 0.
Func<double, double> density = x => Math.Exp(-0.5 * (x - 1000) * (x - 1000)) / Math.Sqrt(2 * Math.PI);
var below = Integrate.GaussKronrod(density, double.NegativeInfinity, 1000); // 0.5
var above = Integrate.GaussKronrod(density, 1000, double.PositiveInfinity); // 0.5
```

The nearest first node is about 0.004 from the split, whatever the width of the peak. If the peak is much narrower than
that, the nodes miss it again, and the result is still 0. In that case, integrate over z = (x − peak) / width, and
multiply the result by the width.

**Endpoint singularities.** The adaptive rule samples only the interior, so the integrand can be infinite at a limit.
Doubles are closest together near zero, so the solver can refine further there than near any other limit. At the default
tolerances it converges for 1/√x on [0, 1], but stops with `RoundoffLimit` for 1/√(x − 1) on [1, 2]. Move the
singularity to zero with a change of variable, and write the integrand in the new variable. Do not calculate x − 1 from
x, because that brings the rounding back.

```csharp
// 1/√(x − 1) on [1, 2], with u = x − 1.
var root = Integrate.GaussKronrod(u => 1 / Math.Sqrt(u), 0, 1); // 2
```

## Validation

The .NET tests run offline. From the repository root, regenerate the SciPy and NumPy fixtures and independently derive
the embedded rule at 70 decimal digits with the locked Python environment.

```shell
cd numerics/test/Axiotypic.Numerics.Tests/ReferenceValues
uv run --locked integration.py
uv run --locked integration.py --print-rule
```

The reference calculations cover sampled and cumulative rules, Legendre nodes and weights, fixed Gaussian
quadrature and adaptive integrals. Analytical tests check polynomial exactness, error estimates, reversed intervals,
infinite tails and evaluation counts. See [integration benchmarks](benchmarks/Integration-performance.md) for
timings and managed allocations.
