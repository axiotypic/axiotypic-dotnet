# Smoothing splines

**Accepted on 26 December 2026.** Add `SmoothingSpline` to `Axiotypic.Numerics` when a user needs it. It fits a smooth
curve near noisy measurements, instead of through them, and says how uncertain the curve is.

A prototype tested this design. The numbers on this page come from it unless they name another program. It was compared
with SciPy 1.18.1, with `smooth.spline` in R 4.3.3 and with mgcv 1.9.1, an R package.

## What it is for

A teacher tests 12 children once each, at ages from 5 to 10½. The scores rise with age, but chance moves each one up or
down. The question is what score to expect at age 7½, and how sure that answer is.

`Interpolation` passes through every sample, so its curve follows the chance as well as the trend. A
[Savitzky–Golay filter](../numerics/Interpolation.md#savitzkygolay-smoothing-and-differentiation) removes chance
variation but needs evenly spaced samples. A [Gaussian process](gaussian-processes.md) accepts any spacing, but its time
grows with the cube of the number of samples. A smoothing spline accepts any spacing and repeated ages. For one amount
of smoothing, its time grows in proportion to the number of samples.

| Data | Use |
| --- | --- |
| Samples without noise | `Interpolation` |
| Noisy, evenly spaced samples | `SavitzkyGolay` or `SmoothingSpline` |
| Noisy samples at any spacing, with independent errors | `SmoothingSpline` |
| Months or other periods, where one error affects the next | The model in the [forecasting plan](forecasting-plan.md) |
| Other predictors, groups, counts or yes and no answers | A regression. Curves within one need [a separate design](statistical-modelling.md#delivery-and-checks) |

## The calls

```csharp
using Axiotypic.Statistics;

double[] age = [5.1, 5.4, 5.4, 6.0, 6.3, 7.1, 7.8, 8.2, 8.2, 9.0, 9.7, 10.5];
double[] score = [12, 15, 13, 19, 18, 25, 29, 28, 31, 33, 32, 35];

var fit = SmoothingSpline.Fit(age, score);
double expected = fit.Curve.Evaluate(7.5);              // 26.67
double gain = fit.Curve.Derivative(7.5);                // 4.96 points a year
double reached = fit.Curve.Solve(30)[0].Start;          // 8.30, the age at a score of 30
var (low, high) = fit.GetConfidenceInterval(7.5);       // 25.05 to 28.29
double noise = fit.ResidualStandardDeviation;           // 1.35

double[] grid = [6, 7, 8, 9, 10];
var band = fit.GetConfidenceIntervals(grid, level: 0.9);
var smoother = SmoothingSpline.Fit(age, score, smoothness: Smoothness.EffectiveParameters(3));
```

```fsharp
open Axiotypic.Statistics

let age = [| 5.1; 5.4; 5.4; 6.0; 6.3; 7.1; 7.8; 8.2; 8.2; 9.0; 9.7; 10.5 |]
let score = [| 12.0; 15.0; 13.0; 19.0; 18.0; 25.0; 29.0; 28.0; 31.0; 33.0; 32.0; 35.0 |]

let fit = SmoothingSpline.Fit(age, score)
let expected = fit.Curve.Evaluate 7.5
let gain = fit.Curve.Derivative 7.5
let reached = fit.Curve.Solve 30.0 |> Array.map _.Start
let struct (low, high) = fit.GetConfidenceInterval 7.5

let grid = [| 6.0; 7.0; 8.0; 9.0; 10.0 |]
let band = fit.GetConfidenceIntervals(grid, level = 0.9)
let smoother = SmoothingSpline.Fit(age, score, smoothness = Smoothness.EffectiveParameters 3.0)
```

These are the new public members.

```csharp
public sealed class SmoothingSpline
{
    public static SmoothingSpline Fit(ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        ReadOnlySpan<double> weights = default, Smoothness smoothness = default);

    public Interpolation Curve { get; }
    public double Penalty { get; }
    public double EffectiveParameters { get; }
    public double DegreesOfFreedom { get; }
    public double ResidualStandardDeviation { get; }

    public double StandardError(double point);
    public (double Lower, double Upper) GetConfidenceInterval(double point, double level = 0.95);
    public (double Lower, double Upper)[] GetConfidenceIntervals(ReadOnlySpan<double> points, double level = 0.95);
}

public readonly record struct Smoothness
{
    public static Smoothness RestrictedMaximumLikelihood { get; } // the default
    public static Smoothness GeneralizedCrossValidation { get; }
    public static Smoothness EffectiveParameters(double count);
    public static Smoothness Penalty(double penalty);
}
```

- **The curve is an `Interpolation`.** The fitted curve is a cubic spline through the fitted values. Values, slopes,
  areas, `Solve` and the choices outside the samples therefore need no new API.
- **A separate type holds the fit.** `Interpolation` promises to pass through the samples that the caller gives. A
  smoothing spline does not, and it has a noise estimate and intervals as well.
- **Weights say how much each observation counts.** An observation with weight 4 has a quarter of the variance of one
  with weight 1. A mean of four readings has weight 4. The residual standard deviation is that of one observation with
  weight 1.
- **`DegreesOfFreedom` is the number of observations minus the effective parameters.** In `LinearRegressionResult` the
  name also means what is left to estimate the noise. R uses `df` for the effective parameters instead. Repeats that all
  agree [count once](#repeats-that-agree).
- **`Smoothness` follows `Center` and `Scale` in Modeling.** The default value of the struct is the automatic choice.
- **F# needs named arrays.** `Fit` and `GetConfidenceIntervals` have one overload each. For such a method, F# converts a
  named array to a span but rejects an array written inside the call.

## What the curve minimizes

The curve f makes this sum as small as possible:

```text
Σ wᵢ (yᵢ − f(xᵢ))²  +  λ ∫ f″(x)² dx
```

The first part measures the distance from the data. The second measures how much the curve bends. The penalty λ sets the
balance. With λ = 0 the curve passes through the mean at each x. As λ grows, the curve approaches the least-squares
line. The solution is always a cubic spline with a knot at each different x and no curvature at either end.

The size of λ is hard to interpret, because it depends on the units of x. The **effective parameters** p describe the
same choice without units. A straight line has 2. A curve through every mean has one for each different x. The example
has 3.87, so its curve is about as flexible as a cubic polynomial, which has 4.

This case is small enough to check by hand. Take x = 0, 1, 2, y = 0, 1, 0 and λ = ⅓.

| Quantity | Result |
| --- | --- |
| Fitted values | ¼, ½, ¼ |
| Slopes at the knots | ⅜, 0, −⅜ |
| Effective parameters | 2¼ |
| Residual sum of squares | ⅜ |
| Residual variance | ⅜ ÷ (3 − 2¼) = ½ |

## Choosing the smoothness

Use **restricted maximum likelihood** (REML) by default. It treats the curve as one draw from a family of random curves,
and picks the penalty under which the data are most likely. The common alternative is **generalized cross-validation**
(GCV). It picks the penalty that should best predict each observation from the others. SciPy and `smooth.spline` use GCV
by default.

GCV sometimes follows the noise. [Wood (2011)](https://doi.org/10.1111/j.1467-9868.2010.00749.x) reports a small number
of severe failures of this kind that REML avoids. The table shows the typical distance from the true curve, as the root
mean square over 1,000 samples. The x values are random between 0 and 1, and the noise has a standard deviation of 0.5.

| Sample | REML | R, by GCV | SciPy, by GCV |
| --- | ---: | ---: | ---: |
| 30 points on a line | 0.146 | 0.260 | 0.149 |
| 30 points on two waves | 0.270 | 0.325 | 0.387 |
| 100 points on a line | 0.078 | 0.097 | 0.078 |
| 100 points on two waves | 0.152 | 0.158 | 0.167 |

- **R's curve** used more than half as many parameters as points in 18% of the 30-point samples from a line, and in 23%
  of those from waves. No sample of 100 did.
- **SciPy's curve** depends on the units of x, because SciPy looks for the penalty only between 0 and the number of
  points. For 60 readings of a sine wave, its distance from the truth was 0.11 with x in hours and 0.27 with x in
  seconds. With REML it was 0.11 in both.

The advantage shrinks as the sample grows. With 300 points and independent errors, REML and GCV were about equal in the
prototype on three of four curves. Offer GCV by name, so that a caller can use the same rule as other software. To
repeat one particular fit, a caller may also have to match its knots and pass the converted penalty, because the
searches differ.

### When the automatic choice fails

- **Errors that depend on each other.** Neither rule can tell a run of high errors from a bend in the curve. With a
  correlation of 0.5 between neighbors, 95% intervals held the truth in only 67% to 76% of cases. The documentation must
  say so beside `Fit`.
- **Very few samples.** The best score can be at a penalty of zero, even with noise. The curve then passes through every
  sample, and nothing is left to estimate the noise. `ResidualStandardDeviation`, `StandardError` and both ends of every
  interval are NaN. For evenly spaced samples of a straight line with normal noise, REML does this in 21% of samples of
  4, 7% of samples of 6 and 0.8% of samples of 10. In 20,000 samples of 15 it did so in fewer than 0.05%. The
  documentation must say so beside `Fit`.
- **Outliers.** One reading moved by 10 standard deviations of the noise pulled the curve beside it by 1.6 of them.

## How uncertain the curve is

A smoothing spline equals a Bayesian estimate in which the curve is a random draw.
[Wahba (1978)](https://doi.org/10.1111/j.2517-6161.1978.tb01050.x) shows this. That gives a variance for the curve at
any point. The interval is the fitted value plus or minus a t quantile, with `DegreesOfFreedom`, times the standard
error.

The table shows how often a 95% interval held the true curve, averaged along the curve. The errors are normal and
independent, with a standard deviation of 0.5, and x runs from 0 to 1. The first two columns use 4,000 samples for each
curve, and the last uses 1,000.

| True curve | 30 points | 100 points | 300 points |
| --- | ---: | ---: | ---: |
| 2x | 94.5% | 94.6% | 94.6% |
| 1.5 sin(πx) | 95.3% | 96.9% | 97.1% |
| sin(4πx) | 93.7% | 96.6% | 96.9% |
| x + 2 exp(−((x − 0.5) / 0.07)²), a narrow peak | 85.9% | 92.4% | 95.1% |

The 95% is an average along the curve, and [Nychka (1988)](https://doi.org/10.1080/01621459.1988.10478711) warns that it
can fail at a peak. The last row shows this for small samples. The documentation must not promise 95% at each point.

**Count the uncertainty between the samples.** Other software can take the curve between two knots as known once its
values at the knots are known. mgcv does this with a knot at every x. In a wide gap that is overconfident, because the
curve could bend there unseen. This design adds the missing part. The test drew 1,500 samples of 60 points from sine
waves, and left the middle third of the range empty. In the middle of the gap, intervals without the added part held the
truth in 81% of samples, and intervals with it in 94%. Where points are close together the two are almost equal. At age
7.5 in the example, the standard errors are 0.695 and 0.704.

## The calculation

### Fit one penalty

Sort by x and combine repeated values into a weighted mean ȳ with the sum of their weights w. Keep the spread around
each mean, because it counts toward the noise. Subtract the first y from every y before any other step, and add it back
to the fitted values at the end. Otherwise a small rise on top of a large value is lost. For m different values, the
unknowns are the value fᵢ and slope dᵢ at each knot. With the gap h between two knots, the sum to minimize is exactly:

```text
Σ wᵢ (ȳᵢ − fᵢ)²  +  λ Σ [ (dᵢ₊₁ − dᵢ)² / h  +  12 (fᵢ₊₁ − fᵢ − h (dᵢ + dᵢ₊₁) / 2)² / h³ ]
```

This is an ordinary least-squares problem with three rows for each knot. Solve it with Householder reflections, one knot
at a time, and carry two rows to the next knot. [Paige and Saunders (1977)](https://doi.org/10.1137/0714012) use this
approach for the same kind of problem. Before each reflection, bring the row with the largest entry to the front. The
rows differ greatly in size when gaps do, and
[Cox and Higham (1998)](https://www.maths.manchester.ac.uk/~higham/papers/cohi98.pdf) show that the order then decides
the accuracy.

Do not use the textbook method, Reinsch's equations for the curvatures. It is faster but squares the sensitivity to
rounding. The table gives the largest error in the fitted values, relative to the largest sample. Each column uses the
same penalty, and a calculation with 50 digits gives the right answer.

| Points | Spacing | Effective parameters | This design | Textbook method | SciPy |
| ---: | --- | ---: | ---: | ---: | ---: |
| 500 | Random | 20 | 1e-15 | 6e-11 | 1e-9 |
| 500 | Random | 5 | 2e-15 | 9e-8 | 4e-8 |
| 5,000 | Even | 20 | 2e-14 | 3e-10 | 2e-8 |
| 5,000 | Even | 5 | 2e-14 | 2e-6 | 2e-5 |
| 5,000 | Random | 20 | 3e-15 | 2e-5 | 9e-6 |
| 5,000 | Random | 5 | 4e-15 | 3e-2 | 2e-3 |

The largest error of this design in 36 such cases was 2e-13. They include gaps that differ by a factor of a million.
Without the reordering of rows it was 2e-3.

**Store slopes and curvatures.** `Interpolation` now holds values with one or the other. Neither is enough here.

- **Values and slopes alone lose the curvature.** Calculating it from them lost all but 2 or 3 digits for 5,000 random
  points. Solve for the curvatures in a second pass at the final penalty, with the same reflections. That kept at least
  9 digits.
- **Values and curvatures alone lose the slope.** `Interpolation` would calculate it from the difference between two
  stored values. For 5,000 random points, that raised the error from 5e-13 to 2.5e-10 of the largest slope. It can also
  lose the slope entirely. Take x = 0, 10⁻⁶, 1, y = 10¹⁰, 10¹⁰, 10¹⁰ + 1 and λ = 10⁻¹². The first two fitted values
  differ by 8.6e-7, but both round to 10¹⁰. The slope at 0 is 0.857, and the stored values give −7e-8.

An internal constructor of `Interpolation` then takes the knots, values, slopes and curvatures. For such a curve,
`Derivative` and the `Tangent` continuation start from the slope at the nearer knot and never subtract two values.

### Choose the penalty

For n observations, let S be the smallest value of the sum above plus the spread around the means. Let P be the matrix
of the normal equations for the values and slopes. Its determinant is the squared product of the diagonal that the
reflections leave. REML minimizes:

```text
(n − 2) log S  +  log det P  −  (2m − 2) log λ
```

GCV minimizes R ÷ (n − p)², where R is the weighted residual sum of squares.

Search the whole range. The REML score had more than one low point in 5% to 13% of samples, so a search that starts from
a guess can stop at the wrong one. Try penalties a factor of e apart, from almost a line to almost interpolation.
Compare the best with the limits at both ends, then refine it with Brent's method. In 28,800 samples, this spacing
missed the best score 17 times, by at most 0.16. A difference that small says almost nothing about which penalty is
better.

Both scores have a finite limit at each end, with one exception. If repeats differ, the REML score grows without bound
as λ falls to zero, so REML never chooses zero. Two kinds of data need a rule before the search.

#### Repeats that agree

Suppose that x repeats, and that the values at each repeated x are equal. The REML score then falls without bound as λ
falls to zero, and GCV reaches zero there. Both would choose interpolation and report no noise at all.

Equal values are often a coincidence, because scores are whole numbers. The prototype drew samples of 12 children, with
ages to one decimal place, whole-number scores and a noise standard deviation of 1.5. In 8% of 12,000 samples, x
repeated and every repeat agreed.

So if every repeat agrees, count each x once. Let n be the number of different x values, for the choice of penalty, the
residual variance and `DegreesOfFreedom`. The weights still add up. In those samples this reduced the typical distance
from the true curve from 1.47 to 0.86. The 95% intervals held the truth 92% of the time.

#### Samples on a straight line

If every sample lies on one line, S and R are zero for every positive penalty, and rounding would decide the choice.
Fit the weighted line first. If the samples lie on it, choose an infinite penalty, two effective parameters and a
residual standard deviation of zero. This includes samples that are all equal.

Stored numbers are rounded, so both rules need a limit for "equal". Accept a difference of up to 2⁻⁵¹ × (largest |y| +
|slope| × largest |x|), with a slope of zero for repeats. In 20,000 sets of decimal numbers on a line, the largest
residual was two thirds of this limit.

### Noise and standard errors

The residual variance is s² = R ÷ (n − p), with n as [defined above](#repeats-that-agree). When REML picks a penalty
between the two limits, S ÷ (n − 2) gives the same number, which makes a useful test.

A backward pass over the reflected rows gives the covariance V of the values and slopes at the two ends of each
interval. Let t be the fraction of the interval of width h, and let c hold the four weights of the cubic with those
values and slopes. The variance of the curve is:

```text
s² [ cᵀ V c  +  h³ t³ (1 − t)³ / (3λ) ]
```

The last term is the part between the samples. The prototype agreed with a 60-digit calculation to 15 digits. The
effective parameters are the sum of w times the variance of each value in V.

### Time

| Points | Fit, with the search |
| ---: | ---: |
| 1,000 | 15 ms |
| 10,000 | 150 ms |
| 1,000,000 | 19 s |

One penalty takes about 0.15 µs for each point, and the prototype tried about 100. For 10,000 points `smooth.spline`
takes 48 ms with a knot at every x. Reduce the number of trials first, since the prototype refined the penalty further
than any result needs. Do not drop knots to save time, as `smooth.spline` does from 50 points.

## Unusual input

| Input | Result |
| --- | --- |
| Unsorted or repeated x | Accepted. The arrays of the caller stay unchanged |
| Fewer than three different x values | `NumericsArgumentException` |
| Three observations with an automatic choice, or three different x values where every repeat agrees | `NumericsArgumentException`, because every penalty then has the same score |
| A value that is not finite, a weight that is not positive or arrays of different lengths | `NumericsArgumentException` that names the parameter |
| A negative penalty, NaN or fewer than two effective parameters | `ArgumentOutOfRangeException` from `Smoothness` |
| More effective parameters than different x values | `NumericsArgumentException` from `Fit` |
| An infinite penalty or two effective parameters | The weighted least-squares line |
| A penalty of zero | The natural cubic spline through the means |
| Samples on a straight line, with an automatic choice | [The line](#samples-on-a-straight-line), with standard errors of zero |
| A penalty of zero, where no x repeats or every repeat agrees | Nothing is left to estimate the noise. The residual standard deviation, standard errors and both ends of every interval are NaN |
| A penalty of zero, where repeats differ | Standard errors are finite at the samples. Between them they are infinite, because the curve may bend without limit, and intervals run from −∞ to ∞ |
| A point outside the samples | A standard error of NaN. `Curve` follows its `Extrapolation`, and `Tangent` is the straight line that the model implies |
| Very large or small x or y | Scaled by powers of two, as in `Interpolation`. A result that does not fit a double throws `ArithmeticException` |

## Differences from other software

| | This design | SciPy `make_smoothing_spline` | R `smooth.spline` |
| --- | --- | --- | --- |
| Default choice | REML | GCV | GCV |
| x | Any order, repeats allowed | Increasing, no repeats | Any order. Values in the same bin of width 10⁻⁶ × the interquartile range are merged |
| Knots | Every different x | Every x | Every different x below 50, then fewer. 1,000 points get 144 |
| Penalty for the same curve | λ | λ | λ ÷ (range of x)³ ÷ mean weight |
| Intervals | Yes | No | No |

`smooth.spline` agrees with this design to only about 4 digits. Its source approximates ⅓ by
[0.3330](https://svn.r-project.org/R/trunk/src/library/stats/src/sgram.f). With that value the prototype matches it to 7
digits.

## Left out at first

| Feature | Why |
| --- | --- |
| Intervals for slopes | The same method gave intervals that are too wide. They held the true slope in 99% of cases instead of 95% |
| Intervals beyond the samples | The formula exists, but it trusts the straight continuation |
| Intervals for a new reading | The caller can combine the standard error with the residual standard deviation. Add it if users ask |
| Periodic curves, and curves that only rise | Each needs its own solver |
| Resistance to outliers | It needs repeated fits with changing weights, and different intervals |
| Curves inside a regression | [A separate design](statistical-modelling.md#delivery-and-checks) in Modeling |

## Tests

Follow the [rules for every reference](numerical-validation.md#rules-for-every-reference). These tolerances leave room
above the errors of the prototype.

- The case worked by hand agrees to 1e-14.
- Fitted values and slopes agree with a 50-digit calculation to 1e-11, and curvatures to 1e-7. The cases have up to
  5,000 points, with even, random and very uneven spacing, and from 2 to 2,500 effective parameters. Read the slopes
  from `Curve.Derivative`, so that the test covers what the curve stores.
- `Curve.Derivative(0)` is 0.8571433367 to 1e-9 for the samples near 10¹⁰ above.
- Standard errors agree with a 60-digit calculation to 1e-12, at knots, between them and in a wide gap.
- The REML and GCV fits of the example agree with mgcv to 1e-6, with and without weights. Compare the values, effective
  parameters and residual standard deviation. The standard errors differ by design.
- Fits at a given penalty agree with SciPy to 1e-10 for 50 evenly spaced points and at least 5 effective parameters. Use
  `smooth.spline` only to 3 digits.
- The order of the rows does not change the curve. With an automatic choice or a number of effective parameters, neither
  do the units of x or a common factor in the weights.
- With `Smoothness.Penalty`, x′ = a x + b and w′ = c w give the same curve at the penalty c |a|³ λ. In the case worked
  by hand, doubling the weights alone changes the fitted values to ⅕, ⅗, ⅕.
- For x = 0, 1, 2, 3 and y = 1, −1, −1, 1, both automatic choices give a penalty of zero, and the noise and intervals
  are NaN.
- For x = 0, 1, 2, 3 and y = 1, 3, 5, 7, both automatic choices give an infinite penalty, two effective parameters and
  no noise. So do four equal values.
- For x = 0, 1, 1, 2 at a penalty of zero, the standard error at 0.5 is NaN if the repeats agree and infinite if they
  differ.
- With one more sample, x = 0, 1, 1, 2, 3 and repeats that agree, both automatic choices match the fit of four samples
  in which x = 1 has weight 2.
- A penalty of zero gives the natural spline of `Interpolation`, and an infinite one gives the weighted least-squares
  line, calculated with exact fractions.
- A slow test with a fixed seed repeats the coverage for 100 points and in the gap, within bounds set before it runs.
- Every row of [unusual input](#unusual-input) has a test. An F# test makes the calls on this page.

## Order of work

**S** is one pull request and **M** is two to four, as in the tracking issue.

1. **The fit (M).** `Fit`, `Smoothness`, `Curve`, the four numbers that describe the fit, reference values and a
   benchmark.
2. **Standard errors and intervals (S).**
3. **The guide (S).** Extend [Interpolation and smoothing](../numerics/Interpolation.md) in C# and F#. Say when the
   automatic choice fails, and show how to move from SciPy and R.

## Decisions

These were agreed on 26 December 2026.

1. **REML is the default.** It differs from SciPy and `smooth.spline`, so some callers will see a different curve. The
   evidence above favors it for small samples.
2. **GCV is a named choice.** It costs one formula and a test, and lets callers use the same rule as other software.
3. **The fit lives in `Axiotypic.Numerics`, beside `Interpolation`.** The input is two arrays and the result is a curve.
   `Axiotypic.Statistics.Regression` works with design matrices, which this does not need.
4. **Building it waits for a user with a concrete need.** The [plotting plan](plotting-plan.md#feature-priorities) lists
   smoothers for later, and nothing else here needs them yet. The [workplan](workplan.md#why-this-order) puts the release
   of existing libraries first.
