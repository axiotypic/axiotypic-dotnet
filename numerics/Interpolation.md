# Interpolation and smoothing

All methods use double precision. Arrays and spans work directly. For a series, pass `series.AsReadOnlySpan()`. A fitted
curve copies its samples, so queries can run concurrently and subsequent edits to a series leave the curve unchanged.

## Interpolate a sample

```csharp
using Axiotypic.Numerics;

double[] x = [0, 1, 3, 4, 6];
double[] y = [1, 2, 5, 5, 7];

var line = Interpolation.Linear(x, y);
double midpoint = line.Evaluate(2); // 3.5

var spline = Interpolation.CubicSpline(x, y);
var natural = Interpolation.CubicSpline(x, y, SplineBoundaryCondition.Natural);
var pchip = Interpolation.Pchip(x, y);
double[] queries = [3.5, 0, 2, 7];
double[] output = new double[queries.Length];
pchip.Evaluate(queries, output, Extrapolation.Clamp);
// output[0] is 5 on the plateau. output[3] is 7 at the clamped right endpoint.
```

Supply at least two pairs of finite values. Knots (`x`) must increase strictly. The curve returns the supplied value at
every knot. With two pairs, every method gives the same line, except a step curve and a curve with chosen slopes. Use
`curve.Evaluate(queries)` to allocate a result array.

| Factory | Behavior between knots |
| --- | --- |
| `Step` | Each value holds until the next knot, where the curve jumps. |
| `Linear` | Straight segments with possible corners at the knots. |
| `CubicSpline` | Continuous first and second derivatives. The curve may overshoot the sample values. |
| `Pchip` | Continuous first derivative. Each interval is monotone and a plateau stays flat. |
| `Akima` | Continuous first derivative. One unusual sample bends few intervals. The curve may overshoot the sample values. |
| `CubicHermite` | Continuous first derivative, equal to the slope that you give for each knot. |

