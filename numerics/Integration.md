# Numerical integration

`Axiotypic.Numerics.Integration` is part of the `Axiotypic.Numerics` package. All methods use double precision. Choose a
method according to the data you have and whether you can evaluate the integrand at new points.

| Input | Method | Result |
| --- | --- | --- |
| Samples on a path, including repeated coordinates | `Integrate.Trapezoid` | Signed area under straight line segments |
| Smooth samples on a monotone grid | `Integrate.Simpson` | Signed area under local quadratic interpolants |
| Running totals | `Integrate.CumulativeTrapezoid`, `Integrate.CumulativeSimpson` | Allocated values, one per input sample, starting at zero |
| Running totals in caller storage | `Integrate.WriteCumulativeTrapezoid`, `Integrate.WriteCumulativeSimpson` | One written value per input sample, starting at zero |
| Function on a finite interval, equally spaced evaluations | `Integrate.Trapezoid`, `Integrate.Simpson` | Fine-grid integral and an error estimate from a coarser grid |
| Smooth function with a fixed evaluation budget | `Integrate.GaussLegendre` | Integral using the specified number of nodes |
| Smooth function with two orders for comparison | `Integrate.EstimateGaussLegendre` | Higher-order integral and the absolute difference between orders |
| Average of a smooth function over a normal distribution | `Integrate.GaussHermite`, `Integrate.EstimateGaussHermite` | Average using the specified number of nodes, and in the second method the absolute difference between orders |
| Function on a finite or infinite interval, with a target tolerance | `Integrate.GaussKronrod` | Adaptive integral, estimated absolute error, work counts and status |

## Sampled data

```csharp
using Axiotypic.Numerics.Integration;

double[] time = [0, 0.5, 2];
double[] readings = [0, 0.25, 4];
var linear = Integrate.Trapezoid(readings, time);  // 3.25
var quadratic = Integrate.Simpson(readings, time); // 8/3
Span<double> running = stackalloc double[3];
Integrate.WriteCumulativeSimpson(readings, time, running); // [0, 1/24, 8/3]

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

The `CumulativeTrapezoid` and `CumulativeSimpson` methods return an array. Their two-argument forms interpret the second
argument as coordinates, just like the allocating rules above. To write into caller storage, use
`WriteCumulativeTrapezoid` or `WriteCumulativeSimpson`. On a uniform grid, pass the destination second and optionally set
`dx` after it; the default spacing is 1. With explicit coordinates, pass them between the samples and destination.
Writers require a separate destination with at least as many elements as the input and leave any extra elements
untouched. A NaN propagates into areas that use it and into subsequent totals. A lone infinite sample makes the
trapezoid areas that use it infinite, or NaN if one has no width. The Simpson methods can give NaN for it at any width,
because they subtract samples.

The sampled rules use compensated summation. When a Simpson weight overflows, scaling loses a sample or the weighted
terms nearly cancel, the rule can recompute the area of the parabola with exact integer arithmetic. It uses the
original coordinates because two different widths can round to the same number. This can allocate memory. The rules
cannot estimate variation between the supplied points without additional assumptions.

## Fixed evaluation grids

```csharp
using Axiotypic.Numerics.Integration;

var trapezoids = Integrate.Trapezoid(Math.Sin, 0, Math.PI, intervals: 128);
var parabolas = Integrate.Simpson(Math.Sin, 0, Math.PI, intervals: 128);
var gauss = Integrate.GaussLegendre(Math.Sin, 0, Math.PI, order: 16);
var paired = Integrate.EstimateGaussLegendre(Math.Sin, 0, Math.PI, order: 16);
```

The first two calls evaluate both endpoints and each interior grid point once. Both default to 64 intervals.
The fine grid has n intervals and the coarse grid reuses every other sample. Equal bounds give zero without a call.
The result is a `QuadratureEstimate` with `Value`, `EstimatedAbsoluteError` and `Evaluations`. Fixed rules stop at the
first non-finite sample. If a sample, result or error estimate is non-finite, a `QuadratureEstimate` reports NaN for
both value and error and retains the call count.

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

### Averages over a normal distribution

`GaussHermite` gives the average of a function f(X), where X has a normal distribution. This is the integral of f times
the normal density over the whole real line. For example, ability has mean 0.5 and standard deviation 2 on the logit
scale, and you want the probability that a person drawn at random passes.

```csharp
using Axiotypic.Numerics.Integration;