The default spline uses the same **not-a-knot** boundary condition as SciPy. The first two intervals share a cubic, as
do the final two. Three knots give a quadratic. Choose `SplineBoundaryCondition.Natural` for zero second derivatives
at both ends, or `SplineBoundaryCondition.Periodic` for [a curve that repeats](#repeating-curves). The spline solves a
tridiagonal system. PCHIP uses weighted harmonic means of adjacent secants, with zero slopes on plateaus and at turns.

If you know the slope at each end, pass both. If you know it at every knot, use `CubicHermite`.

```csharp
double[] seconds = [0, 1, 2, 3];
double[] meters = [0, 2, 7, 9];
// A movement that starts and stops at rest.
var movement = Interpolation.CubicSpline(seconds, meters, startSlope: 0, endSlope: 0);
double halfway = movement.Evaluate(1.5); // 4.5
// A movement with a measured speed at each time.
var measured = Interpolation.CubicHermite(seconds, meters, [0, 4, 4, 0]);
```

[Akima's method](https://doi.org/10.1145/321607.321609) sets the slope at a knot from the two samples on each side. A
change to one sample alters at most three intervals on each side of it, while it alters a whole cubic spline. Suppose
that all samples are zero except one well away from either end. The spline swings above and below zero along its whole
length. The Akima curve bends only in the two intervals beside that sample.

The same API works from F#.

```fsharp
open Axiotypic.Numerics

let x = [| 0.0; 1.0; 3.0; 4.0; 6.0 |]
let y = [| 1.0; 2.0; 5.0; 5.0; 7.0 |]
let curve = Interpolation.Pchip(x, y)
let plateau = curve.Evaluate 3.5 // 5
let slope = curve.Derivative 3.5 // 0
let held = curve.Evaluate([| 0.0; 7.0 |], Extrapolation.Clamp) // [| 1.0; 7.0 |]
let movement = Interpolation.CubicSpline(x, y, 0.0, 0.0) // a slope of zero at both ends
```

### Outside the samples

`curve.Start` and `curve.End` are the first and last knots. Choose what happens beyond them.

| Extrapolation | Result outside the samples |
| --- | --- |
| `None`, the default | NaN |
| `Clamp` | The value at the nearest endpoint |
| `Tangent` | A straight line with the slope at the nearest endpoint |
| `Extend` | The nearest polynomial, continued |
| `Periodic` | The curve, repeated |

SciPy's `CubicSpline` and `PchipInterpolator` continue the polynomial by default. Pass `Extrapolation.Extend` to match
them. A continued cubic can grow rapidly. For the samples (0, 0), (1, 1), (2, 0) and (3, 2), a natural spline at 13
gives −902 with `Extend` and 31.3 with `Tangent`. R continues natural splines as `Tangent` does. For a finite query, a
step curve holds its first or last value with `Clamp`, `Tangent` and `Extend`.

PCHIP's bounds apply inside the sample interval. NaN queries always return NaN. Infinite queries return the endpoint
value with `Clamp`, and otherwise NaN.

### Repeating curves

Some measurements repeat, such as those by time of day or by angle. Give the start of the next period as the last knot,
with the same value as the first.

```csharp
double[] hours = [0, 6, 12, 18, 24];
double[] celsius = [11, 9, 17, 16, 11]; // midnight comes first and last
var day = Interpolation.CubicSpline(hours, celsius, SplineBoundaryCondition.Periodic);
double nextMorning = day.Evaluate(30, Extrapolation.Periodic);   // 9, as at 6
double lastEvening = day.Evaluate(-6, Extrapolation.Periodic);   // 16, as at 18
double weekly = day.Integral(0, 168, Extrapolation.Periodic) / 168; // the mean temperature
```

`SplineBoundaryCondition.Periodic` makes the slope and curvature the same at both ends, so the curve repeats without a
corner. It throws `NumericsArgumentException` unless the first and last values are equal. Copy the first value rather
than calculate it again, because rounding can change it. For example, `Math.Sin(2 * Math.PI)` is about −2.4e−16 instead
of zero. SciPy accepts a difference that small.

`Extrapolation.Periodic` repeats any curve. Other curves can have a corner where two periods meet, or a jump if the end
values differ. The result at `End` is the last value. At every other place where two periods meet, it is the first
value.

### Slopes and areas

```csharp
double slope = line.Derivative(2);                      // 1.5
double[] slopes = pchip.Derivative([2, 3.5]);           // about [1.957, 0]
double bend = natural.Derivative(2, order: 2);          // the rate of change of the slope
double area = line.Integral(line.Start, line.End);      // 25.5
double beyond = line.Integral(0, 8, Extrapolation.Clamp); // 39.5
```

`Derivative` differentiates the fitted polynomial. Batch calls take the same buffers as `Evaluate`. A derivative can
jump at a knot, such as the slope of straight segments or the second derivative of PCHIP. There the result belongs to
the interval on the right, as in SciPy. The last knot uses the last interval. Beyond the samples, the slope is zero with
`Clamp` and constant with `Tangent`.

`Integral` gives the area under the curve between two limits. Parts below zero count as negative, and reversing the
limits changes the sign. The formulas are exact for the fitted curve, so the only error is rounding. The time grows with
the number of knots between the limits. For the area under samples without a curve, see [integration](Integration.md).

Both describe the fitted curve, which passes through any noise in the samples. Noise affects a slope more than a value.
To estimate a rate from noisy, evenly spaced samples, use a
[Savitzky–Golay filter](#savitzkygolay-smoothing-and-differentiation).

### Find where a curve has a value

`Solve` finds each `x` where the curve has a given value. For example, it reads a calibration curve backwards.

```csharp
using Axiotypic;
using Axiotypic.Numerics;

double[] concentration = [0, 1, 2, 5, 10];
double[] absorbance = [0.02, 0.11, 0.2, 0.46, 0.83];
var calibration = Interpolation.Pchip(concentration, absorbance);
Range<double>[] found = calibration.Solve(0.46);
double reading = found[0].Start; // 5

var level = Interpolation.Linear([0, 1, 2, 3, 4], [0, 1, 1, 0, 1]);
Range<double>[] ones = level.Solve(1); // 1 to 2, then 4 to 4
```

```fsharp
let concentration = [| 0.0; 1.0; 2.0; 5.0; 10.0 |]
let absorbance = [| 0.02; 0.11; 0.2; 0.46; 0.83 |]
let calibration = Interpolation.Pchip(concentration, absorbance)
let readings = calibration.Solve 0.46 |> Array.map _.Start // [| 5.0 |]
```

The result lists the places in increasing order. A single point has the same `Start` and `End`. A flat part of the curve
is one range. An empty array means that the curve never has the value.

`Solve` looks only between `Start` and `End` of the curve, and at every interval, so its time grows with the number of
knots. A jump of a step curve passes no values in between. For a step, the range ends at the last `double` before the
next one starts, because the curve has already changed there. If a linear or PCHIP curve turns at a knot that has the
value, the result there is that knot alone. That holds for a spline too, unless its knots are very unevenly spaced. Then,
or for an Akima curve, there can be a second point close beside the knot. If a curve turns between knots at almost
exactly the value, rounding decides whether `Solve` finds no point, one point or two close together.

### Cost and precision

Fitting takes linear time and storage. A scalar query uses binary search. Batch evaluation accepts any query order and
reuses the previous interval for nearby points. Cubic fits scale extreme axes by powers of two. If this loses a sample
value or a slope, or a fitted coefficient is not finite, fitting throws `ArithmeticException`. Results can overflow,
particularly during extrapolation. The library uses exact integer arithmetic for extreme fractions, distant
extrapolation and some values and integrals near a zero crossing. This includes intervals where the cubic correction
nearly cancels the trapezoid area. The exact calculation can allocate memory.

A query with `Periodic` keeps its digits far from the samples, because the matching point in the first period is found
with extra precision.

The Akima formula takes a plain mean when the slope does not change on either side of a knot. Rounding can hide this, so
a change below a billionth of the slopes counts as none. SciPy compares the change with the largest one anywhere in the
samples. Here it is compared with the slopes beside the knot, so distant samples have no effect.

## Moving averages

```csharp
using Axiotypic.Numerics;

double[] samples = [2, 4, 6, 8, 10];
var means = MovingAverage.Simple(samples, 3);         // [4, 6, 8]
var smooth = MovingAverage.Exponential(samples, 0.5); // [2, 3, 4.5, 6.25, 8.125]

Span<double> buffer = stackalloc double[samples.Length];
MovingAverage.Simple(samples, 3, buffer); // writes only buffer[..3]
MovingAverage.Exponential(samples, 0.5, buffer);
```

- `Simple` returns one mean per complete window of width `w`, giving `n - w + 1` values. Result `i` covers indices `i`
  through `i + w - 1`. The window must be between one and the input length. A compensated rolling sum restarts after
  each block of `w` windows. If two doubles cannot retain the sum and its correction, the rest of that block uses an
  exact integer accumulator. This protects small readings when a large observation leaves the window. NaN or opposing
  infinities make only the affected windows NaN. Other windows containing infinity retain its sign.
- `Exponential` uses the first sample as its seed. The next mean is `alpha * current + (1 - alpha) * previousMean`. This
  gives one value per observation, including an empty result for empty input. Choose `0 < alpha <= 1`. A weight of one
  copies the input. For smaller weights, NaN propagates to the remaining results.

Both averages take linear time and constant working space. Exceptional sums can allocate integer storage. To reuse
storage, pass a destination span. Batch interpolation and both averages support an input and destination with
the same start. They reject short output buffers and partial overlap at a different start before writing. Storage
beyond the last result is left untouched.

## Savitzky–Golay smoothing and differentiation

For uniformly spaced observations, fit a low-degree polynomial to each window. Degree zero uses the same compensated
means as `MovingAverage.Simple`. A quadratic or cubic can retain a curved peak that a moving average would flatten.
Increasing the window suppresses more noise and can hide narrow features. Derivatives are especially sensitive to noise.

```csharp
using Axiotypic.Numerics;

// Observations every half second.
double[] samples = [0, 1, 4, 9, 16, 25, 36];
double[] smooth = SavitzkyGolay.Filter(samples, windowLength: 5, polynomialOrder: 2);
var slope = SavitzkyGolay.Create(5, 2, derivative: 1, delta: 0.5);
double[] rates = slope.Filter(samples); // approximately [0, 4, 8, 12, 16, 20, 24]
var result = new double[samples.Length];
slope.Filter(samples, result, SavitzkyGolayMode.Mirror);
```

Specify a positive window length, a polynomial degree from zero through `windowLength - 1`, a nonnegative derivative
order and finite positive spacing `delta`. Order zero smooths. Order d differentiates in sample units divided by spacing
units to power d. Orders above the polynomial degree produce zero. For irregular knots, interpolate onto an evenly
spaced grid first if that resampling is appropriate for the signal.

Each output uses the same centered coefficients in the interior. With five samples and degree two, the smoothing
weights are [−3, 12, 17, 12, −3] / 35. `Coefficients` is a read-only span in dot-product order, oldest sample
first. `GetCoefficients(position)` returns a new array for a zero-based, possibly fractional position in the
window. This matches SciPy's `use="dot"`.

### Alignment and endpoints

For an odd window, result i is centered at i. For an even window it is centered at i + ½. The default interpolated edges
are an exception. They evaluate at the original sample positions, including for even windows. For a signal [a, b, c, d],
the following table shows what appears immediately before a.

| Mode | Left extension | Behavior |
| --- | --- | --- |
| `Interpolate` | No padding | Fit the first and last windows separately and evaluate each fit at the nearest floor(windowLength / 2) samples. |
| `Mirror` | d, c, b | Reflect without repeating the endpoint. |
| `Nearest` | a, a, a | Repeat the nearest endpoint. |
| `Wrap` | b, c, d | Periodically extend the signal. |
| `Constant` | k, k, k | Use `constantValue`, zero by default. |

The default needs at least one complete window. Padding can repeat across signals shorter than a window. All sample
values and any constant used for padding must be finite. The filter rejects invalid values before writing. For missing
data, first select complete segments or fill gaps using a method appropriate to the application.

### Computation and reuse

The filter evaluates Chebyshev polynomials on a centered grid within [−1, 1] and factors the result with
[pivoted Householder QR](Linear-algebra.md#householder-qr). A transposed triangular solve followed by the stored
reflectors yields the weights. The two endpoint fits reuse that factorization. When the derivative order equals the
degree, each window has a constant result and the end samples reuse the nearest complete window's result.

The weights keep about 13 digits up to degree 60 when the window is at least three times as long as the degree. They
lose digits as the degree gets closer to the window length. Creation throws `InvalidOperationException` when the
design is numerically rank deficient.

Derivative coefficients outside the finite double range cause `OverflowException`. A filtered value outside that
range is infinite. A local origin protects small derivatives when the observations have a large common offset. When
nonzero samples in a window span more than 26 powers of two, the centered filter uses the original samples instead. It
first adds or subtracts the two samples at equal distances from the center, so large ones that cancel leave no error.
A compensated sum then loses less than the rounding of the weights. Only magnitudes so extreme that a product might
overflow or underflow need an exact sum, which can allocate integer storage.

For window length w and p polynomial coefficients, creation takes O(w p²) time and O(w p) storage. Filtering n samples
takes O(n w) time and O(w) scratch space with separate input and output. An in-place call rents an additional buffer
for the input. Partial overlap at an offset is rejected. Output beyond the signal length stays untouched. One filter can
serve concurrent calls with independent buffers.

## Verification

The .NET tests read checked-in fixtures offline. To regenerate them, run the
following commands from the repository root.

```shell
cd numerics/test/Axiotypic.Numerics.Tests/ReferenceValues
uv run --locked interpolation.py
uv run --locked savitzky_golay.py
```

The first generator uses SciPy's linear, cubic, PCHIP, Akima and Hermite interpolators with their derivatives, integrals
and solutions, NumPy's `interp` and `convolve`, and SciPy's `lfilter` seeded with the first observation. The second
compares `savgol_coeffs` with NumPy least squares and `savgol_filter` with independent NumPy fits to each window. It
includes odd and even lengths, all five boundary modes and derivatives through fourth order.

See the [timing and allocation results](benchmarks/Interpolation-performance.md).
Run the [benchmarks](benchmarks/Axiotypic.Numerics.Benchmarks/InterpolationBenchmarks.cs) from the repository root.

```shell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- --filter "*InterpolationBenchmarks*"
```