var passes = Integrate.EstimateGaussHermite(x => 1 / (1 + Math.Exp(-x)), mean: 0.5, standardDeviation: 2, order: 40);
var probability = passes.Value;               // 0.575
var difference = passes.EstimatedAbsoluteError; // about 5e-6
```

The probability for a person of average ability is higher, at 0.622. In F#, pass the function as `Func<float, float>`:

```fsharp
open System
open Axiotypic.Numerics.Integration

let logistic = Func<float, float>(fun x -> 1.0 / (1.0 + exp (-x)))
let probability = Integrate.GaussHermite(logistic, mean = 0.5, standardDeviation = 2.0, order = 40)
```

An order n rule averages polynomials through degree 2n − 1 exactly in real arithmetic. The default order is 16, and
orders 1 through 256 are available. `EstimateGaussHermite` needs n ≥ 2 and also evaluates the rule of order floor(n/2).

- **Choose the order for the function.** The rule is accurate if a polynomial follows the function closely over a few
  standard deviations. It converges slowly for a function that changes over a small part of one, and does not suit steps
  or corners. Use `GaussKronrod` with [breakpoints](#breakpoints) for those.
- **Range.** A finite result lies between the smallest and largest samples. When all samples are tiny, the rule scales
  them before weighting so their contributions can add up even when each would round to zero. A non-finite node or
  sample gives NaN.
- **A standard deviation of zero** takes one call, at the mean.
- **Other conventions.** `GaussHermiteRule.Create(n)` exposes the `Nodes` and `Weights` for a standard normal. The
  weights add up to 1. For the integral of exp(−x²) f(x), which NumPy's `hermgauss` and SciPy's `roots_hermite` use,
  divide the nodes by √2 and multiply the weights by √π. SciPy's `roots_hermitenorm` has the same nodes, and weights
  that add up to √(2π).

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

Each subinterval uses a seven-point Gauss rule embedded in a 15-point Kronrod rule. Both use the same 15 function
evaluations. The local error estimate uses the rule difference, the integral of the absolute deviation from the mean and
a roundoff floor based on the integral of the absolute value. See the [QUADPACK 7/15
rule](https://www.netlib.org/quadpack/dqk15.f) for the error heuristic. Beside a point where the integrand grows [almost
as fast as 1/x](#endpoint-singularities), this estimate is too small, so the solver raises it. The solver bisects the
subinterval with the largest estimated error and replaces its contribution with those of its two children. A split costs
30 calls. Before it returns, it adds up the remaining subintervals again, so no rounding error from a replaced one is
left.

A first estimate can meet the absolute tolerance because its nodes barely touch a peak. Both rules are then near zero,
and so is their difference. The solver tries a split if the rules differ by at least a 200th of the absolute deviation
and that deviation exceeds the roundoff floor. On the whole real line, it checks each tail separately.
[QUADPACK](https://www.netlib.org/quadpack/dqagse.f) has the same check, but adds the two tails together first.

A semi-infinite interval uses `x = a ± t/(1-t)` for 0 < t < 1, with Jacobian `1/(1-t)²`. At the first split, the half
nearest infinity switches to `s = 1-t`, with `x = a ± (1-s)/s` and absolute Jacobian `1/s²`. This keeps the nodes
distinct during deep refinement of slowly decaying tails. The whole real line uses two independent tails, from zero or
from the outermost [breakpoints](#breakpoints). Integrands must be integrable on each tail. This routine does not
compute a Cauchy principal value.

| `IntegrationOptions` | Default | Meaning |
| --- | ---: | --- |
| `AbsoluteTolerance` | 1e-10 | Error target in the units of the integral |
| `RelativeTolerance` | 1e-10 | Error target as a fraction of the absolute integral |
| `Breakpoints` | Empty | Points where the solver splits the range before it samples |
| `MaxIntervals` | 1,024 | Maximum active subintervals |
| `MaxEvaluations` | 100,000 | Maximum callback count |

The solver accepts a total estimated error at most `max(AbsoluteTolerance, RelativeTolerance * abs(Value))`. Keep at
least one tolerance positive. Use an absolute tolerance when the integral may be near zero. For a density, or another
integrand that is never negative, set `AbsoluteTolerance` to 0, so that a small first estimate cannot meet it. Without
an absolute tolerance, an integral that is zero because its parts cancel does not converge, and usually stops with
`RoundoffLimit`.

An absolute tolerance can hide a slow tail that starts far from zero, because the first nodes reach only about 230 past
its start. At the default tolerances, the integral of x⁻² from 10⁷ to infinity returns about 1.4e-11 with the status
`Converged`, but the true value is 1e-7. Set `AbsoluteTolerance` to 0, or substitute `x = a * u`, where a is the start
of the tail.

The first estimate takes 15 calls for each interval, so 15 for a finite range, or 30 for the two tails of the whole
line. With n breakpoints in use, it takes 15(n + 1). Each split takes 30 calls and adds one subinterval. If a half is
too narrow to sample, the split fails without a call. Starting with one interval, the default `MaxIntervals` allows
1,023 splits (30,705 calls in total) without [extrapolation](#endpoint-singularities). Extrapolation replaces several
subintervals with one and frees space for more splits. To limit the calls, set `MaxEvaluations`.

| `IntegrationStatus` | Interpretation |
| --- | --- |
| `Converged` | The solver accepted the estimate, and its error met the tolerance. |
| `IntervalLimit`, `EvaluationLimit` | The next complete step would exceed the budget. The error can still be within the tolerance. |
| `RoundoffLimit` | An interval was too narrow to sample, including after mapping an infinite tail. Or the error in the parts that are too narrow to split was over the tolerance, even after any extrapolation, or repeated refinements stalled near the roundoff floor. |
| `NonFiniteValue` | The integrand or a quadrature calculation produced a non-finite value. |
| `NotStarted` | A default-initialized result. |

Check `Converged` before using the result. If a work limit prevents a required first split, the status is
`IntervalLimit` or `EvaluationLimit`, even when the error is within the tolerance.

On a work or precision limit, inspect the last complete estimate and its `Subintervals` count. If the first complete
estimate was impossible, or a non-finite sample ended the search, the adaptive result has NaN for the value and error.

All function rules take deterministic callbacks. Exceptions propagate. Reversing the integration limits reverses the
sign. Equal finite limits return zero without calling the function. Only the adaptive rule accepts infinite limits.

**Error estimates are heuristic.** Both rules can miss a narrow peak, especially on a very wide interval. Give known
discontinuities, peaks and interior singularities as [breakpoints](#breakpoints). Check difficult results at a second
tolerance or against a different method.

**Very small integrals.** Doubles below about 2 × 10⁻³⁰⁸ lose precision, and the smallest is about 5 × 10⁻³²⁴. The
estimated error includes this loss, so an integral that small can stop with `RoundoffLimit` if the absolute tolerance is
also tiny or 0. Multiply the integrand by a large constant, and divide the result by it. If the integrand itself is too
small or too large for a double, [work with its logarithm](#integrands-outside-the-range-of-doubles).

### Endpoint singularities

The adaptive rule samples only the interior, so the integrand can be infinite at a limit or a
[breakpoint](#breakpoints). The solver splits the interval beside that point again and again. Doubles are closest
together near zero, so it can go further there than near any other point. Elsewhere, it soon reaches an interval that is
too narrow to split.

If the error there is still over the tolerance, the solver extrapolates. The intervals beside the point halve in width
each time, and their integrals shrink in a regular way if the integrand grows like a power or a logarithm of the
distance. [Wynn's epsilon algorithm](https://doi.org/10.2307/2002183) predicts the sum of the integrals that are missing.
The solver checks the prediction against each interval that it did not use. If one disagrees, or the estimated error is
still over the tolerance, the status is `RoundoffLimit`.

Near zero and toward infinity, something else can stop the solver first. It can reach a work limit, or a distance where
x or the integrand passes the largest double. If at least 200 splits in a row went toward the same point, it then
extrapolates too. It uses the result only if the estimated error there is within the tolerance. If the integrand returns
NaN, the solver stops with `NonFiniteValue`.

```csharp
// 1/√(x − 1) on [1, 2].
var root = Integrate.GaussKronrod(x => 1 / Math.Sqrt(x - 1), 1, 2); // 2

// 1/√|x − 0.3| on [0, 1].
var middle = Integrate.GaussKronrod(x => 1 / Math.Sqrt(Math.Abs(x - 0.3)), 0, 1,
    new IntegrationOptions { Breakpoints = new double[] { 0.3 } }); // 2(√0.3 + √0.7)
```

SciPy's `quad` extrapolates as soon as a few estimates agree, so it needs fewer calls. That can go wrong if the integrand
changes its shape closer to the point. For 1/√(x + 10⁻⁸) on [0, 1], with both tolerances at 1e-10, `quad` in SciPy 1.18.1
gives an error of 2 × 10⁻⁴, estimates it as less than 10⁻¹¹ and reports success. This solver keeps splitting, and its
error is within the tolerance.

Extrapolation has three limits.

- **It assumes that the trend goes on.** The solver cannot check this within about 100 doubles of the point. Near 1, that
  is a distance of about 2 × 10⁻¹⁴. For 1/√(x − 1 + 10⁻¹⁵) on [1, 2], it returns `Converged` with an error of 6 × 10⁻⁸.
- **It cannot see past its last split.** On [0, 1], the default limits let it split down to about 10⁻³⁰⁸ from zero. A lower
  limit stops it further away. For (x + 10⁻¹²⁰)⁻⁰·⁹⁹ with `MaxIntervals` at 300, it stops near 10⁻⁹⁰, and returns
  `Converged` with an error of 6.3. At the default limits, the error is within the tolerance.
- **It needs enough splits.** If the range is short compared with the size of the limit, few fit. At the default
  tolerances, the solver converges for (x − c)ᵖ on [c, c + 1] with p down to −0.99 if c is 1, −0.91 if c is 1,000 and
  −0.70 if c is 10,000.

In the second case, raise the limits. In the other two, move the singularity to zero with a change of variable, and
write the integrand in the new variable. Do not calculate x − 1 from x, because that brings the rounding back.

```csharp
// 1/√(x − 1 + 10⁻¹⁵) on [1, 2], with u = x − 1.
var shifted = Integrate.GaussKronrod(u => 1 / Math.Sqrt(u + 1e-15), 0, 1); // 2 − 6.3e-8
```

**Integrands that grow almost as fast as 1/x.** Most of the integral of x⁻⁰·⁹⁹ on [0, 1] lies closer to zero than the
nearest node, so the two rules can both be wrong by far more than they differ. The solver therefore also looks at how
fast the changes shrink from one split to the next. If those still to come are likely to add up to more than the
estimated error, it raises the estimate. Each split removes only a small part of the error, so these integrals take many
calls. At the default tolerances, xᵖ on [0, 1] converges without extrapolation for p down to about −0.967, and with it
for p down to about −0.999. Each of these limits takes about 30,000 calls. Closer to −1, the status is `NonFiniteValue`,
because the integrand passes the largest double and the prediction is not accurate enough. The substitution x = tⁿ
removes the singularity and takes far fewer calls.

```csharp
// x^-0.99 cos(x) on [0, 1] takes 30,705 calls.
var slow = Integrate.GaussKronrod(x => Math.Pow(x, -0.99) * Math.Cos(x), 0, 1); // 99.7614

// With x = t^100 and dx = 100 t^99 dt, it takes 165.
var fast = Integrate.GaussKronrod(t => 100 * Math.Cos(Math.Pow(t, 100)), 0, 1); // 99.7614
```

With or without extrapolation, the solver can miss a very small term that makes the integral infinite. For 1/√x + 10⁻¹⁴/x
on [0, 1], it returns 2 with the status `Converged`.

### Breakpoints

If you know where a peak, a jump or a singularity lies, put a breakpoint there. The solver splits the range at each
breakpoint before it samples, and checks each part separately. The tails of an infinite range start at the outermost
breakpoints. SciPy's [`quad`](https://docs.scipy.org/doc/scipy/reference/generated/scipy.integrate.quad.html) has the
same option, `points`, but only between finite limits.

```csharp
// A normal density with mean 1000 and standard deviation 1. Without the breakpoint, the result is 0.
Func<double, double> density = x => Math.Exp(-0.5 * (x - 1000) * (x - 1000)) / Math.Sqrt(2 * Math.PI);
var atPeak = new IntegrationOptions { Breakpoints = new double[] { 1000 } };
var mass = Integrate.GaussKronrod(density, double.NegativeInfinity, double.PositiveInfinity, atPeak); // 1
```

```fsharp
let density =
    Func<float, float>(fun x -> exp (-0.5 * (x - 1000.0) ** 2.0) / sqrt (2.0 * Math.PI))

let atPeak = IntegrationOptions(Breakpoints = ReadOnlyMemory [| 1000.0 |])
let mass = Integrate.GaussKronrod(density, -infinity, infinity, atPeak) // 1
```

- **Order and range.** The order does not matter. The solver ignores repeats and points that are not strictly between the
  limits, so one set of options can serve several ranges. If two points, or a point and a limit, are too close for the
  rule to fit between them, it leaves out a point. A NaN throws `ArgumentOutOfRangeException`.
- **Samples.** The solver never samples at a breakpoint that it uses. On the whole line, breakpoints replace the usual
  split at zero. If the integrand is infinite at zero, include 0 as a breakpoint.
- **Work limits.** Each part of the range is a subinterval. It counts toward `MaxIntervals`, and takes 15 calls in the
  first estimate. If the limits leave no room for that estimate, the solver does not call the integrand, and the value
  is NaN.
- **Very large breakpoints.** A tail cannot start more than about 7 × 10¹³ from zero, because its first nodes round to its
  start. The status is then `RoundoffLimit`, and the value is NaN.

**Peaks far from zero.** Without a breakpoint, the first nodes on an infinite range lie mostly near zero, or near the
finite limit. If every one of them misses the peak, the result is 0 with the status `Converged`, whatever the tolerance.
If they barely touch it, one split may not be enough. At the default tolerances, the solver finds a normal density with
mean 35 and standard deviation 1. With mean 36, it returns about 1e-11 with the status `Converged`. If there are several
peaks, put a breakpoint at each one, and check the gaps between them as below.

**Narrow peaks.** A breakpoint at the center of a peak is not always enough, because the nearest first nodes can still
miss it. On a tail, they are about 0.004 from the breakpoint. On a finite interval, they are about 0.004 times its width
from each end. If the peak is much narrower than that on either side, add a breakpoint on that side, far enough out to
enclose the whole peak. For a normal density, ten standard deviations from the mean is enough. Any part of the peak
outside these points can be missed.

```csharp
// The same mean, with standard deviation 1e-4. With a breakpoint at 1000 alone, the result is 0.
Func<double, double> narrow = x => Math.Exp(-0.5e8 * (x - 1000) * (x - 1000)) / (1e-4 * Math.Sqrt(2 * Math.PI));
var aroundPeak = new IntegrationOptions { Breakpoints = new double[] { 999.999, 1000, 1000.001 } };
var narrowMass = Integrate.GaussKronrod(narrow, double.NegativeInfinity, double.PositiveInfinity, aroundPeak); // 1
```

The same applies to the gap between two peaks. Take an equal mixture of two normal densities with standard deviation 1
and means 0 and 4000. With breakpoints at the means alone, the first nodes between them are 17 standard deviations from
each. The solver finds only the outer half of each peak, and returns 0.5 with the status `Converged`. Points on the
inner side of each peak correct this.

```csharp
Func<double, double> mixture = x =>
    0.5 * (Math.Exp(-0.5 * x * x) + Math.Exp(-0.5 * (x - 4000) * (x - 4000))) / Math.Sqrt(2 * Math.PI);
var besideGap = new IntegrationOptions { Breakpoints = new double[] { 0, 10, 3990, 4000 } };
var both = Integrate.GaussKronrod(mixture, double.NegativeInfinity, double.PositiveInfinity, besideGap); // 1
```

### Integrands outside the range of doubles

A likelihood multiplies one probability for each observation, so with many observations it can be smaller than any double.
`Math.Exp` then returns 0 everywhere. The solver returns 0 with the status `Converged`, because the values it receives
really are 0. A very large integrand has the opposite problem, and stops the solver with `NonFiniteValue`.

If you can calculate the logarithm of the integrand, shift it before you take the exponential:

1. Find the largest value of the logarithm, and call it m.
2. Integrate exp(logarithm − m). Its largest value is 1.
3. Take the logarithm of the result, and add m.

This gives the logarithm of the integral. For 600 successes in 2,000 trials, take the integral of p⁶⁰⁰(1 − p)¹⁴⁰⁰ over
every probability p from 0 to 1.

```csharp
Func<double, double> log = p => 600 * Math.Log(p) + 1400 * Math.Log(1 - p);
var underflow = Integrate.GaussKronrod(p => Math.Exp(log(p)), 0, 1); // 0, Converged

var peak = 600.0 / 2000;
var largest = log(peak);
var width = Math.Sqrt(peak * (1 - peak) / 2000);
var around = new[] { peak - 30 * width, peak, peak + 30 * width };
var relative = new IntegrationOptions { AbsoluteTolerance = 0, Breakpoints = around };
var scaled = Integrate.GaussKronrod(p => Math.Exp(log(p) - largest), 0, 1, relative);
var logIntegral = largest + Math.Log(scaled.Value); // -1225.390783809509
```

```fsharp
let log' p = 600.0 * log p + 1400.0 * log (1.0 - p)
let peak = 600.0 / 2000.0
let largest = log' peak
let width = sqrt (peak * (1.0 - peak) / 2000.0)
let around = ReadOnlyMemory [| peak - 30.0 * width; peak; peak + 30.0 * width |]
let relative = IntegrationOptions(AbsoluteTolerance = 0.0, Breakpoints = around)
let scaled = Integrate.GaussKronrod((fun p -> exp (log' p - largest)), 0.0, 1.0, relative)
let logIntegral = largest + log scaled.Value // -1225.390783809509
```

- **Enclose the peak.** The more observations there are, the narrower the peak, and the solver can miss
  [a side of it](#breakpoints) without a warning. For 6 million successes in 20 million trials, a breakpoint at the peak
  alone gives half the integral, with the status `Converged`. Put a point on each side too, 30 widths away. The width is
  1/√(−c), where c is the second derivative of the logarithm at the peak. If there are several peaks, do this for each.
- **Skewed peaks.** Ten widths is enough for a normal density, but not for every likelihood. For 3 successes in 2 million
  trials, it leaves out about 2 millionths of the integral.
- **The shift does not have to be exact.** Here, a value of m up to 700 above or below the largest logarithm gives the
  same result. If you cannot work out where the peak is, minimize the negative logarithm with a
  [scalar search](Optimization.md#scalar-searches). Give it bounds where the logarithm is finite, so not 0 and 1 here.
- **Tolerance.** Set `AbsoluteTolerance` to 0, because the size of the shifted integral depends on m. A small relative
  error in the integral is an absolute error of about the same size in its logarithm.
- **Sign.** The integrand must not be negative, because a negative number has no real logarithm. Where the integrand is
  0, return negative infinity for the logarithm.

### Several integrals that share a function

The total, mean and variance of a distribution need three integrals of the same density. If that density is slow to
calculate, keep each value, so that the later integrals can use it again. This example continues the one above.

```csharp
var known = new Dictionary<double, double>();
double Density(double p) => known.TryGetValue(p, out var value) ? value : known[p] = Math.Exp(log(p) - largest);

var total = Integrate.GaussKronrod(Density, 0, 1, relative).Value;
var mean = Integrate.GaussKronrod(p => p * Density(p), 0, 1, relative).Value / total; // 0.3001998002
var variance = Integrate.GaussKronrod(p => (p - mean) * (p - mean) * Density(p), 0, 1, relative).Value / total;
var standardDeviation = Math.Sqrt(variance); // 0.0102412214
```

```fsharp
open System.Collections.Generic

let known = Dictionary<float, float>()
let density p =
    match known.TryGetValue p with
    | true, value -> value
    | _ ->
        let value = exp (log' p - largest)
        known[p] <- value
        value
let integral (f: float -> float) = Integrate.GaussKronrod(f, 0.0, 1.0, relative).Value
let total = integral density
let mean = integral (fun p -> p * density p) / total
let standardDeviation = sqrt (integral (fun p -> (p - mean) ** 2.0 * density p) / total)
```

The three searches evaluate their functions 1,125 times in total, but calculate the density only 375 times.

- **Use the same limits and breakpoints for every integral.** Each search then starts from the same points and halves
  the same intervals. The integrals share fewer points if they need detail in different places.
- **Use this for slow functions only.** For a few arithmetic operations, looking up a value can take longer than
  calculating it.
- **Do not share the dictionary between threads.** `Dictionary` does not support changes from several threads at once.

## Validation

The .NET tests run offline. From the repository root, regenerate the SciPy and NumPy fixtures and independently derive
the embedded rule at 70 decimal digits with the locked Python environment.

```shell
cd numerics/test/Axiotypic.Numerics.Tests/ReferenceValues
uv run --locked integration.py
uv run --locked integration.py --print-rule
```

The reference calculations cover sampled and cumulative rules, Legendre and Hermite nodes and weights, fixed Gaussian
quadrature and adaptive integrals. The Hermite values come from mpmath with 40 digits. Analytical tests check polynomial
exactness, error estimates, reversed intervals, infinite tails, breakpoints, singular limits, integrals that diverge and
evaluation counts. See [integration benchmarks](benchmarks/Integration-performance.md) for timings and managed
allocations.
