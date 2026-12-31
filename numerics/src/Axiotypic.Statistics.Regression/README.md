# Axiotypic.Statistics.Regression

Regression describes how the average of an outcome (the *response*) changes with other variables (the *predictors*).
Choose the model according to what you observe in each row.

| Response | Method on `GeneralizedLinearModel` | What `PredictMean` returns |
| --- | --- | --- |
| A measurement such as a score | [`FitGaussian`](#fit-a-gaussian-model) | The mean score |
| Successes in a known number of trials | [`FitBinomial`](#fit-logistic-regression) | The probability of success on one trial |
| A count such as calls in an hour | [`FitPoisson`](#fit-poisson-regression) | The expected count for the given exposure |

Start with a [model specification](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Modeling/README.md).
It pairs the response with a design matrix, one row per observation and one column per coefficient. The formula sets
the columns. Multiplying each column by its coefficient and adding the results gives the *linear predictor*. An
*offset* adds a known contribution to it. The *link* tells you which quantity the linear predictor describes.
The three models above use the mean itself, the log odds of success and the logarithm of the expected count.

`GeneralizedLinearModel.Fit(spec)` chooses the method from the response. Its `FitResult<RegressionFit>` holds a fit or
the [reason the fit failed](#handle-a-failed-fit). Use `FitGaussian` to get Gaussian prediction intervals and nested
F tests. Use `FitBinomial` or `FitPoisson` to control iteration. You can [print the result](#print-a-fit) in each case.
If a row stands for several observations or is more precise than another, [give the rows weights](#give-the-rows-weights).
For positive measurements, or a probit model, [choose another link or variance law](#choose-another-link-or-variance-law).
If counts vary more than the model says, [allow for extra variation](#allow-for-extra-variation). You can also
[find the dose for a response](#find-the-dose-for-a-response).
For intercepts or slopes that vary by group, see [mixed-effects models](#fit-a-mixed-effects-model).

You can [save a fit](#save-and-load-a-fit) or [a mixed-effects fit](#save-and-load-a-mixed-effects-fit) and load it
later. Encode new rows with `fit.Schema.Transform(frame)`. A separately [saved
schema](https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/save-a-schema.html)
can encode the same values, but a fit accepts only rows from its own schema.
For a program that only predicts, [make a small file](#make-a-small-file-for-predictions).

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Fit a Gaussian model

The [Gaussian regression sample](https://github.com/axiotypic/axiotypic-dotnet/tree/main/numerics/samples/GaussianRegression)
shows how to fit a line with known offsets in C# and F#. Both versions run from a clean checkout.

Reference `Axiotypic.Statistics.Regression` in either a C# or an F# project. The first example fits a line with a known
adjustment for each score. Later examples reuse the imports for their language. Run each model example separately
because the names `spec` and `fit` recur. The builder, series formula and named frame formula all return a
`RegressionSpec`.
The same specification can be used in the [Bayesian graph](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian/README.md).

```csharp
using Axiotypic.Statistics.Modeling;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

var x = Series.Create([-1d, 0, 1], name: "x");
var y = Series.Create([2d, 3, 6], name: "score");
var spec = Gaussian(y).On(Intercept + x, offset: Offset.Fixed([1d, -1, 2]));
var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();

double intercept = fit.Coefficients[0];  // 3
double slope = fit.Coefficients[1];      // 1.5
double slopeVariance = fit.Covariance[1, 1];  // 0.75
double noiseVariance = fit.ResidualVariance;  // 1.5
```

In F#, `open type` brings the formula functions into scope. `Effect x` turns the series into a formula term.
`ReadOnlySpan` passes a view of an array. The covariance matrix takes a row and column as native integers,
so `[| 1n; 1n |]` selects the second diagonal entry. Indices start at zero. See the
[F# guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/statistical-modelling-fsharp.md)
for formulas with several predictors.

```fsharp
open System
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let x = Series.Create([| -1.; 0.; 1. |], name = "x")
let y = Series.Create([| 2.; 3.; 6. |], name = "score")
let shifts = Offset.Fixed(ReadOnlySpan [| 1.; -1.; 2. |])
let spec = Gaussian(y).On(Intercept + Effect x, offset = shifts)
let fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow()

let intercept = fit.Coefficients[0] // 3
let slope = fit.Coefficients[1]     // 1.5
let slopeVariance = fit.Covariance[ReadOnlySpan<nativeint> [| 1n; 1n |]] // 0.75
let noiseVariance = fit.ResidualVariance // 1.5
```

Subtract the offsets from the scores to get [1, 4, 4]. The line that minimizes the sum of squared residuals is
`3 + 1.5 * x`. The intercept is the adjusted mean at zero. The slope says that the fitted mean increases by 1.5
points per unit of x when the offset stays fixed.

| x | Observed score | Line | Offset | Fitted score | Residual |
| --- | --- | --- | --- | --- | --- |
| −1 | 2 | 1.5 | 1 | 2.5 | −0.5 |
| 0 | 3 | 3 | −1 | 2 | 1 |
| 1 | 6 | 4.5 | 2 | 6.5 | −0.5 |

`FittedValues` includes the offsets. A residual is the observed score minus its fitted value. The solver calculates
`Residuals` before adding back the offsets to preserve precision. Squaring and adding the residuals gives the residual
sum of squares (RSS), `0.25 + 1 + 0.25 = 1.5`.

The *rank* counts independent columns. Here the three observations and two independent columns leave one residual
degree of freedom. Dividing RSS by `n − rank`, where n is the number of rows, estimates the noise variance without
bias under the model. The slope variance measures uncertainty in the estimated slope. Its square root is the slope's
standard error. For `LogLikelihood` the maximum-likelihood estimate of the noise variance is RSS / n.

R² compares RSS with the total sum of squared differences in the adjusted response. With an intercept the baseline
is the adjusted mean. Without one the baseline is zero. A zero total gives an undefined R² (`NaN`). An intercept-only
model has no overall slope test. The [QR solver](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Least-squares.md)
preserves coefficient order in the result even when it rearranges the columns internally.

**The formula decides whether there is an intercept.** R and Patsy add one to `y ~ x`. Here you write it.

```csharp
var x3 = Series.Create([1d, 2, 3], name: "x");
var y3 = Series.Create([3d, 4, 5], name: "y");
var line = GeneralizedLinearModel.FitGaussian(Gaussian(y3).On(Intercept + x3)).GetFitOrThrow(); // Intercept 2, slope 1
var throughZero = GeneralizedLinearModel.FitGaussian(Gaussian(y3).On(x3)).GetFitOrThrow();      // Slope 13/7
```

The second line must pass through zero at x = 0, so its slope is different. See [how to translate a formula from R or
Patsy](https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/write-a-formula.html).

## Print a fit

Print the result directly. A successful fit shows the coefficients with their standard errors, tests and 95% intervals.
A failed fit shows a warning with the reason. A formatter for the fit also applies when you print the result.

```csharp
var ages = Series.Create([-3d, -1, 0, 2, 5, 1, -2, 4, 3, -4], name: "age");
var scores = Series.Create([-2d, 1, 3, 6, 14, 2, -4, 9, 11, -9], name: "score");
var line = GeneralizedLinearModel.FitGaussian(Gaussian(scores).On(Intercept + ages));
Console.WriteLine(line);
```

```fsharp
let ages = Series.Create([| -3.; -1.; 0.; 2.; 5.; 1.; -2.; 4.; 3.; -4. |], name = "age")
let scores = Series.Create([| -2.; 1.; 3.; 6.; 14.; 2.; -4.; 9.; 11.; -9. |], name = "score")
let line = GeneralizedLinearModel.FitGaussian(Gaussian(scores).On(Intercept + Effect ages))
Console.WriteLine line
```

```text
Coefficients of a Gaussian fit, on the scale of the response

Term       Estimate  Std. error  Statistic  df    p-value     Lower    Upper
---------  --------  ----------  ---------  --  ---------  --------  -------
Intercept    1.9697    0.634876    3.10249   8  0.0146105  0.505671  3.43372
age         2.26061    0.217761    10.3812   8   < 0.0001   1.75845  2.76276

10 rows, 8 residual degrees of freedom.
Lower and Upper are the limits of a 95% confidence interval.
Tests use a t distribution with 8 degrees of freedom (df).
Standard errors: usual, which assume independent rows and the variance of the model.
Some numbers are rounded to 6 significant digits or to a whole number.
```

- **Other errors.** Print the result of [`WithErrors`](#choose-standard-errors) for the same table with other standard
  errors. The notes name the method.
- **Mixed-effects fits.** A second table has the standard deviations between groups. A Gaussian fit shows its
  [Satterthwaite tests](#small-sample-inference). The first print prepares them, which can take time for a large fit. A
  fit of counts has only estimates and standard errors, because the library has no tests for it. A note names the
  [formula of the standard errors](#standard-errors-for-counts). A warning says if the [fit is singular](#singular-fits)
  or if the [groups separate the answers](#groups-that-separate-the-answers). It also says if the
  [Laplace approximation overestimated](#standard-deviations-that-laplace-overestimates) how much the groups vary.
- **Missing columns.** A column that has no value in any row is left out, and a note or a warning says why. For example,
  the tests of a logistic or Poisson fit have no degrees of freedom. A fit that refuses its tests shows its estimates and
  the reason.
- **Fits from a file.** A [loaded fit](#save-and-load-a-fit) prints the same text, with two exceptions. A binomial
  mixed-effects fit cannot give the warning about separation. A Laplace fit cannot give the one about overestimation.
  Notes say so. `WithErrors` needs the training rows, so fit the model again to use it.
- **A narrow terminal.** To fit the table to the terminal, write it with `ConsoleContentWriter` from
  [Axiotypic.Content](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/src/Axiotypic.Content/README.md).
  Long terms wrap. If that is not enough, it leaves out columns from the middle and says how many.

Each type has `ToContent`, so any writer of that package can write it. To change the digits or the culture, pass options:

```csharp
using Axiotypic.Content;

var text = TextContentWriter.Render(line, new ContentOptions { MaxDigits = 4 });
```

```fsharp
open Axiotypic.Content

let text = TextContentWriter.Render(line, ContentOptions(MaxDigits = 4))
```

## Predict on new rows

Use the first [Gaussian fit](#fit-a-gaussian-model). Transform with the training schema to reuse its centers, scales,
factor levels and interactions.
An offset model needs one new known contribution per row, including an explicit zero when appropriate.

```csharp
ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d], name: "x")];
var rows = fit.Schema.Transform(frame);
var offset = Offset.Fixed([0d]);
double prediction = fit.PredictMean(rows, offset)[0];  // 6
var mean = fit.GetConfidenceIntervals(rows, offset, level: 0.95)[0];
var observation = fit.GetPredictionIntervals(rows, offset, level: 0.95)[0];
```

```fsharp
let frame = DataFrame()
frame.Add(Series.Create([| 2. |], name = "x"))
let rows = fit.Schema.Transform frame
let offset = Offset.Fixed(ReadOnlySpan [| 0. |])
let prediction = fit.PredictMean(rows, offset)[0] // 6
let mean = fit.GetConfidenceIntervals(rows, offset, level = 0.95)[0]
let observation = fit.GetPredictionIntervals(rows, offset, level = 0.95)[0]
```

The confidence interval describes uncertainty about the *average* score at x = 2. The prediction interval describes
one *new* score at that value of x. Both are centered at 6, but an individual score also varies around its mean.
Pointwise coverage applies separately at each x. For example, over repeated samples under the model, about 95% of
the 95% confidence intervals at a fixed x would cover the true mean there.

Both use the residual degrees of freedom and a Student t quantile. At x = 2 the variance of the
estimated mean is 3.5. An independent future observation adds the residual variance, giving 5. Fixed offsets shift both
bounds equally. Interval calculations apply the prediction row to the covariance factor in scaled QR coordinates. This
preserves precision when predictors have large origins.

## Test coefficients and terms

The classical Gaussian tests and intervals assume independent normal errors with the same variance. For unequal
variances or related rows, see [other standard errors](#choose-standard-errors). A *contrast* is a weighted sum of
coefficients. For example, weights [0, 1] select the slope in the first Gaussian example. Add any offset difference
separately when comparing response means.

```csharp
var term = fit.Schema.Term("x");
var contrast = Contrast.ForTerm(term);
var estimate = fit.Estimate(contrast);
var interval = estimate[0].GetConfidenceInterval(level: 0.95);
var test = fit.TTest(contrast.EqualTo([1d]));
var joint = fit.WaldTest(contrast.EqualTo());
var reduced = GeneralizedLinearModel.FitGaussian(spec.Without(term)).GetFitOrThrow();
var comparison = fit.CompareNested(reduced);
```

In F#, `let struct (lower, upper)` unpacks the two limits returned as a .NET value tuple. Use
the `fit` and `spec` from the [first example](#fit-a-gaussian-model).

```fsharp
let term = fit.Schema.Term "x"
let contrast = Contrast.ForTerm term
let estimate = fit.Estimate(contrast)[0]
let struct (lower, upper) = estimate.GetConfidenceInterval(level = 0.95)
let test = fit.TTest(contrast.EqualTo(ReadOnlySpan [| 1. |]))
let joint = fit.WaldTest(contrast.EqualTo())
let reduced = GeneralizedLinearModel.FitGaussian(spec.Without term).GetFitOrThrow()
let comparison = fit.CompareNested reduced // F = 3
```

The t test asks whether the slope could be 1. The joint and nested tests ask whether it could be zero. A p-value is
the probability, assuming the tested hypothesis and the model, of a statistic as extreme as the observed one or more
extreme. A large p-value alone cannot establish that the hypothesis is true.

- `Estimate` returns all linear functions and their joint covariance. Each indexed row provides a marginal two-sided t
  test against zero. `TTest` accepts one nonzero row and a chosen target. Its interval refers to the original estimate.
- `WaldTest` tests independent rows jointly with an F reference distribution. One
  restriction gives the square of the corresponding t statistic. The example gives F = 3
  for the zero slope test and the same result for the nested comparison.
- `WaldTest` throws an `ArgumentException` if a row is a combination of the others. An example is each of four groups
  against the mean of the four, where any three rows give the fourth. If a predictor is far from zero, such as a year or
  a Unix time, rounding can hide whether rows are independent. Subtract an origin from it first, for example with
  `Center.At(2018)`, and compute the contrast weights from the new values. The same is true of mixed-effects fits, with
  or without the Kenward-Roger adjustment, and of the errors that `WithErrors` gives.
- `CompareNested` accepts a strict reduction with the same response and offset objects. It verifies the retained column
  map and encoded row values. Use `Without` to preserve the training rows and transformations. The numerator uses the
  rank difference and the squared norm of the residual difference. `OverallTest` tests all slopes against zero.
- An exact fit with positive residual degrees of freedom has zero estimated error variance.
  `OverallTest` is absent and `WaldTest` and `CompareNested` throw `InvalidOperationException`,
  including for one restriction. Marginal t statistics follow the Statistics convention for zero
  standard error. They are infinite for a nonzero difference and NaN for zero divided by zero.

The solver retains residual and predictor scales through likelihoods, tests and intervals.
`ResidualStandardDeviation` and marginal standard errors can remain finite when squaring them
produces infinity or zero in double precision. Read these errors directly for inference.

### When rounding could change a test

A model without an intercept can have large terms that cancel. Suppose that three groups share a slope over a time
in Unix seconds. The coefficient of a group is then its mean in 1970, about 1.75 billion seconds before the data. If
the response changes by a million residual standard deviations each second, rounding to a `double` moves such a
coefficient by up to an eighth of one standard deviation. The groups can then seem to differ, or to be equal, only
because of rounding.

A Gaussian fit therefore calculates how far rounding of its coefficients could move the fitted values. If that is more
than 0.01 residual standard deviations, it stores the lost digits of each coefficient as a second number. Predictions,
residuals, tests and intervals use both. `Coefficients` still has one `double` for each. In a test that the fit accepts,
rounding changes an estimate by at most about 0.01 of its standard error, and the standard error by at most about 1%.

A second number does not help if the model fits the response exactly, with a coefficient that is not a `double`. For
example, each response is a third of its predictor. All of the residuals are then rounding, and the tests and
intervals throw `InvalidOperationException`.

The fit also checks the columns of its design, whatever the response is. If one column is almost a combination of the
others, rounding changes the standard errors themselves. The rounding error of a `double` is at most about 1.1e-16 of
its value, and the condition number of the design says how much the solver can magnify it. The tests throw the same
exception if the two multiplied together are more than 0.01. `FitGaussian` [refuses most such
designs](#handle-a-failed-fit) before that. The others have several columns that nearly repeat each other, or come from
`FitEstimable` with a smaller tolerance.

Subtract an origin from each predictor that is far from zero, for example with `Center.At(1.75e9)`, and fit the
model again. With an intercept, the solver subtracts origins itself, so this error is rare. If two predictors nearly
repeat each other, keep only one of them. A model with only an intercept has no second number, so if the response is
far from zero, subtract an origin from it. If the model has an offset, the fit does this for its residuals where they
need it, so `CompareNested` can accept the model as the smaller one.

An offset can take digits too. The fit subtracts it from the response, and a `double` near 4.5e15 cannot hold a fraction
that is left. If those digits could move the fitted values by more than 0.01 residual standard deviations, a model with
an intercept puts them back after it subtracts an origin from the response. A model without an intercept adds what they
contribute to its coefficients and residuals. `CompareNested` uses these digits in both fits or in neither. A mixed model
has [a rule of its own](#very-large-offsets).

A large offset can cancel nearly all of a fitted value and leave only its rounding error. So `FittedValues`,
`PredictMean`, a `RegressionPredictor` and the intervals then round only the sum of the two. With an intercept and a
predictor, an offset of 1e18 in every row gives the same means and residuals as no offset, to about the last digit. Other
models have limits:

- **Only an intercept.** `FittedValues` and `Residuals` keep their digits too. But `PredictMean` and a
  `RegressionPredictor` use the coefficient, which is one rounded `double`. Near 1e18 the rounding can be as large as 64,
  and so can the error of the prediction. The intervals throw `InvalidOperationException`. Subtract a common number from
  all offsets, and fit the model again.
- **No intercept.** The coefficients have to cancel the offsets. The means and residuals can be wrong if the offsets are
  more than about 1e24 times as large as the residuals. They can also be wrong if the model fits the response less the
  offset exactly, but a coefficient is not a `double`. If some of the columns add up to a constant, replace one of them
  with an intercept.

Decimal numbers such as 0.1 have no exact `double`, so an offset often takes digits from ordinary data too. That matters
if the model has residual degrees of freedom and fits the response less the offset exactly. The fit then has to guess
whether the lost digits are data or noise. It treats them as noise, and stays exact, if every lost part is both:

- at most eight rounding steps (1.8e-15) of the size of its own response;
- at most 1.5e-8 of the range of the responses, and of the range of the offsets. A range of zero does not count.

`GetCoefficientTest` then gives an infinite t, or `NaN` if the estimate is zero, and an F test throws. This is a rule of
thumb. If real differences are below both limits, and rounding hides all of them, the fit loses them. To keep them,
subtract an origin from the response first.

- The tests of `WithErrors` also compare the movement with their own errors. These can be far smaller than the usual
  ones, for example for a group with little noise. HC2 and HC3 also increase the rounding in a row with a leverage
  near 1.
- `WithErrors` first takes the rounding of the factorization out of the rows and residuals that it uses. HC2 and HC3 need
  this most, because they divide by 1 − h for the leverage h of a row, and h can be near 1. A count fit does not need it.
- `CompareNested` checks both fits. It measures the rounding of the smaller model in residual standard deviations of the
  larger one, so it can refuse a smaller model that fits far worse.
- `RegressionPermutationTest` solves again for each permutation and keeps one number for each coefficient. To keep the
  rounding small, it can [leave out the means](#resampling-tests-with-large-means) of the smaller model. If that model
  has a constant but no intercept, for example one column for each group, the test also measures columns such as Unix
  times from their own origin. Neither changes F. The test then finds the lowest and the highest F that rounding could
  hide. A permutation counts as failed if these do not show whether its F is at least the observed one, or if F could be
  0/0. This is most likely if columns nearly repeat each other. Without a constant, an example is two columns of Unix
  times in milliseconds that are only a few milliseconds apart. A tie can also be undecided if F is very large, such
  as 1e9. A permutation that only exchanges responses between rows with the same predictors is always a tie. The test
  throws if the residuals of the smaller model could be only rounding. An example is decimal numbers on a straight
  line, which a computer rounds one by one.
- `ParametricBootstrapTest` also checks both fits, but not the fits to simulated responses. Those have the same trend
  and the same noise, so rounding changes their statistics as little as the observed one. It also has a limit of its own
  for [large means](#resampling-tests-with-large-means).
- `OverallTest` compares the fitted values and the residuals as a whole, so it can have a result when the other tests
  do not. It throws only if rounding could change its p-value by more than 1% of its size, and the p-value could be
  above 1e-10. In a fit that the other tests refuse, its statistic can be too small.
- `PairsBootstrap` checks each interval on its own, even if the model has an intercept. It first uses one number for
  each coefficient. It then calculates how far each refit is from the estimate, with a second number for each
  coefficient if the refit needs one. If that changes the estimate, its standard error or a limit by more than 0.01
  standard errors, the interval and the replicates come from the more accurate differences. A steep trend can make each
  refit take about three times as long. It throws if rounding could still change a refit by more than 0.01 standard
  errors. It also throws if a BCa interval needs the more accurate differences, but rounding hides whether a refit is
  above or below the estimate, and that could move a limit by as much.
- A loaded fit gives the same result as the original, because the [saved
  file](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/saved-files.md) has what the check needs.

These are not checked:

- **Logistic and Poisson fits.** A count is below 2³¹, which limits the terms. In tests with counts up to 1.5
  billion, rounding changed a statistic by less than 0.005.
- **A target far from zero.** If a target is more than about 1e14 standard errors from zero, then the target, the
  estimate and the responses all have rounding of about 0.01 standard errors or more. Subtract an origin from the
  response to test it.
- **The last digits in `PairsBootstrap`.** If an estimate is more than about 1e14 times its standard error, the interval
  is only a few `double` values wide. The standard error is right, but each limit and replicate is rounded to the nearest
  `double`. If the model fits almost exactly, the standard error only measures rounding.
- **Ties in `PairsBootstrap` with BCa.** BCa counts the refits below the estimate, and counts one that equals it as half.
  Rounding can separate two estimates that would be equal, and that can move a limit even with ordinary data. This is
  most common for the mean of a few decimal responses, because a number such as 0.1 has rounding of its own. In
  simulations with responses in tenths and 999 replicates, it moved a limit by more than 0.01 standard errors in 6% of
  the samples of 6 rows, 3% of those of 10 to 20 rows and fewer than 1% of those of 50 rows. With responses that have
  many digits it was fewer than 1%, mostly with fewer than 12 rows.
- **Estimates.** Coefficients, fitted values and `ResidualStandardDeviation` are always available. If the tests are
  refused, rounding can change the residual standard deviation.

#### Resampling tests with large means

`ParametricBootstrapTest` and the Freedman–Lane scheme of `RegressionPermutationTest` make new responses from the fitted
means of the smaller model. A `double` near 4.5e15 is a whole number, so a mean of that size loses its fraction. The lost
fractions can look like the term that you test, and then the p-value is wrong. An intercept does not prevent this.

F does not depend on the means of the smaller model. So above a limit, both tests leave out the means and the offsets, and
use only the noise or the residuals. They also calculate the observed F again, from the response less the means and the
offsets. It can then differ in its last digits from the F of the fits that you supply.

To decide, they multiply the root of the sum of the squared means by 1.1e-16, the rounding error of a `double`. Offsets
also count. Each test has its own limit:

- **Bootstrap.** The limit is 0.01 residual standard deviations. With 100 rows, a response reaches it at about 9e12
  residual standard deviations from zero. With a million rows, that is about 9e10. Below the limit, rounding of the
  simulated means changes the p-value that it estimates by less than 0.00003. The bootstrap also leaves out the means if
  an observed fit needs a second number.
- **Freedman–Lane.** The limit is 1e-12 residual standard deviations of the larger model. With 100 rows, a response
  reaches it at about 900 of them from zero. It is so low because responses can repeat. Many orders then have the same F,
  and each counts as at least as large as the observed one. Even a small rounding error could break these ties.

The other scheme of `RegressionPermutationTest` permutes the responses themselves. Without an offset, that rounds nothing.
With an offset, it also uses the residuals, above the same limit as Freedman–Lane. Both schemes also use them if the
rounding of the coefficients could move the fitted values of the smaller model by more than that limit.

## Plan a test of a term

`PlannedTermTest` helps you to choose the number of rows before you collect data. **Power** is the chance that the test
of a term is significant if its effect is the one that you assume. The plan is a specification whose response holds the
mean that you expect in each row. For two equal groups and nothing else,
[`PlannedTTest`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics/README.md#power-and-sample-size)
gives the same power with less code. That page also covers the choice of an effect, which matters just as much here.

Suppose that one pupil in three will get a new lesson. Each pupil has an earlier score, and 10 more points in it go with
6 more points now. A gain of 5 points from the lesson would matter. Among pupils with the same earlier score and lesson,
scores have a standard deviation of 8.

```csharp
// One copy of the plan has nine pupils.
double[] scores = [40, 50, 60, 40, 50, 60, 40, 50, 60];
double[] lessons = [1, 1, 1, 0, 0, 0, 0, 0, 0];
double[] means = [.. scores.Zip(lessons, (score, lesson) => 20 + (0.6 * score) + (5 * lesson))];

var earlier = Series.Create(scores, name: "earlier");
var lesson = Series.Create(lessons, name: "lesson");
var plan = Gaussian(Series.Create(means, name: "score")).On(Intercept + earlier + lesson);

var planned = PlannedTermTest.Create(plan, plan.Design.Schema.Term("lesson"), standardDeviation: 8);
double power = planned.GetPower(size: 5);          // 0.489 with 45 pupils
int? copies = planned.FindSize(target: 0.8).Size;  // 11, which is 99 pupils
PlannedTermTestResult result = planned.GetResult(size: 11);
double reached = result.Power;                     // 0.827
double share = result.ExplainedShare;              // 0.080
```

```fsharp
// One copy of the plan has nine pupils.
let scores = [| 40.; 50.; 60.; 40.; 50.; 60.; 40.; 50.; 60. |]
let lessons = [| 1.; 1.; 1.; 0.; 0.; 0.; 0.; 0.; 0. |]
let means = Array.map2 (fun score lesson -> 20. + 0.6 * score + 5. * lesson) scores lessons

let earlier = Series.Create(scores, name = "earlier")
let lesson = Series.Create(lessons, name = "lesson")
let plan = Gaussian(Series.Create(means, name = "score")).On(Intercept + Effect earlier + Effect lesson)

let planned = PlannedTermTest.Create(plan, plan.Design.Schema.Term "lesson", standardDeviation = 8.0)
let power = planned.GetPower 5            // 0.489 with 45 pupils
let copies = planned.FindSize(0.8).Size   // 11, which is 99 pupils
let result = planned.GetResult 11         // Power 0.827, ExplainedShare 0.080
```

A size is a number of copies of the planned rows, so the groups keep their ratio and the scores keep their mix. When the
real scores arrive, analyze them with `CompareNested`, or with `WaldTest` for all the coefficients of the term. Both are
the test that the plan describes.

- **The standard deviation is the one around the mean of a row.** It is smaller than that of all the outcomes together,
  because the predictors explain some of the differences between pupils. The answer depends on it a lot. With 99 pupils,
  the power is 91% if it is 7, and 64% if it is 10.
- **Overlap between predictors costs rows.** Above, pupils with and without the lesson have the same mix of earlier
  scores. Suppose instead that each copy gives the lesson to one pupil with 50 points and two with 60, out of the same
  nine. The test then has to separate the lesson from the earlier score. It needs 144 pupils for the same gain.
- **Expected means can come from coefficients.** Create the specification with any numbers as its response, then replace
  them. The coefficients are in the order of the columns.

  ```csharp
  // These numbers are only a placeholder with one value for each pupil.
  var rows = Gaussian(Series.Create(new double[9], name: "score")).On(Intercept + earlier + lesson);
  var coefficients = rows.Design.Schema.BindCoefficients([20, 0.6, 5]);
  var fromCoefficients = rows.WithResponse(Response.Gaussian(rows.PredictMean(coefficients)));
  ```

  ```fsharp
  // These numbers are only a placeholder with one value for each pupil.
  let blank = Series.Create(Array.zeroCreate<float> 9, name = "score")
  let rows = Gaussian(blank).On(Intercept + Effect earlier + Effect lesson)
  let coefficients = rows.Design.Schema.BindCoefficients(ReadOnlySpan [| 20.; 0.6; 5. |])
  let fromCoefficients = rows.WithResponse(Response.Gaussian(ReadOnlySpan(rows.PredictMean coefficients)))
  ```

- **The model must be able to give the means.** `Create` throws an `ArgumentException` if it cannot, for example if the
  gain depends on the earlier score but the model has no interaction. The test would count the difference as noise.
- **A term with one coefficient has two more results.** `WrongSignRate` and `Exaggeration` describe [what a small study
  can get wrong](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics/README.md#what-a-small-study-can-get-wrong).

`ExplainedShare` is the share of the variation that the term explains, out of what the other terms leave. Other names
are partial η² and partial R². Cohen's f² is the share divided by one minus the share. `Create` does not take f² as an
input, because it hides the rows, the standard deviation and the effect that it was calculated from.

The power is exact for independent normal errors with one standard deviation, and for the values of the predictors that
you plan. If you cannot choose those values, the real ones will differ and so will the power. Try several plausible
sets.

## Choose standard errors

A standard error estimates how much an estimate would vary across repeated samples. The usual calculation assumes
independent rows and the variance specified by the model. When these assumptions fail, intervals can be too narrow
and tests can reject a true hypothesis too often. `WithErrors` keeps the coefficients and changes how you estimate
their uncertainty.

| Your rows | Method | Name in the results |
| --- | --- | --- |
| Independent, with the variance specified by the model | Use the fit itself | Usual |
| Independent, but some vary more than others, such as large customers | `ErrorMethod.UnequalVariance()` | `HC3` |
| In groups that share something, such as visits by one patient or pupils of one school | `ErrorMethod.Groups(keys)` | `Groups` |
| One for each month, quarter or other period, in order | `ErrorMethod.NearbyPeriods(periods)` | `Equal-weighted cosine` |

```csharp
var ages = Series.Create([-3d, -1, 0, 2, 5, 1, -2, 4, 3, -4], name: "age");
var scores = Series.Create([-2d, 1, 3, 6, 14, 2, -4, 9, 11, -9], name: "score");
var schools = Series.Create(["A", "A", "B", "B", "C", "C", "D", "D", "E", "E"], name: "school");
var line = GeneralizedLinearModel.FitGaussian(Gaussian(scores).On(Intercept + ages)).GetFitOrThrow();

var robust = line.WithErrors(ErrorMethod.UnequalVariance());
var ageTest = robust.GetCoefficientTest(1);
var (low, high) = ageTest.GetConfidenceInterval(level: 0.95);
var method = ageTest.Method;                                      // "HC3"

var bySchool = line.WithErrors(ErrorMethod.Groups(schools));
var table = bySchool.ToDataFrame();                               // its "method" column says "Groups"
```

In F#, reuse `line` from [Print a fit](#print-a-fit). Each pair of scores comes from one school. With five
schools, the grouped test has four degrees of freedom.

```fsharp
let keys = [| "A"; "A"; "B"; "B"; "C"; "C"; "D"; "D"; "E"; "E" |]
let schools = Series.Create(keys, name = "school")
let fittedLine = line.GetFitOrThrow()
let robust = fittedLine.WithErrors(ErrorMethod.UnequalVariance())
let struct (low, high) = robust.GetCoefficientTest(1).GetConfidenceInterval(level = 0.95)
let bySchool = fittedLine.WithErrors(ErrorMethod.Groups schools)
let table = bySchool.ToDataFrame()
```

Run the [StandardErrors sample](https://github.com/axiotypic/axiotypic-dotnet/tree/main/numerics/samples/StandardErrors)
in C# or F# to compare the intervals of the first three methods for the same slope.

The result also has `Covariance`, `Estimate`, `TTest` and `WaldTest`, and `GetConfidenceIntervals` for the means of a
Gaussian fit. It takes the errors and the degrees of freedom from one method, so the two cannot be mixed. The fit itself
never changes its errors. There are no prediction intervals, because these methods do not say how much a new row varies.

A committed [simulation](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/RobustErrorSimulationTests.cs)
counts how often a 95% interval holds the true slope, in 10,000 sets of data. So does
[another](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/CosineErrorSimulationTests.cs)
for months:

| Data | Usual errors | Chosen method |
| --- | ---: | ---: |
| 50 rows whose standard deviation grows with the square of the predictor | 88% | 94% with `HC3` |
| 40 groups of 10 rows, with a correlation of 0.5 in a group | 60% | 93% with `Groups` |
| 10 groups of 10 rows, with the same correlation | 58% | 88% with `Groups` |
| 10 groups, one of 55 rows and nine of 5, with the same correlation | 53% | 81% with `Groups` |
| 6 groups of 10 rows, with the same correlation | 56% | 84% with `Groups` |
| 40 groups, one of 400 rows and 39 of 1, with the same correlation | 50% | 64% with `Groups` |
| 120 months, with a correlation of 0.8 between neighboring months in the predictor and in the errors | 65% | 90% with `Equal-weighted cosine` |

### Unequal variance

- **Variants.** A fit pulls itself toward each row, so residuals can understate the noise. The pull is the
  leverage of the row, `h`. `HC0` does not correct for it. `HC1` multiplies each square by n / (n − p), for p
  coefficients. `HC2` divides each square by 1 − h, and `HC3` by (1 − h)².
- **Default.** `HC3` usually gives the widest intervals of the four, the safer mistake with few rows. It is also the
  default of `vcovHC` in R's [sandwich](https://zeileis.codeberg.page/sandwich/). With many rows and no large
  leverage, the four methods usually give similar answers.
- **A leverage of 1.** The fit then always passes through the row, whatever its value. `HC2` and `HC3` would divide by
  zero, so they throw `InvalidOperationException` and name the row. This applies from 1 − 1.5e-8, because rounding can
  hide a leverage of 1. sandwich warns from the same value. `HC0` and `HC1` still give a covariance matrix but refuse
  the test for a coefficient that depends on this row alone.
- **Reference.** Tests use a t distribution with n − p degrees of freedom for a Gaussian fit, and a normal distribution
  for a logistic or Poisson fit.

### Groups of rows

- **Correction.** For G groups and n rows, the variance is multiplied by G / (G − 1), and for a Gaussian fit by
  (n − 1) / (n − p) as well. Both are the defaults of `vcovCL` in sandwich.
- **Degrees of freedom.** Tests use a t distribution with G − 1 degrees of freedom, or n − p if that is fewer. A joint
  test uses an F distribution with the same number. In R, `coeftest` of the lmtest package uses n − p for `lm` and a normal
  distribution for `glm`, unless you pass `df`. Its intervals are then shorter. For a logistic or Poisson fit, a 95%
  interval here is 15% wider with 10 groups and 4% wider with 30.
- **Few groups.** The intervals are still too short, as the table shows for six and for ten groups. Groups of very
  different sizes make it worse.
- **One large group.** `DegreesOfFreedom` counts the groups and does not show how much each one matters. With one group
  of 400 rows among 39 single rows it is 39, and yet the interval held the slope in only 64% of cases. Look at
  the sizes of your groups. If a few hold most of the rows, do not trust the interval.
- **A predictor that changes only between groups,** such as the size of a school. More rows in each group add little,
  and one large group can settle most of the estimate. It then rests on fewer groups than G − 1 suggests. Every group in
  the table is of this kind.
- **A category that one group has.** If one school alone had a treatment, its rows cannot show how much schools vary.
  An error that rests on it alone is refused. The difference from the other schools still has an error, but it is
  far too small.
- **Limits.** One group is refused. A joint test needs more groups than restrictions.

### Nearby periods

If income is high this month for a reason that the model does not know, it is often high next month too. Each month then
tells you less than a new, independent row would. If the predictor also drifts slowly, the usual interval for its
slope is far too short.

```csharp
DateTime[] dates = [.. Enumerable.Range(0, 10).Select(i => new DateTime(2024, 1, 1).AddMonths(i))];
var months = PeriodSequence.Create(dates, ResamplingFrequency.Monthly);
var overTime = line.WithErrors(ErrorMethod.NearbyPeriods(months));
var drift = overTime.GetCoefficientTest(1);
```

```fsharp
let months = PeriodSequence.Create(ReadOnlySpan dates, ResamplingFrequency.Monthly)
let drift = line.WithErrors(ErrorMethod.NearbyPeriods months).GetCoefficientTest 1
```

- **Order.** The method depends on the order of the rows. With the months of the simulation in a random order, the
  interval held the slope in only 67% of cases. `PeriodSequence.Create` therefore throws `ArgumentException` if a row is
  out of order, or skips or repeats a period, and names the row. A fit needs complete rows and never drops one itself, so
  you may have dropped an empty March. February and April are then neighbors, and the method is not valid. Drop the same
  row from the dates, and the gap is found. The periods are those of
  [Resampler](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md#resampling).
- **Method.** It compares the residuals with slow waves, one for each of v cosine terms, and gives each wave the same
  weight. For n rows, v is 0.4 n^(2/3) rounded down, and tests use a t distribution with v degrees of freedom. For 120
  months, v is 9. Both follow [Lazarus, Lewis, Stock and Watson (2018)](https://doi.org/10.1080/07350015.2018.1506926).
- **Several coefficients.** `WaldTest` multiplies the F statistic by (v − q + 1) / v for q restrictions, and compares it
  with an F distribution with q and v − q + 1 degrees of freedom. `Scaling` holds the factor. For two coefficients
  and independent months, this test kept the true values in 95% of simulated cases, and 93% without the correction. With
  a correlation of 0.8 between neighboring months, it kept them in only 88%, less than a test of one coefficient. A test
  of more than v restrictions is refused.
- **Short series.** Fewer than 4 rows are refused. From 4 to 11 rows give one term, and a 95% interval is then 12.7
  standard errors on each side. A slope of 2 with a standard error of 0.5 gets an interval from −4.4 to 8.4. From 12 to
  20 rows give two terms and 4.3 standard errors. `DegreesOfFreedom` is the number of terms, in each result and in the
  table. These intervals are honest about how little a short history says, and are seldom useful.
- **Still too short.** Even with 120 months, the interval held the slope in 90% of cases and not 95%. With a
  correlation of 0.95 between neighboring months it held 78%, and with 60 months and a correlation of 0.8 it held
  88%. Treat a result near the limit as unsettled.

These methods treat a row of a binomial fit, with all its trials, as one observation. `GeneralizedLinearModel` has
no row weights. It never drops a dependent column, so a fit that exists has an estimate for every coefficient. An
[`EstimableFit`](#estimate-contrasts-of-an-aliased-design) has no `WithErrors`. To use one of these methods on an
aliased design, leave out the columns that repeat others and fit it again. A difference between groups does not depend
on which column you leave out. Mixed-effects fits have [methods of their own](#small-sample-inference).

R's sandwich agrees with each variant and with groups, for Gaussian, logistic and Poisson fits, with an
offset and without an intercept. The
[script and the values](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/README.md)
are in the repository. A
[separate script](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/cosine_errors.py)
with SciPy agrees on the cosine method for the same kinds of fit.

## Fit logistic regression

Supply successes and the number of trials. `Bernoulli(y)` is shorthand for one trial per row. The response and any
offsets follow the same row order as the predictors. For a success probability p, the odds are `p / (1 − p)`. A
probability of 0.75 gives odds of 3, or three successes per failure on average. Logistic regression models the
natural logarithm of these odds, so a difference in log odds becomes an odds ratio when exponentiated.

```csharp
var age = Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age");
var group = Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"],
    name: "group", categories: new CategorySet<string>(["A", "B", "C"]));
var hits = Series.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "hits");
var counts = Binomial(hits, 10).On(Intercept + Continuous(age, Center.Mean) * Categorical(group));
var full = GeneralizedLinearModel.Fit(counts).GetFitOrThrow();

var slopes = full.Schema.Interaction("age", "group");
var wald = full.WaldTest(Contrast.ForTerm(slopes).EqualTo());
var smaller = GeneralizedLinearModel.Fit(counts.Without(slopes)).GetFitOrThrow();
var lr = LikelihoodRatioTest.Compare(smaller, full);
var logOddsRatio = full.Estimate(Contrast.Difference(counts.Design, 5, 2))[0];
var oddsRatio = Math.Exp(logOddsRatio.Estimate);
var difference = full.FittedValues[5] - full.FittedValues[2];
```

The F# formula uses `*` to include age, group and their interaction. The interaction lets each group have its
own slope. Removing it gives one slope shared by all three groups. Rows 5 and 2 are B and A at age 12.

```fsharp
let age = Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age")
let levels = CategorySet<string>([| "A"; "B"; "C" |])
let names = [| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |]
let group = Series.Create(names, name = "group", categories = levels)
let hits = Series.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "hits")
let centered = Continuous(age, center = Center.Mean)
let counts = Binomial(hits, 10).On(Intercept + centered * Effect group)
let full = GeneralizedLinearModel.FitBinomial(counts).GetFitOrThrow()

let slopes = full.Schema.Interaction("age", "group")
let smaller = GeneralizedLinearModel.Fit(counts.Without slopes).GetFitOrThrow()
let lr = LikelihoodRatioTest.Compare(smaller, full)
let logOddsRatio = full.Estimate(Contrast.Difference(counts.Design, 5, 2))[0]
let oddsRatio = exp logOddsRatio.Estimate
let difference = full.FittedValues[5] - full.FittedValues[2]
```

Each row contributes one binomial observation. The full and reduced ranks are 6 and 4. Offsets add to log odds.
`FittedValues` and `PredictMean` give probabilities per trial and `Residuals` gives the observed proportion less that
probability. A row without trials has no proportion, so a fit throws `ArgumentException` with its row number. Multiply
predictions by fresh denominators for expected counts.

For binomial and Poisson models, `FittedValues` uses the solver's linear predictors. `PredictMean` uses the reported
coefficients, as does an exported predictor. On the training rows these can differ when rounding the coefficients
loses digits, especially if a predictor varies little about a large value. In a model with an intercept, center such
predictors before fitting.

At age 12, the fitted probability is 0.7 for B and about 0.403 for A. The observed proportion for A is 4/10. The model
uses all three ages to fit each group's trend in log odds, so the fitted value can differ from the observed one. The
probability difference is about 0.297, or 29.7 percentage points. With equal offsets, exponentiating the contrast gives
an odds ratio of about 3.45.

The [solver](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Regression/CountSolver.cs)
uses iteratively reweighted least squares. It divides each nonzero column by a power of two so its largest absolute
entry is at least 1 and less than 2. It then uses a [singular value decomposition
(SVD)](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md) and works in the coordinates
of the left singular vectors. This preserves precision when predictors have large origins, such as calendar years, or
are strongly correlated. The start is a projection of finite empirical logits after subtracting offsets.

Each iteration factors the square-root weighted design by SVD, solves for a change in coefficients and halves the step
if deviance increases by more than rounding can explain. The default relative rank threshold is the larger matrix
dimension times machine epsilon. A singular original design fails before iteration. Loss of numerical rank during
iteration prevents inference.

The time of each iteration grows with the number of rows and the square of the number of coefficients. For a design with
many rows, each SVD [rotates the columns in blocks](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md#singular-value-decomposition)
with matrix products. If predictors are nearly dependent, the first SVD keeps their digits with a slower method. The
later ones factor weighted orthonormal columns, which seldom need it.

Rounding can still prevent a fit in extreme cases. Center predictors whose origin is many millions
of times their spread, and remove the common part of offsets larger than about 1,000.

`FitBinomial(spec, maxIterations: 50, tolerance: 1e-9)` exposes the defaults. Convergence requires
a full step whose largest change in fitted log odds is at most the tolerance. A direction that
improves at least one pure row and worsens no observed outcome indicates
[complete or quasi-complete separation](https://search.r-project.org/CRAN/refmans/detectseparation/html/detect_separation.html).
Moving a predictor further from zero affects this check only through the rounding of its values. A value that is not
whole, such as 2000.1, is stored rounded, so an observation that opposes the direction by no more than that rounding
counts as none. The check uses the scoring directions, so it can miss other separating directions. The iteration limit
or loss of rank can then yield `NotConverged`. Examine the design in either case.

The final weighted SVD yields a covariance factor for the unscaled coefficients. Dispersion is fixed at one. Inference
remains available for a full-rank saturated fit with a finite maximum. Marginal tests and intervals use the standard
normal. Joint Wald tests use a chi-squared reference with one degree of freedom per independent restriction. The nested
comparison uses the reduction in residual deviance and the rank difference. Both tests are asymptotic. Only compare
fits derived from the same response and offsets with matching encoded rows. The log likelihood includes the log binomial
coefficients, so expanding counts to binary observations changes its constant.

### Check against R

The [C# tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/BinomialFitTests.cs)
and the tests of the [logistic regression sample](https://github.com/axiotypic/axiotypic-dotnet/tree/main/numerics/samples/LogisticRegression)
run without R. They compare this example with
[R's glm](https://stat.ethz.ch/R-manual/R-devel/library/stats/html/glm.html).
[A script](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/linear_models.R)
makes the reference values, and
[its guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/README.md)
says how to run it.

Full deviance is 0.01385 and reduced deviance is 0.39653. The joint Wald and likelihood ratio p-values are
0.82390 and 0.82585.

## Check a logistic regression

Use the grouped `counts` specification from [the example above](#fit-logistic-regression). Each row contains ten
trials. The association measures compare individual outcomes, so a success and a failure from the same row tie.
The area under the ROC curve gives such a pair half credit. Leverage and residuals describe a whole row.

```csharp
var logistic = GeneralizedLinearModel.FitBinomial(counts).GetFitOrThrow();
var check = new LogitDiagnostics(logistic);
double area = check.Association.Auc;
double? residual = check.Rows[0].StandardizedPearson;
var predictions = check.Predict(counts.Design, [5, 5, 5, 5, 5, 5, 5, 5, 5]);
double expected = predictions[0].Expected;
var calibration = Calibration.FixedBins(logistic);
var step = CaseDeletion.OneStep(logistic, 0);
var refit = CaseDeletion.Refit(logistic, 0);
```

```fsharp
let check = LogitDiagnostics full
let area = check.Association.Auc
let residual = check.Rows[0].StandardizedPearson
let predictions = check.Predict(counts.Design, ReadOnlySpan (Array.create 9 5))
let expected = predictions[0].Expected
let calibration = Calibration.FixedBins full
let step = CaseDeletion.OneStep(full, 0)
let refit = CaseDeletion.Refit(full, 0)
```

For one trial, omit the trial counts in `Predict`. For new observations, use the fitted schema to encode the rows.
`Extrapolated` flags a value outside the training range of an encoded column. New combinations of values can still
be far from every observation. A missing predictor gives a missing prediction.

`FixedBins` uses tenths by default. A boundary belongs to the interval on its right, with 1 in the last interval.
Every interval has an observed success count and two expected counts. `Fitted` adds the predicted probabilities over
trials. `Midpoint` assigns each trial the midpoint of its interval. Each discrepancy adds the squared difference in
counts divided by the expected count, for successes alone. Empty intervals contribute zero. With few trials per
profile, especially one, a chi-squared test on the row deviances or Pearson residuals can be misleading.

Both deletions omit the entire first row and keep the fitted schema. `CoefficientChanges` and `ProbabilityChanges`
subtract the original values from the values after deletion. The probabilities include the prediction for the omitted
row. Check `Status` first. An exact refit can report separation even when one scoring step gives finite coefficients.
At unit leverage the standardized residuals are null and there is no one-step estimate.

### Rank subsets

Force age into every subset and retain the two best. The intercept stays in every model that started with one.
All columns of a categorical term enter together, and an interaction requires both main effects.

```csharp
Term[] forced = [logistic.Schema.Term("age")];
var exact = SubsetSearch.Exact(counts, forced, keep: 2);
var scores = SubsetSearch.Score(counts, forced);
var working = SubsetSearch.WorkingResponse(logistic, forced, keep: 2);
var best = exact.Ranked[0];
```

```fsharp
let forced = [| full.Schema.Term "age" |]
let exact = SubsetSearch.Exact(counts, forced, keep = 2)
let scores = SubsetSearch.Score(counts, forced)
let working = SubsetSearch.WorkingResponse(full, forced, keep = 2)
let best = exact.Ranked[0]
```

| Method | Ranking | What the method fits |
| --- | --- | --- |
| `Exact` | Smallest AIC | Each subset by maximum likelihood |
| `Score` | Largest efficient score statistic | Only the forced model. Compare additions of the same size. |
| `WorkingResponse` | Smallest Mallows’s Cₚ | Each subset by weighted least squares at the full fit |

`Ranked` lists successes and `Failures` lists the terms and reason for each unsuccessful evaluation. A score needs
no candidate estimates. The working coefficients are a single scoring step and can differ from a refit. Cₚ uses
the binomial dispersion of one unless you supply a common scale. Its sample size counts rows. Keep the grouping
fixed when comparing criteria.

With a limit on the number of results, the working search can skip branches. Removing columns cannot decrease the
weighted residual sum of squares when the weights and response stay fixed. Adding the smallest remaining penalty
therefore gives a lower bound on Cₚ. Pass `useBounds: false` in C# or `useBounds = false` in F# to enumerate every
subset. Searches allow up to 20 optional terms and can grow exponentially.

## Run logistic regression from an analysis plan

An [analysis plan](https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/plan-an-analysis.html)
says what to estimate before anyone sees the data. `WaldLogit.Plan` adds logistic regression to a plan, with each
setting that can change the result. `WaldLogit.Run` fits one study with those settings. This uses the `plan`, `data`
and `request` from that section.

```csharp
plan = plan.WithMethod(WaldLogit.Plan("wald", new CountFitOptions(), 0.95, "B-A-at-12"));

var bound = plan.Bind(data, request);
var result = WaldLogit.Run(bound, "wald");
var run = bound.StartRun();
run.Record(result.Outcome);
var record = run.Finish();

if (record.MethodSucceeded("wald"))
{
    var effect = record.Effect("wald", "B-A-at-12");
    Console.WriteLine($"{effect.Estimate} from {effect.Lower} to {effect.Upper}");
}
else
{
    Console.WriteLine(result.Outcome.Reason);
}
```

```fsharp
let planned = plan.WithMethod(WaldLogit.Plan("wald", CountFitOptions(), 0.95, "B-A-at-12"))

let bound = planned.Bind(data, request)
let result = WaldLogit.Run(bound, "wald")
let run = bound.StartRun()
run.Record result.Outcome
let record = run.Finish()

if record.MethodSucceeded "wald" then
    let effect = record.Effect("wald", "B-A-at-12")
    printfn $"{effect.Estimate} from {effect.Lower} to {effect.Upper}"
else
    printfn $"{result.Outcome.Reason}"
```

Each estimate is a log odds ratio. Its interval is the estimate plus and minus a quantile of the standard normal
distribution times the standard error. The standard error is the detail `standardError` of the effect. The interval is
an approximation, and it can be poor if there are few successes or few failures.

**A study can pass the check of the plan and still have no estimate.** The check asks only whether the rows determine
the estimand. The fit needs a value for every coefficient. A study with no rows in group C can still compare A with B,
but it says nothing about C, so the fit refuses it. Another method of the plan can still run. `Outcome` has one of
these values:

| `Outcome.Status` | Cause | `Fit` |
| --- | --- | --- |
| `Succeeded` | The study has an estimate for each estimand. | The fit |
| `Failed` | The study has no fit. `Outcome.Reason` says why. | The rejection, or null if a row has no trials |
| `Blocked` | The check of the plan blocked the method. | Null |
| `Canceled` | The caller canceled the token. | Null |

If the fit was tried, `Outcome.Details` has the number of `iterations`, and a `fitStatus` that is the name of a
`FitStatus`.

`Run` throws `NotSupportedException` if the plan has a version or a setting of the method that this library does not
know. A later version of the library can write such a plan. The kind of the method is `WaldLogit.Kind`, and its version
is 1. It has these settings:

| Setting | Value |
| --- | --- |
| `level` | The level of each interval, between 0 and 1 |
| `maxIterations` | `CountFitOptions.MaxIterations` |
| `tolerance` | `CountFitOptions.Tolerance` |
| `rankTolerance` | `CountFitOptions.RankTolerance`, left out if it is null |

### Compare a study with its replication

A [replication](https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/replicate-a-study.html)
asks the same question of new, independent data. `FrequentistComparison.Independent` says how much the estimate changed.
It needs only the two saved records, and no rows.

```csharp
var comparison = FrequentistComparison.Independent(original, replication, "wald", "B-A-at-12");
if (comparison.Change is { } change)
{
    Console.WriteLine($"{change.Estimate} from {change.Lower} to {change.Upper}");
}

Console.WriteLine(comparison); // both estimates, the change and each issue
```

```fsharp
let comparison = FrequentistComparison.Independent(original, replication, "wald", "B-A-at-12")

match Option.ofObj comparison.Change with
| Some change -> printfn $"{change.Estimate} from {change.Lower} to {change.Upper}"
| None -> ()

printfn $"{comparison}" // both estimates, the change and each issue
```

The change is the estimate of the replication minus that of the first study. Its variance is the sum of the two
variances. Suppose that the standard errors are 3 and 4. The standard error of the change is then 5, because
3² + 4² = 5². The interval uses the standard normal distribution and the level of the method.

**The interval is right only if the two studies are independent.** Nothing can check that. `Evidence` has the reason that
the person gave for it in the request, so report it with the change.

**An interval that contains zero does not show that the effects are equal.** The studies can also be too small to tell.
Two small studies can differ by a large amount and still give an interval that contains zero.

If `Change` is null, an item of `Issues` with `IsBlocking` says why. The two estimates are still in `OriginalEffect` and
`ReplicationEffect`, if the studies have them.

| Code | What it means |
| --- | --- |
| `NotAReplication` | The second record names no earlier run, or the first record differs from it in study, revision, rows, plan, seed or which methods started. |
| `SuspectedReuse` | The two studies have the same counts. One can be a copy of the other. |
| `PlanChanged` | The two plans differ in something that can change this estimate or its meaning. |
| `EstimateUnavailable` | The method gave no estimate for one of the studies. |
| `EstimateNotComparable` | An estimate is not one that `WaldLogit` gives, or the numbers are too large. |

Two codes can also be notes that do not stop the comparison. `ReuseNotChecked` says that the check can miss a copy.
`PlanChanged` is a note if the plans differ only in their name, in another method or in another estimand. A new prior for
a sampler is an example. `PlanDifferences` lists everything that differs.

The comparison accepts only `WaldLogit`. Small-sample, clustered and bootstrap intervals need other calculations.

## Fit Poisson regression

The [Poisson regression sample](https://github.com/axiotypic/axiotypic-dotnet/tree/main/numerics/samples/PoissonRegression)
shows how to compare event rates in C# and F#.

```csharp
var events = Series.Create([0, 2, 4, 3, 1, 5, 7, 10], name: "events");
var x = Series.Create([-1d, 0, 1, 2, -1, 0, 1, 2], name: "x");
var g = Series.Create([0d, 0, 0, 0, 1, 1, 1, 1], name: "g");
var time = Offset.LogExposure([1d, 2, 1, 1, 1, 2, 2, 1]);
var spec = Poisson(events).On(Intercept + x + g, offset: time);
var group = spec.Design.Schema.Term("g");
var reduced = GeneralizedLinearModel.Fit(spec.Without(group)).GetFitOrThrow();
var score = ScoreTest.Compare(reduced, spec);
var fit = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow();
var ratio = LikelihoodRatioTest.Compare(reduced, fit);
var wald = fit.WaldTest(Contrast.ForTerm(group).EqualTo());
```

In F#, the third coefficient compares group 1 with group 0 at the same x. Exponentiate it to compare rates.

```fsharp
let events = Series.Create([| 0; 2; 4; 3; 1; 5; 7; 10 |], name = "events")
let x = Series.Create([| -1.; 0.; 1.; 2.; -1.; 0.; 1.; 2. |], name = "x")
let g = Series.Create([| 0.; 0.; 0.; 0.; 1.; 1.; 1.; 1. |], name = "g")
let time = Offset.LogExposure(ReadOnlySpan [| 1.; 2.; 1.; 1.; 1.; 2.; 2.; 1. |])
let spec = Poisson(events).On(Intercept + Effect x + Effect g, offset = time)
let group = spec.Design.Schema.Term "g"
let reduced = GeneralizedLinearModel.Fit(spec.Without group).GetFitOrThrow()
let score = ScoreTest.Compare(reduced, spec)
let fit = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow()
let ratio = LikelihoodRatioTest.Compare(reduced, fit)
let rateRatio = exp fit.Coefficients[2]
```

Exposure is the amount of time or opportunity for events to occur. For example, a rate of three calls per hour gives
an expected six calls in two hours. `Offset.LogExposure` takes the original exposures and logs them for you.

The mean count is exposure times exp(Xβ), where Xβ is the sum of predictor values times their coefficients. For a
unit change in x at fixed g, exp(βₓ) is the rate ratio. Supply new positive exposures when predicting. The log link
uses the same iteration controls as logistic regression. Separation can drive the fitted means for some zero counts
toward zero while leaving the fitted means for all positive counts fixed. Poisson dispersion is fixed at one.

Both count fits expose `PearsonResiduals`, `DevianceResiduals` and `Leverage`. The first use count residuals divided by
the fitted standard deviation. Squaring and summing the signed deviance residuals gives the deviance. The leverages are
the diagonal of the final weighted projection matrix. Their sum equals the rank.

Rao's score test evaluates the larger specification at the restricted maximum, so only the smaller fit must have finite
estimates. The full weighted design must have independent columns. The reference is asymptotically chi-squared with
degrees of freedom equal to the rank difference. For 3/10 and 7/10 successes, the binomial score test gives 3.2, the
uncorrected Pearson statistic. The Poisson example gives score 3.57855 and likelihood ratio 3.74234 on one degree of
freedom. The two-sided Wald p-value is 0.06422.

The [C# tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/PoissonFitTests.cs)
compare this example with R's [GLM](https://stat.ethz.ch/R-manual/R-devel/library/stats/html/glm.html) and
[analysis of deviance](https://stat.ethz.ch/R-manual/R-devel/library/stats/html/anova.glm.html).
[The same script](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/linear_models.R)
makes these reference values.

## Give the rows weights

`Glm.Fit` fits the same three models to rows that do not all count the same. Four numbers can go with a row, and each has
its own place:

| Number | Question that it answers | Where to put it |
| --- | --- | --- |
| Trials | How many attempts gave these successes? | `Response.Binomial(successes, trials)` |
| Frequency | How many observations had exactly these values? | `ObservationWeights.Frequency(counts)` |
| Precision | How much smaller is the variance of this row than that of a row with a precision of 1? | `ObservationWeights.Precision(precisions)` |
| Exposure | For how long did you count the events? | `Offset.LogExposure(exposure)` |

In this example each score is the mean of a class. The middle class has twice as many pupils, so its mean has half the
variance.

```csharp
var design = new DesignMatrixBuilder().Intercept().Continuous("hours", [0d, 1, 2]).Build();
var classes = new RegressionSpec(design, Response.Gaussian([1d, 4, 4]), Link.Identity);
var fit = Glm.Fit(GlmSpec.From(classes, ObservationWeights.Precision([1d, 2, 1]))).GetFitOrThrow();

double slope = fit.Coefficients[1];           // 1.5
double? variance = fit.Dispersion;            // 2.25, for a precision of 1
double slopeVariance = fit.Covariance[1, 1];  // 1.125
long df = fit.DegreesOfFreedom;               // 1, from three classes and two coefficients

// Now the same numbers say that two pupils had the middle score, and that there are four pupils.
var pupils = Glm.Fit(GlmSpec.From(classes, ObservationWeights.Frequency([1, 2, 1]))).GetFitOrThrow();
double sameSlope = pupils.Coefficients[1];    // 1.5
double? ofPupils = pupils.Dispersion;         // 1.125
long pupilDf = pupils.DegreesOfFreedom;       // 2
```

```fsharp
let design = DesignMatrixBuilder().Intercept().Continuous("hours", ReadOnlySpan [| 0.; 1.; 2. |]).Build()
let classes = RegressionSpec(design, Response.Gaussian(ReadOnlySpan [| 1.; 4.; 4. |]), Link.Identity)
let precisions = ObservationWeights.Precision(ReadOnlySpan [| 1.; 2.; 1. |])
let fit = Glm.Fit(GlmSpec.From(classes, precisions)).GetFitOrThrow()
let slope = fit.Coefficients[1] // 1.5

let frequencies = ObservationWeights.Frequency(ReadOnlySpan [| 1; 2; 1 |])
let pupils = Glm.Fit(GlmSpec.From(classes, frequencies)).GetFitOrThrow()
let pupilDf = pupils.DegreesOfFreedom // 2
```

Both fits minimize `1 × r₀² + 2 × r₁² + 1 × r₂²`, where r is a residual, so they have the same line. They differ in how
much evidence there is. A precision says how to compare the rows, and there are still three of them. A frequency says
that the row stands for more observations, so the fit has more degrees of freedom and a smaller standard error. **If you
give precisions as frequencies, the standard errors are wrong.** Use `ObservationWeights.Combine(frequency, precision)`
if you have both.

Use a frequency to fit a table of people without a row for each of them:

```csharp
// 30 of 40 treated people recovered, and 20 of 40 others.
var treated = new DesignMatrixBuilder().Intercept().Continuous("treated", [1d, 1, 0, 0]).Build();
var spec = GlmSpec.Create(treated, Response.Bernoulli([1, 0, 1, 0]), MeanLink.Logit, VarianceLaw.Binomial,
    weights: ObservationWeights.Frequency([30, 10, 20, 20]));
var people = Glm.Fit(spec).GetFitOrThrow();
double oddsRatio = Math.Exp(people.Coefficients[1]);  // (30 × 20) / (10 × 20) = 3
```

```fsharp
let treated = DesignMatrixBuilder().Intercept().Continuous("treated", ReadOnlySpan [| 1.; 1.; 0.; 0. |]).Build()
let recovered = Response.Bernoulli(ReadOnlySpan [| 1; 0; 1; 0 |])
let counts = ObservationWeights.Frequency(ReadOnlySpan [| 30; 10; 20; 20 |])
let spec = GlmSpec.Create(treated, recovered, MeanLink.Logit, VarianceLaw.Binomial, weights = counts)
let people = Glm.Fit(spec).GetFitOrThrow()
let oddsRatio = exp people.Coefficients[1] // 3
```

`GlmSpec.Create` names the link and the variance law, which is how the variance depends on the mean. The usual pairs are
`MeanLink.Identity` with `VarianceLaw.Constant`, `Logit` with `Binomial` and `Log` with `Poisson`. Binomial data can also
use `Probit` or `Cloglog`. See [another link or variance law](#choose-another-link-or-variance-law) for more. Any other
pair throws an `ArgumentException`. `GlmSpec.From` takes the pair from a `RegressionSpec`.

The result is one of two types. A failure keeps the model and the reason, with the same meaning as for an
[ordinary fit](#handle-a-failed-fit):

```csharp
var message = Glm.Fit(spec) switch
{
    ExtendedGlmResult.Fitted fitted => $"Deviance {fitted.Fit.Deviance}",
    ExtendedGlmResult.Failure { Error: ExtendedGlmError.Separated } => "There is no finite estimate",
    ExtendedGlmResult.Failure failure => $"No fit: {failure}",
};
```

```fsharp
match Glm.Fit(spec) with
| :? ExtendedGlmResult.Fitted as fitted -> $"Deviance {fitted.Fit.Deviance}"
| :? ExtendedGlmResult.Failure as failure -> $"No fit: {failure}"
| other -> failwith $"Unknown result {other}"
```

- **Without weights.** `Glm.Fit` passes the model to `GeneralizedLinearModel` and gives the same numbers. The property
  `Ordinary` holds that fit, with its tests, intervals, diagnostics and files. It is null for a model with weights. For
  the tests and intervals of such a model, [choose its dispersion](#allow-for-extra-variation).
- **Zero frequency.** Such a row adds nothing to the estimates, but it has a fitted mean. That mean is infinite if it is
  too large for a `double`. The columns must be independent on the other rows.
- **Unit of the precisions.** Only their ratios change the coefficients. In a Gaussian model the dispersion makes up for
  the unit, so the covariance does not depend on it. A count model fixes the dispersion at 1, so there twice the
  precision halves the covariance.
- **Counts with precisions.** A precision changes the variance of a count but does not say which probability distribution
  the count has. So `LogLikelihood` is null, and you cannot use a likelihood ratio, AIC or BIC.
- **Missing weights.** `spec.Missing` lists them with the other missing values, and the fit fails with `MissingData`.

The [C# tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/WeightedGlmTests.cs)
compare frequencies with repeated rows, and precisions with rows multiplied by a square root.
[Another test](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/WeightedReferenceTests.cs)
compares seven weighted fits with a calculation to 50 digits.

## Choose another link or variance law

A generalized linear model has two parts. The **link** turns the mean into a number that is linear in the predictors. The
**variance law** says how the variance of an observation depends on its mean.

| Data | Method | Links |
| --- | --- | --- |
| Successes in a number of trials | `GlmSpec.Create` with `VarianceLaw.Binomial` | `Logit`, `Probit`, `Cloglog` |
| Positive numbers, such as times or costs, that vary more if their mean is larger | `GlmSpec.Gamma` | `Log`, `Identity`, `NegativeReciprocal` or a custom one |
| Waiting times for an event with a constant rate | `GlmSpec.Exponential` | The same |
| Data for which you know only how the variance depends on the mean | `GlmSpec.Quasi` | Any |

In a gamma model the standard deviation is a fixed proportion of the mean. This one asks by what factor a time grows for
each step of a size:

```csharp
var sizes = new DesignMatrixBuilder().Intercept().Continuous("log size", [0d, 1, 2, 3, 4]).Build();
var minutes = Response.Gaussian([2.1, 3.9, 9.5, 14.8, 41]);
var times = Glm.Fit(GlmSpec.Gamma(sizes, minutes, MeanLink.Log)).GetFitOrThrow();
double factor = Math.Exp(times.Coefficients[1]);  // 2.075
double variation = Math.Sqrt(times.Dispersion!.Value);  // 0.137, so the standard deviation is 14% of the mean

// The variance need not follow a named law. Here it is proportional to the mean to the power of 1.5.
var law = VarianceLaw.Custom("power 1.5", mean => Math.Pow(mean, 1.5), lowestMean: 0);
var quasi = Glm.Fit(GlmSpec.Quasi(sizes, minutes, MeanLink.Log, law)).GetFitOrThrow();
double similar = Math.Exp(quasi.Coefficients[1]);  // 2.106
```

```fsharp
let sizes = DesignMatrixBuilder().Intercept().Continuous("log size", ReadOnlySpan [| 0.; 1.; 2.; 3.; 4. |]).Build()
let minutes = Response.Gaussian(ReadOnlySpan [| 2.1; 3.9; 9.5; 14.8; 41. |])
let times = Glm.Fit(GlmSpec.Gamma(sizes, minutes, MeanLink.Log)).GetFitOrThrow()
let factor = exp times.Coefficients[1] // 2.075

let law = VarianceLaw.Custom("power 1.5", (fun mean -> mean ** 1.5), lowestMean = 0.)
let quasi = Glm.Fit(GlmSpec.Quasi(sizes, minutes, MeanLink.Log, law)).GetFitOrThrow()
let similar = exp quasi.Coefficients[1] // 2.106
```

- **The response.** `Response.Gaussian` holds any real numbers. The variance law decides which of them are possible, so
  a gamma model refuses zero.
- **A quasi model.** It says nothing about the probability of an observation, only about its mean and variance.
  `LogLikelihood` is null, so there is no likelihood ratio test, AIC or BIC. The dispersion is always an estimate.
- **Links that allow impossible means.** `Identity` and `NegativeReciprocal` can give a negative mean. The solver takes
  only steps that keep every mean possible. If the best fit has a mean of zero, the result is `NotConverged`. With one of
  these links, a gamma likelihood can have more than one peak, and the solver returns the one that it reaches.
- **Custom functions.** The fit checks that a deviance agrees with its variance law. It cannot check that the parts of a
  custom link agree with each other.
- **Files.** None of these fits can be saved. Only the three ordinary models have a file format.

The [reference tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/ExtendedReferenceTests.cs)
compare 16 fits with a calculation to 50 digits.

## Allow for extra variation

A Poisson model says that the variance of a count equals its mean. Real counts often vary more. For example, they can
come in clusters, or an important predictor can be missing. The estimates are then still useful, but the standard errors
are too small.

The **dispersion** is the factor by which the variance is larger than the law says. `WithDispersion` estimates it from the
residuals and uses it in every standard error, test and interval:

```csharp
var groups = new DesignMatrixBuilder().Intercept().Continuous("group", [0d, 0, 0, 0, 1, 1, 1, 1]).Build();
var visits = GlmSpec.Create(groups, Response.Poisson([12, 31, 18, 7, 25, 48, 19, 36]), MeanLink.Log, VarianceLaw.Poisson);
var model = Glm.Fit(visits).GetFitOrThrow();
double tooSmall = model.WithDispersion(Dispersion.Fixed(1)).GetCoefficientTest(1).PValue;  // 0.00002

var scaled = model.WithDispersion(Dispersion.Pearson);
double dispersion = scaled.Dispersion;                 // 5.71
double pValue = scaled.GetCoefficientTest(1).PValue;   // 0.13
var interval = scaled.GetConfidenceIntervals(groups)[0]; // a mean of 17, from 8.4 to 34.5

// The same question as a comparison of two models.
var smaller = Glm.Fit(visits.Without(groups.Schema.Term("group"))).GetFitOrThrow();
var comparison = scaled.Compare(smaller);              // F = 3.27 on 1 and 6 degrees of freedom, p = 0.12
```

```fsharp
let groups =
    DesignMatrixBuilder().Intercept().Continuous("group", ReadOnlySpan [| 0.; 0.; 0.; 0.; 1.; 1.; 1.; 1. |]).Build()

let counts = Response.Poisson(ReadOnlySpan [| 12; 31; 18; 7; 25; 48; 19; 36 |])
let visits = GlmSpec.Create(groups, counts, MeanLink.Log, VarianceLaw.Poisson)
let scaled = Glm.Fit(visits).GetFitOrThrow().WithDispersion(Dispersion.Pearson)
let dispersion = scaled.Dispersion // 5.71
let pValue = scaled.GetCoefficientTest(1).PValue // 0.13

let smaller = Glm.Fit(visits.Without(groups.Schema.Term "group")).GetFitOrThrow()
let comparison = scaled.Compare smaller // p = 0.12
```

The counts vary almost six times as much as the Poisson law says. With the right standard error, they no longer show a
difference between the two groups.

| Dispersion | How it is found | Tests |
| --- | --- | --- |
| `Dispersion.Pearson` | The squared residuals, each divided by the variance law, over the degrees of freedom. Use this one unless you have a reason not to. | t and F |
| `Dispersion.Deviance` | The deviance over the degrees of freedom. It can be far off if the expected counts are small. | t and F |
| `Dispersion.Fixed(value)` | You know it. | Normal and chi-squared |

- **Compare models with one dispersion.** `Compare` divides the change in deviance by the dispersion of the larger model.
  The smaller fit brings none of its own, so two different values cannot be mixed.
- **Check `Warnings`.** Rows with a single trial cannot show extra variation, because the variance of one trial is fixed
  by its probability. Combine such rows into groups first. Small expected counts make the t and F distributions
  unreliable.
- **When it throws.** There is no estimate without degrees of freedom, or if the fitted means equal the observations. A
  custom variance law without a deviance has no `Compare`. Use `WaldTest`.
- **Exact or approximate.** The tests are exact for a Gaussian model with independent normal errors. All others are
  approximations that need enough data.

The [reference tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/ScaledReferenceTests.cs)
compare ten models with a calculation to 50 digits.

## Find the dose for a response

A dose-response model gives the probability of a response at each dose. `InverseResponse` answers the opposite question.
At which dose do half of the subjects respond, and how uncertain is that dose?

```csharp
double[] doses = [0.5, 1, 2, 4, 8];
var logDoses = new DesignMatrixBuilder().Intercept().Continuous("log dose", Array.ConvertAll(doses, Math.Log)).Build();
var responses = Response.Binomial([1, 4, 9, 15, 19], trials: 20);
var curve = Glm.Fit(GlmSpec.Create(logDoses, responses, MeanLink.Logit, VarianceLaw.Binomial)).GetFitOrThrow();

var line = LinearEstimatePair.From(curve.WithDispersion(Dispersion.Fixed(1)));
double target = MeanLink.Logit.GetPredictor(0.5);
double median = InverseResponse.Estimate(line, target, DoseTransform.Log).Dose;  // 2.15
var set = InverseResponse.Fieller(line, target, line.GetCriticalValue(0.95), DoseTransform.Log);

var report = set.Kind switch
{
    ConfidenceSetKind.Interval => $"from {set.Ranges[0].Lower:F2} to {set.Ranges[0].Upper:F2}",  // from 1.62 to 2.88
    ConfidenceSetKind.All => "the data exclude no dose",
    _ => $"not an interval: {set}",
};
```

```fsharp
let doses = [| 0.5; 1.; 2.; 4.; 8. |]
let logDoses = DesignMatrixBuilder().Intercept().Continuous("log dose", ReadOnlySpan(Array.map log doses)).Build()
let responses = Response.Binomial(ReadOnlySpan [| 1; 4; 9; 15; 19 |], trials = 20)
let curve = Glm.Fit(GlmSpec.Create(logDoses, responses, MeanLink.Logit, VarianceLaw.Binomial)).GetFitOrThrow()

let line = LinearEstimatePair.From(curve.WithDispersion(Dispersion.Fixed 1.))
let target = MeanLink.Logit.GetPredictor 0.5
let median = InverseResponse.Estimate(line, target, DoseTransform.Log).Dose // 2.15
let set = InverseResponse.Fieller(line, target, line.GetCriticalValue 0.95, DoseTransform.Log)

let report =
    match set.Kind with
    | ConfidenceSetKind.Interval -> $"from {set.Ranges[0].Lower:F2} to {set.Ranges[0].Upper:F2}" // from 1.62 to 2.88
    | ConfidenceSetKind.All -> "the data exclude no dose"
    | _ -> $"not an interval: {set}"
```

The dose is a ratio, the distance to the target divided by the slope. There are two ways to describe its uncertainty:

- **`Fieller`** keeps each dose at which a test does not reject the target. If the slope could be zero, the ratio could
  be almost any number, and the set shows that. It can have two separate ranges, or a limit on one side only, or contain
  every dose. **Look at `Kind` before you report an interval.**
- **`Delta`** puts the same distance on each side of the estimate. It is one range even if the slope could be zero, and
  is then misleading. You must say on which scale the distances are equal, because `DoseScale.Transformed` and
  `DoseScale.Original` give different limits. Here they are 1.65 to 2.81 and 1.58 to 2.73. On the original scale, a range
  that would go below the lowest possible dose stops there, and `Kind` is `HalfLine`.

Four things to check:

- **The transform.** `DoseTransform.Log` is the natural logarithm. For another predictor, such as a logarithm to base 10,
  use `DoseTransform.Custom`.
- **The target.** It is on the scale of the link, so get it from `GetPredictor`. A probability of 0 or 1 has no target.
- **Extrapolation.** `IsExtrapolated` is true if the estimate is outside the doses in the data. The limits can also be
  outside them. There the result depends on the shape of the curve, which the data cannot confirm.
- **Other predictors.** Give two contrasts to `LinearEstimatePair.From` to say for which group you want the dose. The
  constructor takes published estimates and variances instead of a fit.

The [reference tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/InverseReferenceTests.cs)
compare ten sets with a search for the doses at which the test changes its decision.

## Fit correlated observations

Use `GeneralizedLeastSquares.Fit` when you have a covariance matrix for Gaussian errors. Give the observations and
the covariance their own row identifiers in order. They must match exactly. The matrix must be symmetric and positive
definite. You can reuse it for another model on the same observations.

Here the first two errors share a component of variance one. Subtracting the first row from the second leaves three
independent errors of variance one. The slope changes from 1.5 for ordinary least squares to 7/3.

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1, 2]).Build();
var spec = new RegressionSpec(design, Response.Gaussian([1d, 5, 4]), Link.Identity);
var matrix = new NumericMatrix<double>([1, 1, 0, 1, 2, 0, 0, 0, 1], 3, 3);
var errors = new ObservationCovariance([4, 6, 9], matrix.AsReadOnlyTensorSpan());
var fit = GeneralizedLeastSquares.Fit(spec, [4, 6, 9], errors, CovarianceScale.Known).GetFitOrThrow();
var means = fit.MeanCovariance(design);
var predictions = fit.PredictiveCovariance(design, [4, 6, 9], errors);
Console.WriteLine($"{means[1, 1]:F1} {predictions[1, 1]:F1}"); // 0.5 2.5
```

```fsharp
open System
open Axiotypic.Numerics.LinearAlgebra
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression

let design = DesignMatrixBuilder().Intercept().Continuous("x", ReadOnlySpan [| 0.; 1.; 2. |]).Build()
let spec = RegressionSpec(design, Response.Gaussian(ReadOnlySpan [| 1.; 5.; 4. |]), Link.Identity)
let matrix = NumericMatrix<float>([| 1.; 1.; 0.; 1.; 2.; 0.; 0.; 0.; 1. |], 3, 3)
let errors = ObservationCovariance(ReadOnlySpan [| 4; 6; 9 |], matrix.AsReadOnlyTensorSpan())
let ids = [| 4; 6; 9 |]
let fit = GeneralizedLeastSquares.Fit(spec, ReadOnlySpan ids, errors, CovarianceScale.Known).GetFitOrThrow()
let means = fit.MeanCovariance(design)
let predictions = fit.PredictiveCovariance(design, ReadOnlySpan ids, errors)
printfn $"%.1f{means[1, 1]} %.1f{predictions[1, 1]}" // 0.5 2.5
```

`Residuals` are in the original units. `WhitenedResiduals` use the same Cholesky solve as the adjusted response and
design. With `CovarianceScale.Known`, the multiplier of the covariance is one. With `CovarianceScale.Estimated`,
the fit estimates it by the sum of squares of the whitened residuals per residual degree of freedom, here 25/6.
That needs more observations than coefficients. A small multiplier can round to zero in `Dispersion`. The covariance
calculations keep its scale separately.

`MeanCovariance` accounts for estimating the coefficients. `PredictiveCovariance` adds the error covariance of a new
sample independent of the training sample, here a repeat at the same predictor values. Supply the new covariance
under the same scale convention. A fixed offset adds no uncertainty.

## Bootstrap a nested test

Use the reduced and full fits from the Poisson example above. The same entry point accepts two
Gaussian fits or two binomial fits. Construct the smaller specification with `Without`.

```csharp
var test = ParametricBootstrapTest.Compare(reduced, fit, replicates: 999, seed: 17);
Console.WriteLine(test);
```

In F#, the `UL` suffix gives the seed type `uint64`.

```fsharp
let test = ParametricBootstrapTest.Compare(reduced, fit, replicates = 999, seed = 17UL)
printfn "%O" test
```

Under the null, draw one response vector from the reduced fit and refit both models to it with
the default solver controls. `RegressionSpec.WithResponse` retains the design, original column
indices and offsets of a complete specification. Each group's trial count stays fixed. Poisson
fitted counts already include exposure. Gaussian draws use the reduced residual standard deviation. If the Gaussian means
are [very large](#resampling-tests-with-large-means), the draws are the noise alone and `NoiseOnly` is true.

The statistic is the nested F for Gaussian responses and the likelihood-ratio deviance difference for counts. For
B replicates the upper-tail estimate is (1 + extreme) / (B + 1). Statistics within 1e-8 × max(1, observed) of the
observed one [count as ties](#ties-between-statistics). The null model uses estimated parameters, so this is a bootstrap
approximation. See Davison and Hinkley, *Bootstrap Methods and their Application* (1997), chapter 4.

Inspect `Replicates[i]` for the statistic and both refit statuses. A null status indicates that no fit
was returned. Any failed simulation, refit or comparison makes `PValue` NaN. The bounds classify all
failures as non-extreme or extreme and describe sensitivity to missing results. They are not confidence
intervals. In particular, separation can be frequent with small binomial groups.

Replicate i uses Philox child i with the user seed in the low 64 bits and 0x42535450 in the high
32 bits. Set `maxDegreeOfParallelism: 1` for serial replay. Cancellation aborts the test.

## Pairs bootstrap intervals

Use this when the independent sampling units are entire rows. A resampled binomial row carries both successes and
trials. A Poisson row carries its exposure. All rows keep their predictors, offsets and response together. For repeated
measurements on a participant, resampling individual visits would break the dependence within participants. For one row
in each month, use [blocks](#block-bootstrap-intervals).

Consider two groups with 12 independent counts each and equal exposure. The group coefficient
estimates the log rate ratio.

```csharp
var groupCounts = Series.Create([2, 1, 3, 4, 2, 1, 5, 2, 3, 4, 2, 1,
                            4, 5, 3, 6, 4, 3, 2, 7, 5, 4, 3, 6], name: "events");
var treated = Series.Create([0d, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                             1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1], name: "treated");
var rates = GeneralizedLinearModel.FitPoisson(Poisson(groupCounts).On(Intercept + treated)).GetFitOrThrow();
var pairs = PairsBootstrap.ConfidenceIntervals(rates, replicates: 1999, seed: 173,
    contrast: Contrast.ForTerm(rates.Schema.Term("treated")));
Console.WriteLine(pairs);
```

```fsharp
let values =
    [| 2; 1; 3; 4; 2; 1; 5; 2; 3; 4; 2; 1
       4; 5; 3; 6; 4; 3; 2; 7; 5; 4; 3; 6 |]
let groupCounts = Series.Create(values, name = "events")
let treated = Series.Create(Array.init 24 (fun i -> if i < 12 then 0. else 1.), name = "treated")
let spec = Poisson(groupCounts).On(Intercept + Effect treated)
let rates = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow()
let effect = Contrast.ForTerm(rates.Schema.Term "treated")
let pairs = PairsBootstrap.ConfidenceIntervals(rates, 1999, 173UL, contrast = effect)
printfn "%O" pairs
```

The estimated log rate ratio is 0.550 with a 95% pairs interval of [0.217, 0.916].

Omit `contrast` to obtain one interval per coefficient. Supply a stacked contrast to evaluate several linear
combinations on each refit. Limits are marginal and on the coefficient scale. For the Poisson example, exponentiate
the group estimate and both limits to report a rate ratio. Each replicate draws n rows with replacement and refits once
using the default solver controls. The original centers, scales, category levels and coding stay fixed, so the contrast
keeps the same meaning. See Efron and Tibshirani, *An Introduction to the Bootstrap* (1993), chapters 9 and 14.

If a refit fails, the intervals have no limits. A sample can leave out the only rows in which a predictor differs, or
differs enough for its size. The refit is then `RankDeficient`, although the fit to all the rows is not.

The default is a two-sided 95% percentile interval. Use `level`, `alternative` and `method` as in
[Statistics](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics/README.md#bootstrap-jackknife-and-permutation-tests).
The basic interval reflects the quantiles about the estimate. BCa also needs n delete-one refits and may
have undefined limits if the acceleration cannot be estimated.

The earlier eight-row Poisson example illustrates a limitation. With the same seed and 1,999 replicates, some samples
lose a group or exhibit separation. Inspect `Replicates[i].Status` and `Succeeded`. A failed replicate stays in its slot
and makes the standard error and limits NaN. A failed `Jackknife[i]` invalidates only the BCa limits. Check `Failed` and
`FailedJackknife` before reporting results.

Frequent failures make pairs intervals unreliable. Dropping failed samples would condition on
estimability. Reconsider the design and sample size. If a large-sample approximation is justified,
`fit.Estimate(Contrast.ForTerm(group))[0]` gives a Wald interval on the original fit.

Philox child i uses the seed in the low 64 bits and 0x50414952 in the high 32 bits.
Use `maxDegreeOfParallelism: 1` for serial replay. Cancellation aborts the calculation.

## Block bootstrap intervals

If each row is a month, a sample of single rows breaks the link between neighbors, and the intervals are too short. The
block bootstrap draws runs of neighboring rows and refits the model to them. Like the
[cosine method](#nearby-periods), it takes a Gaussian, logistic or Poisson fit.

```csharp
var blockIntervals = BlockBootstrap.ConfidenceIntervals(line, months, blockLength: 3, replicates: 1999, seed: 236);
var slopeInterval = blockIntervals.Intervals[1];
Console.WriteLine($"{blockIntervals.Method}, {blockIntervals.Failed} failed refits");
```

```fsharp
let blocks = BlockBootstrap.ConfidenceIntervals(line, months, blockLength = 3, replicates = 1999, seed = 236UL)
let slope = blocks.Intervals[1]
```

- **Blocks.** Each block starts at a random row. After the last row it continues with the first, so every row is equally
  likely to be drawn. This is called a circular block bootstrap. The last block is cut to give n rows.
- **Length.** You choose it, and there is no default. A block must be long enough that rows a block apart hardly
  depend on each other, and short enough to leave many blocks. For a correlation of 0.8 between neighbors, rows
  10 apart still have a correlation of 0.11. Try a few lengths, and distrust a result that changes with them. At least
  two blocks must fit.
- **Intervals.** Percentile is the default, and basic is the other choice. Both are marginal, and use the quantiles of the
  refits. BCa is refused, because it leaves out single rows.
- **Result.** In the simulation of [120 dependent months](#choose-standard-errors), blocks of ten held the true slope in
  87% of 1,000 cases, and the usual errors in 65%. That is still less than 95%. Prefer the cosine method for a
  coefficient. It is faster, needs no length and did at least as well.
- **Rounding.** The [checks of the pairs bootstrap](#when-rounding-could-change-a-test) apply here too. A refit gets a more
  accurate calculation if it needs one, and an interval that rounding could still change is refused.
- **Order.** `months` is a `PeriodSequence`, so rows that are out of order, or skip or repeat a period, are refused.
- **Replay.** Philox child i uses the seed in the low 64 bits and 0x424C4F4B in the high 32 bits. In code that is
  `PhiloxStreams.Create(seed, RandomStreamOperation.RegressionBlockBootstrap, job: i)`. The draws do not depend on the
  number of threads. Cancellation aborts the calculation. `Failed`, `Replicates` and failed refits work as for the pairs
  bootstrap.

## Permutation tests of nested models

Use `RegressionPermutationTest.Compare` when the design makes rows exchangeable under the null hypothesis. For example,
suppose six independent participants were randomly allocated to two equal groups and the outcome is binary.

```csharp
var assignment = new DesignMatrixBuilder().Intercept()
    .Continuous("treated", [0d, 0, 0, 1, 1, 1]).Build();
var binary = new RegressionSpec(assignment, Response.Bernoulli([0, 0, 0, 1, 1, 1]), Link.Logit);
var control = GeneralizedLinearModel.Fit(binary.Without(assignment.Schema.Term("treated"))).GetFitOrThrow();
var test = RegressionPermutationTest.Compare(control, binary, permutations: 999, seed: 17);
Console.WriteLine(test);
```

```fsharp
let treated = Series.Create([| 0.; 0.; 0.; 1.; 1.; 1. |], name = "treated")
let outcomes = Series.Create([| 0; 0; 0; 1; 1; 1 |], name = "outcome")
let binary = Binomial(outcomes, 1).On(Intercept + Effect treated)
let nullSpec = binary.Without(binary.Design.Schema.Term "treated")
let control = GeneralizedLinearModel.Fit(nullSpec).GetFitOrThrow()
let test = RegressionPermutationTest.Compare(control, binary, permutations = 999, seed = 17UL)
printfn "%O" test
```

The full logistic fit separates. The score statistic still exists because only the reduced
fit needs finite estimates. The observed score is 6. Of 720 possible row orders, 72 give a
score at least that large, so p = 0.100. Repeated outcomes keep their multiplicity.

If you have already fitted the full model, pass `fit.Specification`.

Choose the permutation scheme from the study design.

- **Exchangeable responses** (default) shuffle entire outcomes within each block. Supply `blocks: [0, 1, 2, 0, 1, 2]`
  for three matched pairs or omit the argument for one block. Within each block the reduced predictors, offsets
  including log exposures, and binomial trial counts must match exactly. The caller must still establish
  exchangeability. For example, dependence between observations may invalidate an unrestricted shuffle.
- **Freedman–Lane** (`scheme: PermutationScheme.FreedmanLane`) is available for Gaussian regression with nuisance
  predictors. It shuffles reduced-model residuals within blocks, restores the fitted null means including offsets,
  and refits both models. If the means are [large](#resampling-tests-with-large-means), it does not restore them. This
  requires exchangeable errors within blocks. With nuisance predictors the inference is generally approximate even after
  enumerating every permutation. See [Winkler et al. (2014)](https://doi.org/10.1016/j.neuroimage.2014.01.060).

Gaussian comparisons use the partial F statistic. Both schemes permute only the response, so the reduced and full
designs are factored once and each permuted response is solved against them. The residuals match those of a fresh
fit. A perfect full fit with positive residual variation under the null gives positive infinity. We treat a full
residual norm within eight machine epsilons of zero relative to the reduced norm as perfect. If the reduced residual
norm is zero, the comparison is undefined. Rounding can leave a longer residual in a perfect fit. If it could explain all
of the residuals of a permutation, that [comparison fails](#when-rounding-could-change-a-test).

Binomial and Poisson comparisons use Rao's score statistic. The null fit and information matrix stay fixed under the
allowed shuffles. With an intercept the score calculation removes common predictor offsets before scaling. Without an
intercept, shifting a predictor changes the model, and a large origin relative to its spread can obscure ties.

`IsExact` reports exhaustive enumeration when the product of the block factorials fits the budget. The identity comes
first and the p-value is the fraction in the upper tail. Otherwise each permutation uses an independent Philox child,
with 0x5045524D in the high seed word. Use `maxDegreeOfParallelism: 1` to replay serially. The Monte Carlo p-value
is (extreme + 1) / (permutations + 1), following [Phipson and Smyth (2010)](https://doi.org/10.2202/1544-6115.1585).
Statistics within 1e-10 × max(1, observed) of the observed one count as ties, and so as extreme. Failed comparisons
stay in `Statistics` as NaN and make `PValue` NaN. Inspect `Failed`, `LowerBound` and `UpperBound`. The bounds are the
p-values if none or all of the failed comparisons were extreme.

Pass `cancellationToken` to `Compare` to stop a running test. Before computing the observed statistic, `Compare`
checks the token at the first row and every 256 rows thereafter while grouping rows by label. It checks before
examining each group, including a group of one. For response permutations, it starts a new count for validation
and checks at the same interval across blocks. It checks again at the end of preparation. A copy of the labels or
of one block's row indices can finish before the next check.

Each worker checks before every 256th swap in a permutation, counting across blocks, and before computing the
statistic. A solve or score calculation already in progress can finish. The call waits for all workers and throws
`OperationCanceledException` with your token without returning a partial result.

### Ties between statistics

Two orders of the data can have the same statistic on paper, and slightly different ones after rounding. A `double`
cannot hold most decimals exactly, and the error grows with the size of the value. For example, 2020.1 has a larger error
than 0.1. Both tests allow for this. The allowance of the permutation test suits values up to about 100,000 times their
smallest step, such as 10,000.1. The allowance of the bootstrap suits values ten times as large. Beyond that, a test can
miss ties and give a p-value that is too small. Subtract a common origin before you convert such values to `double`, if
the model permits it.

The permutation test has a lower limit if a Gaussian model fits almost perfectly, with an R² above about 0.99. Rounding
then changes the F statistic more, and the test can miss ties if the predictor has values of about 30,000 times their
smallest step or more. For example, let x be 10000, 10000.4, 10000.8 and 10001.2, and y be 0.1, 0.8, 1.6 and 2.4. The
exact p-value is 0.083, but the test gives 0.042. If x is 0, 0.4, 0.8 and 1.2 instead, it gives 0.083.

The permutation test can also treat different statistics as ties, if a predictor and the response both have an outlier
more than about 10,000 times the smallest step. Most orders then differ only slightly, and the p-value can be too large.
The effect depends on the response and on the other values:

- **Counts:** for example, let x and the Poisson counts both be 0, 1, 2, 3, 4 and 10,000,000. The exact p-value is
  1/720. The test counts all 120 orders that keep the outliers together, and gives 1/6. If the other values are further
  apart, the test counts fewer orders.
- **Gaussian:** the effect is most common if the outliers are in different rows, but it can also occur if they are in
  the same row. For example, let x be 0, 1, 2 and 10,000,000, and y be 0, 1, 300,000 and 10,000,000. The exact p-value
  is 1/24, but the test gives 2/24.

## Estimate contrasts of an aliased design

A design is aliased when a column is a combination of others. With an intercept and a column for every group, the data
give the group means and their differences, but no single coefficient. `Fit` refuses this design. In a logistic or
Poisson model, rounding can hide a combination [from its check](#handle-a-failed-fit). Call `FitEstimable` to get the
contrasts that have one value.

```csharp
var design = new DesignMatrixBuilder().Intercept()
    .Continuous("A", [1d, 1, 0, 0, 0])
    .Continuous("B", [0d, 0, 1, 1, 1]).Build();
var aliasedSpec = new RegressionSpec(design, Response.Gaussian([1d, 3, 4, 6, 8]), Link.Identity);
var estimable = GeneralizedLinearModel.FitEstimable(aliasedSpec).GetFitOrThrow();

int rank = estimable.DesignRank.Rank;                                  // 2
string repeated = estimable.DesignRank.AliasedColumns[0].DisplayName;  // B
var gap = Contrast.Linear(design.Schema, [0, -1, 1], "B - A");
double estimate = estimable.Estimate(gap)[0].Estimate;                 // 4
bool single = estimable.DesignRank.IsEstimable(Contrast.ForColumn(design.Schema.Columns[1]));  // false
```

```fsharp
let design =
    DesignMatrixBuilder()
        .Intercept()
        .Continuous("A", ReadOnlySpan [| 1.; 1.; 0.; 0.; 0. |])
        .Continuous("B", ReadOnlySpan [| 0.; 0.; 1.; 1.; 1. |])
        .Build()

let response = Response.Gaussian(ReadOnlySpan [| 1.; 3.; 4.; 6.; 8. |])
let aliasedSpec = RegressionSpec(design, response, Link.Identity)
let fit = GeneralizedLinearModel.FitEstimable(aliasedSpec).GetFitOrThrow()
let gap = Contrast.Linear(design.Schema, ReadOnlySpan [| 0.; -1.; 1. |], "B - A")

if fit.DesignRank.IsEstimable gap then
    let estimate = fit.Estimate(gap)[0]
    printfn $"{estimate.Estimate}" // Group B averages 6 and A averages 2, so the gap is 4.
```

Print the fit to see which coefficients have one value. Here none of them has:

```csharp
Console.WriteLine(estimable);
```

```fsharp
printfn "%O" fit
```

```text
The design has 3 columns and rank 2.

Coefficients of a Gaussian fit, on the scale of the response

Term            Estimate
---------  -------------
Intercept  not estimable
A          not estimable
B          not estimable

5 rows, 3 residual degrees of freedom.
Not estimable means that the data do not give the coefficient a single value.
```

A coefficient that has one value also gets its standard error, test and 95% interval. These are the numbers that
`Estimate` gives for `Contrast.ForColumn`.

`Estimate` gives the estimates, their covariance, and a standard error, test and interval for each row. `WaldTest` tests
several rows together. Both throw an `ArgumentException` that gives the label of the first row that is not estimable, so
label the rows that you make with `Contrast.Linear`. The fit has no coefficient vector, because the numbers in it would
depend on which columns were kept. It also has no fitted values, residuals, predictions, deviance or likelihood, and you
cannot save it or compare it with another fit.

- **Models.** Gaussian, binomial and Poisson models work. Mixed-effects models do not. Binomial and Poisson models use
  the default iteration limit and tolerance. To change them, build the design without the columns in `AliasedColumns`,
  and call `FitBinomial` or `FitPoisson`.
- **Degrees of freedom.** In a Gaussian model, `Estimate` and `WaldTest` need more rows than `DesignRank.Rank`. Without
  them, both throw an `InvalidOperationException`, even if `IsEstimable` is true. `FitEstimable` still gives a fit, so
  you can read its `DesignRank`. A design with more columns than rows often has too few rows.

To check a design without fitting it, call `DesignRank.Find(design)`.

- **Which column is named.** The check takes the columns in order, and names the later one of a set that repeat each
  other. An independent column can still have a coefficient that is not estimable, such as `A` above.
- **Rule for a column.** Rebuild it as closely as possible from the independent columns before it. It is a combination of
  them if the size of what is left is at most the tolerance times the size of the column plus the sizes of the pieces.
  Size is the square root of the sum of squares. The answer does not depend on units or on the number of rows.
- **Rule for a contrast.** Each aliased column implies a value for its entry: the sum of the other entries times their
  coefficients in the combination. The contrast is estimable if each entry is close enough to that value. If the
  difference is more than 1% of the terms in that sum, it is not, unless the difference is only rounding.
  [The API documentation](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Regression/DesignRank.cs)
  gives both limits.
- **Tolerance.** The default is 1e-13, and `DesignRank.Tolerance` reports the value used. It assumes that the data have
  about 15 correct digits. If a combination was first rounded to 12 digits or to single precision, the check misses it
  unless you pass a larger `rankTolerance`.
- **Rounding that builds up.** The check can miss a combination if one column adds up many rounded steps. An example is
  a row number beside a clock that adds 0.1 for each of 100,000 rows. Calculate each value directly, for example from
  the row number.
- **Time stamps that hardly vary.** Beside an intercept, the check can report times that are very close together, although
  they differ. The limit depends on how far the times are from their mean. As a rough guide for many evenly spaced times
  in 2025, at the default tolerance, they must span about 1.2 ms in Unix time or 44 ms in .NET ticks. A few times can
  span less. Subtract the first value before you convert to `double`.
- **Time stamps that are very close together.** The check can call a start and an end the same column, for example in Unix
  microseconds about 100 µs apart. With their midpoint as a third column, this can happen with durations spread over up
  to about 2,500 µs. In some column orders, the check then accepts a change in one of the three alone. Use the duration
  instead of the end time, or a smaller tolerance.
- **Columns that nearly repeat each other.** If the design keeps two such columns, the check can accept a contrast with
  a small part that the data cannot estimate. For example, take a start, an end and their midpoint in Unix microseconds,
  with durations spread over 2,000 µs. The check refuses the coefficient of the start alone. It can accept that
  coefficient beside an entry 100 times as large. Use the duration instead of the end time, or a tolerance of 1e-14.
- **Rows that are almost equal.** Use `Contrast.Difference` to compare them. It keeps both rows, so the check can allow
  for their rounding. If you subtract or average rows yourself and pass the result to `Contrast.Linear`, the check can
  refuse a result that is small next to those rows.
- **Small parts beside large entries.** The check allows for rounding relative to the largest entry in the contrast. With
  times in Unix microseconds, a change of up to a few hundred microseconds in one of a start, an end and their midpoint
  can pass beside a difference between groups. On its own, the check refuses it.
- **Rounded data with no spare rows.** If the design has as many independent columns as rows, the check sometimes refuses
  a coefficient that the combination does not use.
- **Large designs.** The fit uses the ordinary solver on the independent columns. The limit of that solver grows with the
  number of rows. With a million rows it can refuse columns that differ by less than about 2e-10 of their size, and
  `FitEstimable` then gives `RankDeficient`. `DesignRank.Find` still reports the rank. The fit keeps the first
  independent columns, so try another order. For example, add a duration before the end time.

## Handle a failed fit

A failed fit has no estimates, so there is no fit object to read them from. `FitResult<TFit>` is a C# union of the fit
and the reasons for a failure. The compiler warns if a `switch` misses one.

```csharp
var message = GeneralizedLinearModel.Fit(spec) switch
{
    RegressionFit success => $"{success.Rank} coefficients",
    MissingData missing => $"Missing input values: {missing.Observations.Count}",
    RankDeficient { AliasedColumn: { } column } => $"'{column.DisplayName}' repeats the columns before it",
    RankDeficient => "The columns are linearly dependent, or there are too few rows",
    Separated => "There is no finite estimate",
    NotConverged stopped => $"The solver stopped after {stopped.Iterations} iterations",
    null => "The result is empty",
};
```

To treat each family differently, list the types of fit instead. The compiler knows them all, so it also warns if one
is missing:

```csharp
static string Describe(RegressionFit fit) => fit switch
{
    GaussianFit gaussian => $"Residual variance {gaussian.ResidualVariance}",
    BinomialFit binomial => $"First coefficient on the log odds scale {binomial.Coefficients[0]}",
    PoissonFit poisson => $"First coefficient on the log count scale {poisson.Coefficients[0]}",
};
```

If a failure would be a mistake in the program, call `GetFitOrThrow`. It returns the fit, or throws an
`InvalidOperationException` that gives the reason. In F#, match the result's `Value` with type tests. The final
case covers an empty result or any case you have left out. Try the function with the [Gaussian
specification](#fit-a-gaussian-model) and the [aliased design](#estimate-contrasts-of-an-aliased-design).

```fsharp
let describe (spec: RegressionSpec) =
    match GeneralizedLinearModel.Fit(spec).Value with
    | :? RegressionFit as fit -> $"Model rank {fit.Rank}"
    | :? MissingData as missing -> $"Missing inputs: {missing.Observations.Count}"
    | :? RankDeficient -> "Check for redundant columns or too few rows"
    | :? Separated -> "There is no finite estimate"
    | :? NotConverged as stopped -> $"Stopped after {stopped.Iterations} iterations"
    | _ -> "No fit"
```

| Case | Meaning |
| --- | --- |
| `MissingData` | Check `Observations` for input names and original row indices. No rows are discarded, even in a reduced fit. |
| `RankDeficient` | The design is wide, a column is a combination of the others apart from rounding, or the QR or SVD rank check failed. `AliasedColumn` names the column if the fit knows it. No aliased coefficient is silently dropped. To keep the contrasts that the data can estimate, use [`FitEstimable`](#estimate-contrasts-of-an-aliased-design). That section says what to do if it fails too. |
| `Separated` | A detected separating direction rules out finite maximum-likelihood estimates. |
| `NotConverged` | The iteration limit, SVD nonconvergence or numerical precision prevented a reliable fit. |
| `GaussianFit` with zero residual degrees of freedom | Coefficients, fitted means and predictions are available. `HasResidualVariance` is false, variance and covariance entries are NaN and `OverallTest` is absent. |

`FitGaussian` refuses a column that is a combination of the columns before it, apart from rounding. Examples are a time
in seconds beside the same time in milliseconds, and the total of shares that add up to 1. Without this check, rounding
decides the coefficients of such columns. `RankDeficient.AliasedColumn` is the first column that the check finds, and the
message of `GetFitOrThrow` names it. The [rule](#estimate-contrasts-of-an-aliased-design) is that of `DesignRank.Find` at
its default tolerance of 1e-13, so `DesignRank.Find(design).AliasedColumns` lists all of them. A Gaussian mixed-effects
model checks its population columns in the same way.

The rule also refuses two kinds of independent columns:

- **Values that are close together for their size, beside an intercept.** As a rough guide for many evenly spaced times
  in 2025, they must span more than about 1.2 ms in Unix time or 44 ms in .NET ticks. Subtract the first value from each
  before you convert to `double`.
- **A start beside an end time.** The standard deviation of the duration must be more than about 0.35 ms in Unix time or
  13 ms in .NET ticks. Use the duration instead of the end time.

The cause can be a column before the one that is named. For example, the rule can just accept a time that hardly varies
for its size, and then name a small predictor after it that partly follows the time. Subtract the first value from the
time. If you know that the columns are independent, you can also call `FitEstimable` with a smaller tolerance, such as
1e-15.

`AliasedColumn` is null in these cases:

- **The design has more columns than rows.**
- **Only the solver refuses the design.** The limit of the solver grows with the number of rows. It refuses a row number
  beside a clock that adds 0.1 for each of 100,000 rows. Rounding that builds up in the clock hides this from the rule.
- **The model is logistic or Poisson.** Those fits use only the check of the solver, and rounding can hide a combination
  from it. Call `DesignRank.Find` first if you are not sure of the columns.

Requesting Gaussian variance-based inference without residual degrees of freedom throws `InvalidOperationException`.
Use the [F# example](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/samples/GaussianRegression/GaussianRegression.fsx)
or [C# tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/GaussianFitTests.cs)
for executable checks.

## Record fit controls

Pass a `CountFitOptions` or `MixedFitOptions` to keep the requested controls and the decisions made by the solver. The
result still gives the reason for a failed fit. Save the record separately from the estimates.

```csharp
var controls = new CountFitOptions { MaxIterations = 80, Tolerance = 1e-10 };
var run = GeneralizedLinearModel.FitBinomial(spec, controls);
run.Record.Save(destination);
var fit = run.GetFitOrThrow();
```

In F#, reuse `counts` from [logistic regression](#fit-logistic-regression). You can read `status` even when the
solver fails. To save the settings and outcome, pass a writable stream to `run.Record.Save`.

```fsharp
let controls = CountFitOptions(MaxIterations = 80, Tolerance = 1e-10)
let run = GeneralizedLinearModel.FitBinomial(counts, controls)
let status = run.Record.Status
let fit = run.GetFitOrThrow()
```

If you print `run`, you get the fit, or a warning with the reason for a failure. The text leaves out the record, so read
the controls and the outcome from `run.Record`.

`FitRecord.Load(source)` recovers the controls and outcome, except that the file omits `UseSeveralStarts`, which reads
back as `false`. For a mixed model, inspect `Preliminary` for the fixed fit and `EffectiveTolerance` for the outer search.
The reader throws `FormatException` for inconsistent diagnostics or refit policies. It derives the stopping rule and
effective quadrature order from the settings and rejects files that supply either value separately.

Use `ParametricBootstrapTest.CompareRecorded`, `CompareMixedRecorded` or `PairsBootstrap.ConfidenceIntervalsRecorded`
to record each refit. Choose `RefitPolicy.LibraryDefaults` for the usual behavior, `InheritObserved` to reuse the
controls of each recorded fit or `Explicit` to supply replacements. BCa uses this choice for delete-one fits too.
Replicate indices identify the children of `Streams`. An exact permutation test has no streams.

## Cancel a fit

Pass a `CancellationToken` to `GeneralizedLinearModel.Fit`, `FitBinomial`, `FitPoisson` or
`GeneralizedLinearMixedModel.Fit`. For an ordinary fit, pass the token after the specification and before any
optional settings. For a recorded fit, pass it after the options. You can also name the arguments.

```csharp
var result = GeneralizedLinearModel.FitPoisson(spec, token, maxIterations: 80);
var recorded = GeneralizedLinearModel.FitPoisson(spec, controls, token);
var mixed = GeneralizedLinearMixedModel.Fit(mixedSpec, method: MixedModelMethod.Laplace, cancellationToken: token);
```

The F# function `fitCounts` runs both overloads to compare their results. Choose one for a single fit.

```fsharp
let fitCounts (spec: RegressionSpec) (controls: CountFitOptions) (token: Threading.CancellationToken) =
    let result = GeneralizedLinearModel.FitPoisson(spec, token, maxIterations = 80)
    let recorded = GeneralizedLinearModel.FitPoisson(spec, controls, token)
    result, recorded

let fitMixedCounts (mixedSpec: RegressionSpec) (token: Threading.CancellationToken) =
    GeneralizedLinearMixedModel.Fit(mixedSpec, method = MixedModelMethod.Laplace, cancellationToken = token)
```

Each fit runs on the calling thread. When the solver observes a stop request it throws `OperationCanceledException`
with your token. It returns neither a fit nor a record. A fit that reaches its iteration limit still reports
`NotConverged`. The saved controls contain no token. You can reuse the same options with a new token.

The count solver checks before each trial step. A mixed fit checks during the preliminary population fit, before each
trial of the model parameters and during the inner search for the most likely group effects. The evaluations for the
[standard errors of counts](#standard-errors-for-counts) count as such trials. The solvers also check
during long passes over the rows. A rank check, matrix factorization, linear solve or quadrature calculation already in
progress can finish before the next check.

## Save and load a fit

Save a Gaussian, logistic or Poisson fit to predict and to test coefficients in another program or on another day.
This uses the `fit` from [Fit a Gaussian model](#fit-a-gaussian-model).

```csharp
using (var file = File.Create("model.fit"))
{
    fit.Save(file);
}

using var saved = File.OpenRead("model.fit");
var loaded = GeneralizedLinearModel.Load<GaussianFit>(saved);
ReadOnlyDataFrame later = [ReadOnlySeries.Create([2d], name: "x")];
var newRows = loaded.Schema.Transform(later);
double again = loaded.PredictMean(newRows, Offset.Fixed([0d]))[0];  // 6
var slopeTest = loaded.GetCoefficientTest(1);
```

In F#, the `use` bindings close each stream when the function returns. Reuse the [Gaussian fit](#fit-a-gaussian-model)
and the [prediction frame](#predict-on-new-rows). The example supplies a zero offset for each new row.

```fsharp
open System.IO

let save (model: GaussianFit) path =
    use file = File.Create path
    model.Save file

let predict path (frame: IReadOnlyDataFrame) =
    use file = File.OpenRead path
    let loaded = GeneralizedLinearModel.Load<GaussianFit> file
    let rows = loaded.Schema.Transform frame
    let offsets = Offset.Fixed(ReadOnlySpan (Array.zeroCreate<float> rows.RowCount))
    loaded.PredictMean(rows, offsets)

save fit "model.fit"
let again = predict "model.fit" frame // [| 6.0 |]
```

`Load<RegressionFit>` accepts any of the three types. The loaded fit has a new schema, so build its rows and contrasts
from `loaded.Schema`. It calculates its results from exactly the same numbers as the original. The last digits can still
depend on the processor, the operating system and the version of .NET, as they do without a file.

The file holds no training rows. An operation that needs them throws `InvalidOperationException` with a message that
starts with `TrainingDataRequired`. Fit the model again to use one. Code that accepts both kinds of fit can check first:

```csharp
if (loaded.HasTrainingRows)
{
    Console.WriteLine($"{loaded.Residuals.Length} residuals"); // Not reached. The original fit has 3.
}
```

```fsharp
let countResiduals (fit: RegressionFit) =
    if fit.HasTrainingRows then Some fit.Residuals.Length else None
```

`fit.TrainingData` cannot tell you this. It describes the file, so it is `None` for the original fit and for its copy.

| After a reload | Members |
| --- | --- |
| Works | `PredictMean`, `GetConfidenceIntervals`, `GetPredictionIntervals`, `Estimate`, `GetCoefficientTest`, `TTest`, `WaldTest`, `OverallTest`, `Save` and every property that is not listed below |
| Needs the training rows | `Specification`, `WithErrors`, `FittedValues`, `Residuals`, `PearsonResiduals`, `DevianceResiduals`, `Leverage`, `CompareNested`, `LikelihoodRatioTest`, `ScoreTest`, `ParametricBootstrapTest`, `PairsBootstrap`, `BlockBootstrap` and `RegressionPermutationTest` |

`CompareNested` and `LikelihoodRatioTest` need the rows of both fits to check that they are the same.

- **Mixed-effects fits** have [methods of their own](#save-and-load-a-mixed-effects-fit).
- **Privacy.** `fit.TrainingData` is `None`, but that does not make the file anonymous. Category keys can be names. The
  file of a Gaussian fit can also hold one training response and one value of each predictor exactly. See
  [the fields of a fit](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/saved-files.md#the-fields-of-a-regression-fit).
- **Errors.** `Save` throws `NotSupportedException` and writes nothing if the schema has no saved form. `Load` throws
  `FormatException` for a file that is damaged, inconsistent, from a newer version or too large. The types,
  comparers and limits are those of a [saved schema](https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/save-a-schema.html).

The
[saved fit tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/SavedFitTests.cs)
show the exact text of version 1.

## Make a small file for predictions

A service that only predicts can use a smaller file, and it does not need this package. `ToPredictor` reduces a fit to
what predictions need. The
[Modeling package](https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/predict-from-a-saved-regression.html)
loads the file and predicts from a data frame.

```csharp
ReadOnlyDataFrame records =
[
    ReadOnlySeries.Create(["a", "b"], name: "site", categories: ReadOnlyCategorySet.Create<string>(["a", "b"])),
    ReadOnlySeries.Create([4, 3], name: "hours"),
    ReadOnlySeries.Create([2, 9], name: "events"),
];
var visits = Formula.Poisson("events").On(Formula.Intercept + Formula.Categorical<string>("site"),
    offset: Formula.LogExposure<int>("hours"));
var predictor = GeneralizedLinearModel.Fit(visits.Bind(records)).GetFitOrThrow().ToPredictor();
using (var file = File.Create("visits.predictor"))
{
    predictor.Save(file);
}
```

```fsharp
let export (fit: RegressionFit) path =
    use file = File.Create path
    fit.ToPredictor().Save file
```

Gaussian, logistic, Poisson and [mixed-effects](#fit-a-mixed-effects-model) fits all have `ToPredictor`. A mixed fit
predicts for the groups that it was fitted to, and an unknown group is an error.

`PredictorOptions` holds what the fit cannot decide or does not know:

- **`OffsetColumn`.** A fit in memory knows its offset or exposure column. A fit from a file knows only that it has one,
  so give the column. Without it, `ToPredictor` throws `ArgumentException`.
- **`TrialsColumn`.** In the same way, a binomial fit from a file does not know the column with the number of trials. Give
  it if you want expected successes. Probabilities do not need it.
- **`IncludeCovariance`.** Predictions do not need the covariance, and its size grows with the square of the number of
  columns. Set this to `false` to leave it out. Intervals need it. A mixed fit never writes it, because it leaves out the
  uncertainty of the group effects.
- **`ResponseName` and `Label`.** The response of a fit from a file has no name until you give one. A label can hold a
  name, a time and the SHA-256 hash of the full file.

```csharp
using var saved = File.OpenRead("visits.fit"); // From fit.Save
var small = GeneralizedLinearModel.Load<PoissonFit>(saved).ToPredictor(new PredictorOptions
{
    OffsetColumn = Col.Named<int>("hours"),
    IncludeCovariance = false,
});
```

```fsharp
let reduce path =
    use file = File.OpenRead path
    let fit = GeneralizedLinearModel.Load<PoissonFit> file
    fit.ToPredictor(PredictorOptions(OffsetColumn = Col.Named<int>("hours"), IncludeCovariance = false))
```

Keep the full file as well. The small one has no tests, no likelihood and no diagnostics, except whether a mixed fit was
singular. You cannot turn a predictor back into a fit.

## Fit a mixed-effects model

Pupils in the same school share features that can make their scores similar. A random intercept lets each school
have a different starting level. The model estimates an overall mean, the variation between schools and the variation
between pupils within schools. To separate those two sources of variation, the Gaussian random-intercept model
requires at least two schools and at least one school with more than one pupil.

Pass a [varying specification](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/hierarchical-formulas.md) to
`GeneralizedLinearMixedModel.Fit`. Each block describes a local design, a group lookup and
a diagonal or unstructured covariance. Blocks can be crossed. For nested groups, use a key
that identifies each nested group uniquely. This example fits a random intercept.

```csharp
using Axiotypic.Statistics.Modeling;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

var score = Series.Create([0d, 1, 2, 2, 3, 4, 4, 5, 6, 6, 7, 8], name: "score");
var school = Series.Create([1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4], name: "school",
    categories: new CategorySet<int>([1, 2, 3, 4]));
var spec = Gaussian(score).On(Intercept + Varying(Intercept, school));
var fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow();
var population = fit.Coefficients[0];     // 4
var schools = fit.Varying[0];
var variance = schools.Covariance[0, 0];  // 19 / 3
var deviation = schools.Modes[0, 0];      // -2.85
var error = schools.ModeErrors[0, 0];     // 0.56
var conditional = fit.FittedValues[0];    // 1.15
```

In F#, make the school numbers categorical so they identify groups. Each school has three pupils. The test
of the population intercept uses information from four independent schools, even though there are twelve rows.

```fsharp
let score = Series.Create([| 0.; 1.; 2.; 2.; 3.; 4.; 4.; 5.; 6.; 6.; 7.; 8. |], name = "score")
let ids = Array.init 12 (fun i -> 1 + i / 3)
let levels = CategorySet<int>([| 1; 2; 3; 4 |])
let school = Series.Create(ids, name = "school", categories = levels)
let spec = Gaussian(score).On(Intercept + Varying(Intercept, school))
let fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow()
let population = fit.Coefficients[0] // 4
let deviation = fit.Varying[0].Modes[ReadOnlySpan<nativeint> [| 0n; 0n |]] // About -2.85
let error = fit.Varying[0].ModeErrors[ReadOnlySpan<nativeint> [| 0n; 0n |]] // About 0.56
let conditional = fit.FittedValues[0] // About 1.15
let interceptTest = fit.GetCoefficientTest 0 // About 3 degrees of freedom
```

The first school's scores average 1. Its fitted mean is 4 − 2.85 = 1.15. Sharing information across schools moves
the estimate toward the overall mean of 4. This is called *partial pooling*.

`ModeErrors` says how sure the model is about each deviation in `Modes`. It gives the standard deviation of a group's
deviation given the responses.

- **What lowers it.** The deviation of the first school has an error of 0.56, from three pupils. With 30 pupils and the
  same variances it would be 0.18. More rows do not always help. For example, rows with an age of 0 say nothing about how
  a slope for age deviates. A group without rows has the standard deviation between the groups, here 2.52, because the
  data say nothing about it.
- **What it leaves out.** It takes the estimated coefficients and variances as known, as `lme4` does. The true uncertainty
  is larger, above all with few groups. In a Poisson fit with 16 groups, one error was 0.126. The R package `glmmTMB`
  includes that uncertainty and gave 0.203. If a group variance is estimated as zero, the errors are zero too.
- **Counts.** The error comes from the curvature, at the mode, of the log density of the deviations given the responses.
  That density is the likelihood times the normal density of the deviations, so the variance between groups counts too.
  Take one varying intercept with the variance v, and let p be the probability of each yes or no answer in the group.
  The error is then `1/√(1/v + Σ p(1 − p))`. This differs from the standard deviation of all plausible values if a group
  has few observations. In a test of four questions, a person with two right answers had an error of 0.848, and that
  standard deviation was 0.874.
- **Older files.** `HasModeErrors` is false for a fit from a file of version 0.26.0 or earlier, and `ModeErrors` then
  throws. Fit the model again to get them.

Use `var line = Intercept + Effect(age);` and `line + Varying(line, school)` to fit a correlated intercept and slope.
Supply `Covariance.Diagonal` as the third argument for independent deviations. Use a local slope without an intercept
for slope-only variation. The same solver accepts specifications built with `WithVarying` or a named formula.

| Response | Default method | Alternative |
| --- | --- | --- |
| Gaussian, identity | Restricted maximum likelihood (REML) | `MixedModelMethod.MaximumLikelihood` |
| Binomial, logit, with Bernoulli and grouped counts | Laplace approximation | `MixedModelMethod.AdaptiveQuadrature` for one effect per group |
| Poisson, log, with an optional log exposure | Laplace approximation | `MixedModelMethod.AdaptiveQuadrature` for one effect per group |

`LogLikelihood` includes normalizing constants. Use ML when comparing Gaussian models with different fixed effects. REML
integrates out the population coefficients and depends on the population design. `Dispersion` is the fitted Gaussian
residual variance and is one for counts. `Covariance` describes the uncertainty of the population coefficients. For
Gaussian data it takes the variances of the fit as known. For counts it
[includes their uncertainty](#standard-errors-for-counts).

### Counts with few observations per group

The likelihood of a count model averages over the unknown deviation of each group. The Laplace approximation evaluates
that average at one point per group, the most likely deviation. With few observations per group, this can make the groups
look more alike than they are. Adaptive quadrature evaluates it at several points around the most likely one.

Here 25 people each answer two questions. Eight get none right, nine get one right and eight get both right.

```csharp
int[] right = [.. Enumerable.Repeat(0, 8), .. Enumerable.Repeat(1, 9), .. Enumerable.Repeat(2, 8)];
var correct = Series.Create(right, name: "correct");
int[] people = [.. Enumerable.Range(1, 25)];
var person = Series.Create(people, name: "person", categories: new CategorySet<int>(people));
var tests = Binomial(correct, 2).On(Intercept + Varying(Intercept, person));

var laplace = GeneralizedLinearMixedModel.Fit(tests).GetFitOrThrow();
var better = GeneralizedLinearMixedModel.Fit(tests, MixedModelMethod.AdaptiveQuadrature).GetFitOrThrow();
var narrow = Math.Sqrt(laplace.Varying[0].Covariance[0, 0]); // 1.05
var spread = Math.Sqrt(better.Varying[0].Covariance[0, 0]);  // 1.44
```

With a standard deviation of 1.44, the model expects 36% of people to get one right, and 9 of 25 did. With 1.05, it
expects 41%.

The F# example sets the quadrature order explicitly. It uses 25 points to approximate the integral for each person.

```fsharp
let right = Array.concat [ Array.create 8 0; Array.create 9 1; Array.create 8 2 ]
let correct = Series.Create(right, name = "correct")
let people = [| 1 .. 25 |]
let person = Series.Create(people, name = "person", categories = CategorySet<int>(people))
let tests = Binomial(correct, 2).On(Intercept + Varying(Intercept, person))

let better =
    GeneralizedLinearMixedModel
        .Fit(tests, MixedModelMethod.AdaptiveQuadrature, quadratureOrder = 25)
        .GetFitOrThrow()

let spread = sqrt better.Varying[0].Covariance[ReadOnlySpan<nativeint> [| 0n; 0n |]] // About 1.44
```

- **When it applies.** The model needs one varying block with one column, such as an intercept for each person. For other
  blocks, `Fit` throws `ArgumentException`. Use Laplace for those.
- **How much it changes.** We simulated 1,000 data sets for each row below, with 200 groups, yes/no answers and a true
  standard deviation of 2. The table gives the average estimates.

  | Answers per group | Laplace | 25 nodes |
  | ---: | ---: | ---: |
  | 2 | 1.57 | 2.01 |
  | 5 | 1.90 | 2.00 |
  | 10 | 1.96 | 2.00 |
  | 30 | 1.99 | 2.00 |

- **How many nodes.** `quadratureOrder` sets the number, from 1 through 256. The default is 25, and one node is the
  Laplace approximation. Two or three nodes can be less accurate than one. Groups that differ widely need more nodes. For
  each standard deviation below we simulated 60 data sets of 200 groups with five yes/no answers. The table gives the
  largest error of the log likelihood, compared with 256 nodes.

  | Standard deviation | Laplace | 25 nodes | 50 nodes |
  | ---: | ---: | ---: | ---: |
  | 2 | 7 | 0.00001 | 0.000000005 |
  | 3 | 10 | 0.002 | 0.000009 |
  | 4 | 13 | 0.03 | 0.0002 |
  | 6 | 21 | 0.5 | 0.01 |
  | 8 | 24 | 0.9 | 0.1 |

  To check a fit, repeat it with twice as many nodes and compare `LogLikelihood`.
- **Time.** With 500 people and five yes/no answers from each, a fit took 25 ms with Laplace and 51 ms with 25 nodes. With
  counts it took 36 ms and 56 ms. A
  [benchmark](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/benchmarks/Axiotypic.Numerics.Benchmarks/MixedQuadratureBenchmarks.cs)
  measures this.
- **What stays the same.** Group modes are still the most likely deviations.
- **Questions and people.** The [Rasch model sample](https://github.com/axiotypic/axiotypic-dotnet/tree/main/numerics/samples/RaschModel)
  uses quadrature to estimate how hard each question is and how able each person is.
- **Comparing models.** Compare the likelihoods of two models only if both fits use the same method and the same number
  of nodes. `fit.QuadratureOrder` gives that number.

### Standard deviations that Laplace overestimates

If groups differ a lot, many of them have only yes answers, only no answers, or only zero counts. The Laplace
approximation can then give a standard deviation that is much too large. `IsVariationOverestimated` is true if this
probably happened. The printed fit then has a warning.

Here twelve people each answer four questions. Four people get all of them right and six get none right. One gets two
right, and one gets one right.

```csharp
int[] score = [4, 4, 4, 4, 0, 0, 0, 0, 0, 0, 2, 1];
int[] takers = [.. Enumerable.Range(1, 12)];
var taker = Series.Create(takers, name: "taker", categories: new CategorySet<int>(takers));
var exam = Binomial(Series.Create(score, name: "score"), 4).On(Intercept + Varying(Intercept, taker));

var quick = GeneralizedLinearMixedModel.Fit(exam).GetFitOrThrow();
var isTooLarge = quick.IsVariationOverestimated;               // true
var wide = Math.Sqrt(quick.Varying[0].Covariance[0, 0]);       // 15.7

var careful = GeneralizedLinearMixedModel
    .Fit(exam, MixedModelMethod.AdaptiveQuadrature, quadratureOrder: 50)
    .GetFitOrThrow();
var usual = Math.Sqrt(careful.Varying[0].Covariance[0, 0]);    // 8.2
```

```fsharp
let score = Series.Create([| 4; 4; 4; 4; 0; 0; 0; 0; 0; 0; 2; 1 |], name = "score")
let takers = [| 1..12 |]
let taker = Series.Create(takers, name = "taker", categories = CategorySet<int>(takers))
let exam = Binomial(score, 4).On(Intercept + Varying(Intercept, taker))
let quick = GeneralizedLinearMixedModel.Fit(exam).GetFitOrThrow()

let isTooLarge = quick.IsVariationOverestimated = Nullable true // true
```

- **What it checks.** It calculates the likelihood more accurately than the fit does, for the estimated standard
  deviation and for a value 1.25 times smaller. Each value gets the coefficients that are best for it. The property is
  true if the smaller standard deviation is more likely.
- **How well it works.** We simulated 822 fits without separation, and calculated the best standard deviation of each
  with another method. In 293 fits, the Laplace value was more than 1.25 times too large. The check found all of them.
  It also flagged 55 others, whose values were about 1.1 to 1.25 times too large.
- **When it happens.** For binomial data it was rare if the Laplace value was below 6, and usual between 10 and 22. For
  Poisson counts it happened in 9% of fits with a value below 3, in about half between 4 and 5, and in nearly all above
  6.
- **What to do.** If each row has one deviation, fit the model again with
  [adaptive quadrature](#counts-with-few-observations-per-group). Large standard deviations need many nodes,
  so check that twice as many give a similar result. Compare the coefficients too. They can be wrong in either direction.
- **Two deviations in a row.** A model can have an intercept and a slope that vary, or two groupings. The check then tests
  each standard deviation in turn, with the best size of the other one, and the warning names those that are too large.
  Adaptive quadrature cannot fit these models. Compare the fit with a simpler model, or use a
  [Bayesian model](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian/README.md#fit-hierarchical-models).
- **Crossed groupings.** Groupings cross if a group of one has rows in several groups of the other. The check then
  drops the approximation for the grouping with more groups only. It makes the comparison in two ways, and gives an
  answer only if they agree. If the groupings have few groups, the property is often null. We simulated 510 yes/no fits
  with 5 to 9 groups crossed with 5 or 6 and one answer for each pair. In 97, a Laplace value was more than 1.25 times
  too large. The check flagged 46 of these and had no answer for the other 51. It also flagged 4 of the other 413.
- **More deviations in a row.** The property is null, and there is no warning. The approximation can overestimate there
  too.
- **Time.** Printing the fit uses the check, and the first use can take longer than the fit. With 10,000 groups of five
  yes/no answers, a fit with varying intercepts and slopes took 1.5 s and the check 3.1 s. If the integrals need too much
  work, the check compares two smaller standard deviations. If it still finds no answer, the property is null and there
  is no warning. This happened with 100 groups of six answers and estimates of 29 and 40.
- **Fits from a file.** The check needs the training rows, so it is null for a loaded Laplace fit. A note in the printed
  text says so.

### Standard errors for counts

The variances between groups are estimates too. A formula that takes them as known gives standard errors that are too
small if each group has few yes/no answers. For counts, the fit therefore takes the standard errors from the second
derivatives of the log likelihood for all parameters together. `CovarianceMethod` names the formula of a fit.

Here the same 25 people each answer a hard question and then an easy one.

```csharp
int[] hard = [.. Enumerable.Repeat(0, 14), .. Enumerable.Repeat(1, 11)];
int[] easy = [.. Enumerable.Repeat(0, 5), .. Enumerable.Repeat(1, 9), .. Enumerable.Repeat(0, 2), .. Enumerable.Repeat(1, 9)];
var answer = Series.Create([.. hard, .. easy], name: "answer");
var isEasy = Series.Create([.. Enumerable.Repeat(0d, 25), .. Enumerable.Repeat(1d, 25)], name: "easy");
var who = Series.Create([.. people, .. people], name: "person", categories: new CategorySet<int>(people));
var answers = Bernoulli(answer).On(Intercept + isEasy + Varying(Intercept, who));

var options = new MixedFitOptions { Method = MixedModelMethod.AdaptiveQuadrature };
var usual = GeneralizedLinearMixedModel.Fit(answers, options).GetFitOrThrow();
var error = Math.Sqrt(usual.Covariance[1, 1]); // 0.78, and usual.CovarianceMethod is Curvature

var faster = options with { CovarianceMethod = MixedCovarianceMethod.KnownVariances };
var known = GeneralizedLinearMixedModel.Fit(answers, faster).GetFitOrThrow();
var small = Math.Sqrt(known.Covariance[1, 1]); // 0.64
```

```fsharp
let hard = Array.append (Array.create 14 0) (Array.create 11 1)
let easy = Array.concat [ Array.create 5 0; Array.create 9 1; Array.create 2 0; Array.create 9 1 ]
let answer = Series.Create(Array.append hard easy, name = "answer")
let isEasy = Series.Create(Array.append (Array.create 25 0.) (Array.create 25 1.), name = "easy")
let who = Series.Create(Array.append people people, name = "person", categories = CategorySet<int>(people))
let answers = Bernoulli(answer).On(Intercept + Effect isEasy + Varying(Intercept, who))
let easyError (fit: MixedModelFit) = sqrt fit.Covariance[ReadOnlySpan<nativeint> [| 1n; 1n |]]

let options = MixedFitOptions(Method = MixedModelMethod.AdaptiveQuadrature)
let usual = GeneralizedLinearMixedModel.Fit(answers, options).GetFitOrThrow()
let error = easyError usual // About 0.78, and usual.CovarianceMethod is Curvature

let faster =
    MixedFitOptions(
        Method = MixedModelMethod.AdaptiveQuadrature,
        CovarianceMethod = MixedCovarianceMethod.KnownVariances
    )

let known = GeneralizedLinearMixedModel.Fit(answers, faster).GetFitOrThrow()
let small = easyError known // About 0.64
```

- **How much it matters.** We simulated 1,000 data sets of 200 people with a standard deviation of 2 between them, and
  fitted each with 25 nodes. With two answers each, a 95% interval from `KnownVariances` held the true difference between
  the questions in 90.8% of the sets. One from `Curvature` held it in 96.0%. The [method page](https://github.com/axiotypic/axiotypic-dotnet/blob/main/site/methods/regression/logistic-poisson-mixed-models.qmd#standard-errors)
  has more designs. For Poisson counts the two formulas differ less.
- **Time.** The derivatives need two evaluations of the gradient for each coefficient and each variance parameter. They
  took a fifth to a quarter of the time of the [fits above](#counts-with-few-observations-per-group). The estimates do
  not depend on the formula, so choose `KnownVariances` if you only compare likelihoods. A bootstrap leaves the
  derivatives out of its refits.
- **Singular fits.** A direction in which the groups do not vary stays without variance, so the standard errors take
  that zero as known. They can be too small if the true variance is not zero. In 1,000 simulated sets with four answers
  each and a slope for each person, 647 fits were singular. Their intervals for the slope held the true value in 91.8% of
  cases, and those from `KnownVariances` in 84.4%.
- **When there is no usable result.** The second derivatives can fail to give a covariance matrix, for example if each
  person gives only one answer. The data then say nothing about the variance between people. The fit has the errors of
  `KnownVariances`, and `CovarianceMethod` and the printed table say so.
- **Gaussian fits** always have `KnownVariances`. Use the [small-sample tests](#small-sample-inference) for them. A
  request for `Curvature` throws `ArgumentException`.

### Search from several starting points

A likelihood can have several maxima. One search can stop at a lower one, and the estimates can then be far from those
at the highest. With `UseSeveralStarts`, the solver also searches from other starting points. It keeps the usual result
unless the log likelihood of another is more than 0.01 higher.

Here each of four schools has two groups of students. Each group answered 20 questions after some hours of practice.

```csharp
var correct = Series.Create([18, 19, 17, 17, 3, 2, 3, 10], name: "correct");
var hours = Series.Create([14d, 10, 10, 12, 4, 0, 6, 3], name: "hours");
int[] schools = [1, 2, 3, 4];
var school = Series.Create([1, 1, 2, 2, 3, 3, 4, 4], name: "school", categories: new CategorySet<int>(schools));
var scores = Binomial(correct, 20).On(Intercept + hours + Varying(Intercept, school));

var usual = GeneralizedLinearMixedModel.Fit(scores).GetFitOrThrow();
var (first, slope) = (usual.LogLikelihood, usual.Coefficients[1]); // -22.79 and 0.35

var options = new MixedFitOptions { UseSeveralStarts = true };
var wider = GeneralizedLinearMixedModel.Fit(scores, options).GetFitOrThrow();
var (second, other) = (wider.LogLikelihood, wider.Coefficients[1]); // -21.72 and -0.04
```

```fsharp
let correct = Series.Create([| 18; 19; 17; 17; 3; 2; 3; 10 |], name = "correct")
let hours = Series.Create([| 14.; 10.; 10.; 12.; 4.; 0.; 6.; 3. |], name = "hours")
let schools = [| 1..4 |]
let school = Series.Create([| 1; 1; 2; 2; 3; 3; 4; 4 |], name = "school", categories = CategorySet<int>(schools))
let scores = Binomial(correct, 20).On(Intercept + Effect hours + Varying(Intercept, school))

let options = MixedFitOptions(UseSeveralStarts = true)
let wider = GeneralizedLinearMixedModel.Fit(scores, options).GetFitOrThrow()
let slope = wider.Coefficients[1] // About -0.04
```

In the usual fit, practice explains all differences between the schools, and the variance between them is zero. In the
other fit, the schools differ, with a standard deviation of 1.96, and practice has almost no effect. The log likelihoods
differ by only 1.1, so these few data do not rule out either explanation.

- **When to use it.** Lower maxima are most common if a slope varies between a few groups, or if a predictor differs more
  between the groups than within them. In 4,427 simulated sets of counts with varying slopes or two groupings, the usual
  fit was at a lower maximum in 71. With this setting, 6 were. The largest error in the log likelihood fell from 6.8 to
  1.6. We compared each fit with searches from 31 other points, and many of the sets were difficult on purpose.
- **Time.** These fits took about six times as long.
- **Groups with only zeros or only successes.** The likelihoods of counts are approximations. For such groups, they can
  be too high at very large variances, and a higher value is then no proof of a better fit. This is common with yes/no
  answers. Do not trust a result with a very large variance. Check if the
  [groups separate the answers](#groups-that-separate-the-answers). If the model has one deviation for each group, use
  [adaptive quadrature](#counts-with-few-observations-per-group) and repeat the fit with more nodes.
- **No result.** If a search runs out of iterations at a higher likelihood than every fit, the result is `NotConverged`.
  Increase `MaxIterations`.
- **Gaussian fits** already search again if the residuals suggest a higher maximum. With this setting, they always do.
- **Bootstraps.** `ParametricBootstrapTest.Compare` fits each new data set with the usual search. Use
  `CompareMixedRecorded` with `RefitPolicy.InheritObserved` to refit with the settings of your fits.
- **Saved files.** Neither a fit nor its record stores this setting. It is false in a record that you load.

### Groups that separate the answers

With yes/no data, every group can give the same answer in all its rows. A larger standard deviation between the groups
then fits those rows even better, and the data may set no upper limit on it. `IsSeparated` is true if this can happen.
The printed fit then has a warning.

Here ten people each answer four questions. Four people get all of them right, and six get none right.

```csharp
int[] correct = [4, 4, 4, 4, 0, 0, 0, 0, 0, 0];
int[] right = [.. correct.SelectMany(n => Enumerable.Range(1, 4).Select(question => question <= n ? 1 : 0))];
var isRight = Series.Create(right, name: "right");
int[] everyone = [.. Enumerable.Range(1, 10)];
int[] ids = [.. everyone.SelectMany(id => Enumerable.Repeat(id, 4))];
var person = Series.Create(ids, name: "person", categories: new CategorySet<int>(everyone));
var quiz = GeneralizedLinearMixedModel.Fit(Bernoulli(isRight).On(Intercept + Varying(Intercept, person))).GetFitOrThrow();
var separated = quiz.IsSeparated;                              // true
var spread = Math.Sqrt(quiz.Varying[0].Covariance[0, 0]);      // 59
```

```fsharp
let correct = [| 4; 4; 4; 4; 0; 0; 0; 0; 0; 0 |]
let isRight = correct |> Array.collect (fun n -> Array.init 4 (fun question -> if question < n then 1 else 0))
let ids = Array.init 40 (fun row -> 1 + row / 4)
let person = Series.Create(ids, name = "person", categories = CategorySet<int>([| 1..10 |]))
let answers = Bernoulli(Series.Create(isRight, name = "right")).On(Intercept + Varying(Intercept, person))
let quiz = GeneralizedLinearMixedModel.Fit(answers).GetFitOrThrow()
let separated = quiz.IsSeparated // true
```

The number 59 comes from the approximation, not from the data. With 7, 25 and 51 quadrature nodes, the standard
deviation is 156, 712 and 27. Without an approximation, the log likelihood rises toward −6.73 as the standard deviation
grows, and never reaches it. So no standard deviation is the best one.

- **What it checks.** Each row must have only successes or only failures. Its fitted probability, without the offset,
  must be above one half for successes and below it for failures. If you then multiply all coefficients and deviations by
  the same number above one, every probability moves closer to its answer. So the likelihood stays above a positive value
  however large the deviations become.
- **What it means.** Do not rely on the size of the standard deviations or of the coefficients, which grow with them. We
  simulated data with one varying intercept and integrated the likelihoods numerically. Of 1,194 Laplace fits, 80 were
  separated. In 73 of these, no standard deviation was the best. In the other 7, one was, but a 95% likelihood interval
  for it had no upper end. In 130 separated fits with varying slopes or two groupings, we made all effects larger
  together. The interval for that scale had no upper end in 128.
- **What to do.** Collect more answers from each group, if they can differ. A
  [Bayesian model](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian/README.md#fit-hierarchical-models)
  can limit the standard deviation with a prior. For an average effect over all groups, fit a logistic regression without
  varying terms and allow for the groups in its [standard errors](#groups-of-rows).
- **What it can miss.** If `IsSeparated` is false, the data can still leave the standard deviation without a limit. This
  is common with one yes/no answer from each group.
- **Large values without separation.** A fit that is not separated can also have a standard deviation that is much too
  large. See [Standard deviations that Laplace overestimates](#standard-deviations-that-laplace-overestimates).
- **Fits from a file.** The check needs the training rows, so `IsSeparated` throws `InvalidOperationException` for a
  loaded binomial fit. It is false for every Gaussian and Poisson fit.

### Small-sample inference

For a successful Gaussian ML or REML fit with an interior covariance estimate, use a
Satterthwaite t test for a population coefficient or a linear combination. In the balanced
example above the four schools give three degrees of freedom for the REML intercept test.

```csharp
var intercept = fit.GetCoefficientTest(0);
var interval = intercept.GetConfidenceInterval(); // two-sided 95% interval
var mean = Contrast.ForColumn(fit.Schema.Columns[0]);
var test = fit.TTest(mean.EqualTo([3.0]));         // test a nonzero value
```

For several rows, `fit.Estimate(contrast)` returns their estimates and joint covariance.
Index the result to test a row against zero. For example, with an intercept and age as the
first two population coefficients, test both together with the following code.

```csharp
var both = Contrast.Stack(Contrast.ForColumn(fit.Schema.Columns[0]),
                          Contrast.ForColumn(fit.Schema.Columns[1]));
var joint = fit.WaldTest(both.EqualTo([0.0, 0.0]));
var df = joint.DenominatorDegreesOfFreedom;
```

Degrees of freedom are approximate and can differ by contrast. The calculation uses the observed information for the
variance parameters, including residual scale uncertainty. It leaves `fit.Covariance` unchanged. The first request
computes and caches the derivatives. They are exact, and Newton steps first move the variance parameters from the fitted
values to the maximum of the likelihood. The degrees of freedom therefore stay accurate when the group variance is many
orders of magnitude larger than the residual variance. The estimate and its standard error come from the fit itself. If
the fit stopped early, they keep its error.

Singular fits cannot supply these tests, and a request throws `InvalidOperationException`. Use the
[Kenward-Roger adjustment](#singular-fits) for them.

Poorly identified covariance parameters also give this exception. For example, two rows per group at the same two
predictor values cannot identify an unstructured intercept and slope, and two terms for the same groups share one
variance. If the population columns can fit every group mean, the data say nothing about the variance between the
groups. If they can fit the intercept or the slope of each group separately, the data say nothing about the covariance
between a varying intercept and slope. This applies even where the contrast variance is estimable. Remove the redundant
term to test the contrast. When the residual variance is very small, rounding can hide such a redundancy between a
varying slope and a repeated intercept.

A request also throws if the test has fewer than 0.01 degrees of freedom, where the t and F distributions of the library
start. The data then say almost nothing about the variance of the contrast. This can happen when the population columns
take up nearly all differences between a few groups.

A request also throws when the fit is too far from the maximum, or when the maximum has a group variance of zero that
the fit did not reach. An identified model can fail in this way after a fit with a loose `tolerance`. Refit it with a
smaller one. If the new fit is singular, use the [Kenward-Roger adjustment](#singular-fits).

A steep trend over a predictor that is far from zero, such as a time in Unix seconds, has an intercept and a slope
whose terms nearly cancel. If those terms are more than about 1e14 times the residual standard deviation, rounding can
change the fit itself. Every small-sample test then throws. Subtract an origin from the predictor and fit the model again.
[Very large offsets](#very-large-offsets) give the same exception, because the intercept has to cancel them.

A joint F test requires [independent restrictions](#test-coefficients-and-terms). A single restriction gives the squared
t statistic. For multiple restrictions, each row and target are divided by the largest absolute coefficient in the row
before the covariance is decomposed. Changing the units of a restriction therefore preserves both the F statistic and
the denominator degrees of freedom. For comparison with other implementations, use the same normalized rows. Component
degrees of freedom that agree within a relative `1e-4` share their mean, including values below two.

#### Kenward-Roger adjustment

For a Gaussian REML fit, use `fit.KenwardRoger` to account for the uncertainty of the
variance components in both the population covariance and the reference distribution.

```csharp
var kr = fit.KenwardRoger;
var adjusted = kr.Covariance;
var interceptTest = kr.GetCoefficientTest(0);
var interval95 = interceptTest.GetConfidenceInterval();
var contrastTest = kr.TTest(mean.EqualTo([3.0]));
var jointTest = kr.WaldTest(both.EqualTo([0.0, 0.0]));
var scaledF = jointTest.Statistic;
var multiplier = jointTest.Scaling;
```

The first request computes and caches the adjustment. The original `fit.Covariance` and Satterthwaite tests remain
available. The t test uses the adjusted standard error. A single restriction gives its squared t statistic with
scaling one. For independent joint restrictions the reported F statistic includes the moment-matched multiplier.
Degrees of freedom depend on the restrictions. ML and count models require a different method. Unidentifiable variance
components cannot supply the adjustment. The components count as unidentifiable if rounding could change the adjusted
variances or the degrees of freedom by more than about 1%. A test with fewer than 0.01 degrees of freedom has no result.
The calculation needs memory that grows with the square of the number of group effects, and works for at most 46,340 of
them. In each case the request throws `InvalidOperationException`.

The implementation uses the linear covariance components of the Gaussian model and expected
REML information. It factors the penalized system of the group coordinates alone and then projects the population
columns off the group effects. This avoids an observation-by-observation covariance matrix. It supports diagonal and
unstructured blocks and crossed groups. See [Kenward and Roger (1997)](https://doi.org/10.2307/2533558) and
[Halekoh and Højsgaard (2014)](https://doi.org/10.18637/jss.v059.i09).

The [reference script](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/mixed_models.R)
checks both approximations against [lmerTest](https://doi.org/10.18637/jss.v082.i13) and
[pbkrtest](https://hojsgaard.github.io/pbkrtest/reference/kr-modcomp.html). A
[second script](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/mixed_models.jl)
repeats the tests with [MixedModelsSmallSample.jl](https://github.com/ArnoStrouwen/MixedModelsSmallSample.jl), a
separate implementation in Julia.

#### Singular fits

A *singular* fit has fewer independent sources of group variation than the model allows. A variance of zero or a
perfect correlation between two group effects can cause this. The solver also flags estimates near this boundary.
This is common with few groups and does not show that the groups are equal. If the Kenward-Roger adjustment is
available, check `IsFitSingular` on the test. This example assumes a model with an intercept and an arm coefficient.

```csharp
var arm = fit.KenwardRoger.GetCoefficientTest(1);
if (arm.IsFitSingular)
{
    Console.WriteLine("The fit is singular. See the limits below before you rely on this test.");
}
```

- **Method.** The adjustment uses the fitted covariance, and still counts every variance and covariance as uncertain. So
  does [pbkrtest](https://hojsgaard.github.io/pbkrtest/reference/kr-modcomp.html), and the tests of the library compare
  the two. The result does not jump as a group variance reaches zero.
- **Limits.** The method has no firm theory behind it for a singular fit. See section 7 of [Halekoh and Højsgaard
  (2014)](https://doi.org/10.18637/jss.v059.i09). Over all data sets in simulations with 6 to 20 groups, the test
  rejected a true hypothesis 0.0% to 5.1% of the time at a level of 5%. The low rates came from few groups that differ
  little, where the test can also miss a real effect. If the groups differ a lot but look alike by chance, a singular
  fit hides that, and the test for that data set can reject too often.
- **Keep the terms of your design.** Do not remove a group term only because its estimated variance is zero. Without the
  term, the test counts the rows of a group as independent. In one simulated example with six groups of five rows in two
  arms, that raised the degrees of freedom from 4 to 28 and lowered the p-value from 0.077 to 0.025.
- **Satterthwaite tests.** They give an error for a singular fit. Their usual formula ignores a variance of zero, which
  has the same effect as removing the term.

#### Bootstrap comparisons of mixed models

For a nested comparison of population terms, use a parametric bootstrap of the likelihood
ratio. Start with a full specification containing a population term named `x`. Fit both
Gaussian models by ML. For binomial or Poisson models, use `MixedModelMethod.Laplace`, or
`MixedModelMethod.AdaptiveQuadrature` with the same number of nodes for both. The refits use the same method.

```csharp
var reduced = spec.Without(spec.Design.Schema.Term("x"));
var small = GeneralizedLinearMixedModel.Fit(reduced, MixedModelMethod.MaximumLikelihood).GetFitOrThrow();
var large = GeneralizedLinearMixedModel.Fit(spec, MixedModelMethod.MaximumLikelihood).GetFitOrThrow();
var comparison = ParametricBootstrapTest.Compare(small, large, replicates: 999, seed: 123);
```

Keep the grouping, local designs and covariance structure fixed. Each replicate samples fresh deviations under the
reduced fit, simulates one response with the original offsets and trial counts, and refits both models. Results are
reproducible across worker counts. Inspect `Failed` before reporting `PValue`. Any failed replicate makes it `NaN`. Use
`LowerBound` and `UpperBound` to see how much the failures could affect the result.

Very large Gaussian means or offsets lose digits here for the [same reason](#resampling-tests-with-large-means) as
without groups. They also leave rounding in the likelihood of the fits that you supply. The test then fits each model
again, to the response less the offsets and the means of that model. `Statistic` is the likelihood-ratio statistic of
these new fits, so it can differ from the one for yours. For k coefficients, the limit is about k + 3 times lower
than without groups. The simulation still draws group deviations and uses the new population means, so `NoiseOnly`
is false. With `CompareMixedRecorded`, `CenteredFit` on each set of refits records this preliminary step.

For replay, replicate i uses Philox child i with the seed in the low 64 bits and 0x4D495842 in the high 32 bits.
By default both refits use the original method and factorization with the usual iteration limit and tolerance.
In observed and simulated comparisons, likelihood-ratio statistics within
`1e-12 × (1 + |reduced log likelihood|)` of zero count as ties. For counts the tie tolerance is at least `1e-8` to
allow for the inner and outer optimizations. A larger negative difference invalidates the comparison.

### Predict for fitted groups

`PredictPopulationMean(rows, offset)` applies the inverse link with all group deviations set
to zero. With a nonlinear link this generally differs from the mean integrated over new groups.
For a known group, transform the population and local designs with their respective training
schemas and supply one mapping per fitted block. For example, reorder three of the rows above.

```csharp
var subset = spec.SelectRows([9, 1, 0]);
var local = subset.Varying[0];
var mapped = fit.Varying[0].ForRows(local.Design, local.Groups);
var predictions = fit.PredictMean(subset.Design, [mapped]);
```

In F#, reuse the [school model](#fit-a-mixed-effects-model). Row 9 belongs to school 4, and rows 1 and 0
belong to school 1. The conditional means are about 6.85, 1.15 and 1.15. The shared mean is 4 in all three rows.

```fsharp
let subset = spec.SelectRows(ReadOnlySpan [| 9; 1; 0 |])
let local = subset.Varying[0]
let mapped = fit.Varying[0].ForRows(local.Design, local.Groups)
let predictions = fit.PredictMean(subset.Design, ReadOnlySpan [| mapped |])
let shared = fit.PredictPopulationMean(subset.Design)
```

For fresh keys use the original `GroupIndex<T>.Map` lookup. Unknown keys fail. Declared levels absent from training
have zero conditional mode. Supply fresh offsets when the specification has an offset. Binomial means and residuals use
proportions. `FittedValues` and `Residuals` condition on the group modes.

A [predictor](#make-a-small-file-for-predictions) does all of this from one data frame.

### Very large offsets

A Gaussian fit subtracts its offsets from the response. Next to an offset of 1e16, a `double` has no room for a response
such as 4.5. So if an offset is more than about a million times the residual standard deviation, a mixed model does not
subtract it on its own. It first fits the same model without groups. Then it subtracts the offsets and the means of that
model together, and rounds only what is left. It fits the groups to that, and adds the means again at the end. It does the
same if a smaller offset follows a predictor that is far from zero, because the coefficients are then very large too.

The groups can explain most of the variation. The fit then needs a first search to find out that the offsets are too
large, and a second search to give the result. `Iterations` counts both, and `maxIterations` limits both together.

If you add a number to every offset of a model with an intercept, only the intercept changes. The other coefficients,
`FittedValues`, `Residuals`, `Dispersion`, `LogLikelihood` and the group effects stay the same, apart from their last
digits. The same is true if a predictor can cancel what you add.

Some results still need smaller offsets:

- **Predictions.** `Coefficients` has one `double` for each coefficient. If the terms of a row almost cancel, with its
  offset or with each other, the rounding of the coefficients is left in the mean. In a model with offsets, a row gives
  `InvalidOperationException` if this error could be more than 0.01 residual standard deviations and the mean would also
  have fewer than about ten correct digits. For most models that starts at offsets of about 1e14 residual standard
  deviations. `PredictMean` and `PredictPopulationMean` do this, and a loaded fit and a predictor refuse the same rows.
- **Tests.** The [small-sample tests](#small-sample-inference) throw earlier if there are many rows. With 100 rows, they
  start at offsets of about 1e13 residual standard deviations.
- **Models without an intercept.** If the offsets are more than about 1e26 residual standard deviations, the rounding of
  the means of the first model can be too large. The fit then returns `NotConverged`. This starts at smaller offsets if
  two predictors nearly repeat each other, or if one is far from zero.
- **Responses that the model fits exactly.** The residuals are then only rounding, so any offset is large next to them.
  If the offsets are no more than about a million times the smallest difference between two responses, the fit takes
  their rounding for noise. With larger offsets, the result is the one without offsets, which is often `NotConverged`.

To get these results, subtract a common number from every offset and fit the model again. With an intercept, that changes
only the intercept. Without one, subtract a multiple of a predictor.

Smaller offsets do not help if the groups differ by very much. The responses then have few digits left for the residuals,
and the fit can return `NotConverged`. With one grouping, this starts when the groups differ by about 1e13 residual
standard deviations, or by about 1e10 if each group also has its own slope. With two groupings, it starts at about 1e6,
and `LogLikelihood` can have an error of a few tenths. This happens without offsets too.

### Save and load a mixed-effects fit

This uses the `fit` from [Fit a mixed-effects model](#fit-a-mixed-effects-model). The file holds the estimates, the group
covariances and modes, the schemas and the group keys.

```csharp
using (var file = File.Create("mixed.fit"))
{
    fit.Save(file, includeKenwardRoger: true);
}

using var saved = File.OpenRead("mixed.fit");
var loaded = GeneralizedLinearMixedModel.Load(saved);
var effects = loaded.Varying[0];
var keys = ((GroupIndex<int>)effects.Groups).Map([4, 1]);
var known = effects.ForRows(effects.Schema.Transform(2), keys);
var forSchools = loaded.PredictMean(loaded.Schema.Transform(2), [known]);
var forNewSchool = loaded.PredictPopulationMean(loaded.Schema.Transform(1));
var interceptTest = loaded.GetCoefficientTest(0);
```

```fsharp
open System.IO

let saveMixed (model: MixedModelFit) path =
    use file = File.Create path
    model.Save(file, includeKenwardRoger = true)

let predictSchools path (schools: int array) =
    use file = File.OpenRead path
    let loaded = GeneralizedLinearMixedModel.Load file
    let effects = loaded.Varying[0]
    let keys = (effects.Groups :?> GroupIndex<int>).Map(ReadOnlySpan schools)
    let local = effects.Schema.Transform(schools.Length)
    let known = effects.ForRows(local, keys)
    loaded.PredictMean(loaded.Schema.Transform(schools.Length), ReadOnlySpan [| known |])

saveMixed fit "mixed.fit"
let forSchools = predictSchools "mixed.fit" [| 4; 1 |] // About 6.85 and 1.15
```

The F# cast to `GroupIndex<int>` uses the type of the school keys in training. Each design has only an intercept,
so `Transform` takes a row count. For a design with predictors, pass a frame containing those predictors instead.

Use `effects.Schema` and `effects.Groups` in place of `effects.Block`, which holds training rows. A key that the model
did not see is an error, as before. For a new group, use `PredictPopulationMean`.

The loaded fit calculates its results from exactly the same numbers as the original. The last digits can still depend
on the processor, the operating system and the version of .NET, as they do without a file.

| After a reload | Members |
| --- | --- |
| Works | `PredictMean`, `PredictPopulationMean`, `ForRows`, `Save` and every property that is not listed below |
| Null for Laplace fits | `IsVariationOverestimated` |
| Works for Gaussian fits | `Estimate`, `GetCoefficientTest`, `TTest` and `WaldTest`, which use Satterthwaite's method |
| Works if the file was saved with `includeKenwardRoger` | `KenwardRoger` |
| Works if the model was fitted after version 0.26.0 | `ModeErrors`. Check `HasModeErrors` first. |
| Needs the training rows | `Specification`, `FittedValues`, `Residuals`, `Block`, `ParametricBootstrapTest` and, for a binomial fit, `IsSeparated` |

A member that needs the rows throws `InvalidOperationException` with a message that starts with `TrainingDataRequired`.
Check `fit.HasTrainingRows` first if your code accepts both kinds of fit. `fit.TrainingData` describes the file, so it is
`Derived` for every Gaussian fit, with or without its rows.
If a fit has no small-sample tests of a kind, a loaded copy gives the same error. Version 0.24.0 had no Kenward-Roger
adjustment for a singular fit, so a file from that version cannot give one. Fit the model again.

- **Older files.** A fit of counts from version 0.25.0 or earlier keeps the standard errors that it was saved with. Its
  `CovarianceMethod` is `KnownVariances`. Fit the model again for the [present ones](#standard-errors-for-counts). A mixed
  fit from version 0.26.0 or earlier has no `ModeErrors`, even after you save it again.
- **Time and memory.** `Save` prepares the Satterthwaite tests of a Gaussian fit, as the first test does. The
  Kenward-Roger adjustment needs memory that grows with the square of the number of group effects, so you ask for it.
  In a test with 1,500 rows and 300 groups of two effects, it allocated 6.3 MB and the Satterthwaite tests 0.9 MB. The
  file had 8.8 KB with the adjustment and 8.1 KB without it.
- **Privacy.** The file has no training rows, but it can reveal values in them. A mode describes one group, and a group
  key can name a person. For a Poisson model with one varying intercept, the file alone gives the total of the responses
  in each group. It also does for a binomial or Gaussian model with one varying intercept and no predictors. If a group
  has only one row, the total is its response. In other count models with one group for each row, someone with the file
  and the other inputs (predictors, offsets and trial counts) may recover every response. `fit.TrainingData` is `None`
  for counts all the same. For a Gaussian fit it is `Derived`, because the matrices for the tests are sums over the rows.
  See [the fields of a mixed
  fit](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/saved-files.md#a-mixed-effects-fit).
- **Errors and limits** are those of [other fits](#save-and-load-a-fit). Also, `Save` throws `NotSupportedException`
  with a message that starts with `InvalidValue` if the squares of a predictor overflow, for values above about 1e154.
  It writes nothing. Divide the predictor by a constant and fit again. With `includeKenwardRoger`, the message starts
  with `LimitExceeded` if the fit has more than 46,340 group effects, such as an intercept for each of that many groups.

### Estimation and limits

The Gaussian solver uses [profiled penalized least squares](https://doi.org/10.18637/jss.v067.i01). It writes the
group deviations as a repeated lower triangular factor times spherical coordinates. It profiles out those coordinates,
the population coefficients and the residual variance. For counts a damped Newton iteration finds the conditional
mode at each outer trial. The Laplace criterion includes the log determinant of the conditional curvature. Its
analytic gradient accounts for changes in the mode. This approximation can be inaccurate with few observations
per group, especially for binary data. [Adaptive quadrature](#counts-with-few-observations-per-group) adds the
correction of [Pinheiro and Bates (1995)](https://doi.org/10.1080/10618600.1995.10474663) to it, with nodes that follow
the mode and the curvature of each group. Its gradient includes the movement of the nodes.

The solver factors the population design as `X = QR`, works with the
[orthonormal columns](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Regression/PopulationColumns.cs)
of `Q` and transforms the estimates and their covariance back. This preserves precision when
predictors lie far from zero, such as a calendar year and its square, or are strongly correlated.

Both paths use L-BFGS-B to search over a triangular factor `L` of each group covariance `S = LL'`, with nonnegative
diagonals. The solver also factors the local design of an unstructured block as `Z = QR` and searches for the
covariance `RSR'` of the effects of `Q`. This is the same model, so you need not center a predictor to fit an intercept
and a slope that vary together. The estimates and the group modes use the original columns.

For each local column, the optimizer multiplies the corresponding row of the covariance factor by the column's largest
absolute value. For count models it also searches over the coefficients of the population `Q`, each multiplied by the
largest absolute value in its column. This keeps a change of measurement units from shrinking the gradient enough to
trigger early convergence.

The likelihood depends on relative changes of a very large factor, so its gradient can meet an absolute tolerance
too early. When a search converges, the solver multiplies each derivative by the scaled diagonal of its row. If a
product exceeds 0.1, it measures the factor in units of its own size and searches again. This limits the error in a
standard error to about 5% for two groups and less for more. `ProjectedGradientNorm` and `tolerance` use these scaled
coordinates. Estimates, covariance matrices and group modes use the original units.

A search also stops when a factor is within the tolerance of zero, whatever its derivative. The
solver applies the same check there and searches again in smaller units if the product exceeds
0.1. Those units work only for tolerances up to 0.2, so `Fit` treats a larger `tolerance` as 0.2.

A search can also stop at a singular covariance that is not a maximum. A zero column of `L` has a zero derivative, even
if a larger variance in some direction would improve the fit. So when a scaled diagonal is below `1e-4`, the solver
takes the derivative `G` of the negative log likelihood with respect to `S`. At a maximum of the likelihood, this matrix
has no negative eigenvalue. If it has one, the solver adds variance in the direction of its eigenvector. If the
likelihood improves, it searches again from there.

A search can stop too early for a second reason, often where a correlation is 1 or -1. The derivative with respect to
all entries of `L` is `2GL`, which is zero at a maximum. The search sees only its lower triangle, because `L` has no
entries above the diagonal. If the first column of `L` is zero, for example, the likelihood may still improve if the
other columns rotate into the first row. The result would then depend on the order of the varying columns. So the solver
also calculates the rest of `2GL`. If an entry exceeds 100 times the tolerance in the scaled coordinates, it moves `L`
against `2GL` and makes the result triangular again. If the likelihood improves by more than about `1e-10`, it searches
again from there. The factor of 100 leaves ordinary fits alone. Only a singular or nearly singular `S` can hide a
derivative that large.

Each of these restarts counts as an iteration. They find a better value near the point where a search stopped. If the
likelihood has more than one maximum, the result can still depend on the order of the columns.

The likelihood of a Gaussian model can have several maxima. This is most likely with few groups, or if a predictor
differs more between the groups than within them. At a lower maximum, the residuals can hold most of the variation
between the groups, and `Dispersion` is then far too large. So after the first search, the solver compares the residual
variance with the variance within the groups. That takes one more evaluation of the likelihood. The solver searches
again if the residual variance is the larger one. It also does this if fewer than 10 rows are left after subtracting
the numbers of coefficients and group deviations, because the variance within the groups is then too uncertain.

To search again, it evaluates the likelihood and its slope for group deviations of 12 sizes, from 0.03 to 10,000
residual standard deviations. It starts a search from each size that is better than the sizes next to it. If the slopes
show a maximum between two other sizes, it starts one from the better of them. With several varying terms, it also does
this for each term while the others stay small. Each column of `Covariance.Diagonal` is a term of its own.

The first step of a search can be long. It can cross a low point to a maximum that is only a little higher than the
start, and miss a better one nearby. So if a search ends beyond the sizes next to its start, the solver starts there
again and stays between those sizes until it finds a maximum. It then continues without these limits.

At these sizes, the columns of a term have no correlations. A maximum with a strong correlation may not show there. So
for each `Covariance.Unstructured` term with two or more columns, the solver also searches from points with correlations
close to 1 or -1. The group deviations there are 10 or 100 residual standard deviations, and the other terms stay small.
A term with two or three columns has a point for each size and each combination of signs. This adds four searches for an
intercept and a slope, and eight for an intercept and two slopes. More columns have too many combinations. The solver
then uses only the one with equal signs, and those where one column after the first has the opposite sign. This adds two
searches for each column, and the result can depend on the order of the rows.

A new result replaces the first only if its log likelihood is more than 0.01 higher. `maxIterations` limits each attempt,
and `Iterations` counts the steps of the attempt that gave the result. With
[`UseSeveralStarts`](#search-from-several-starting-points), the solver always does this for a Gaussian model.

This does not find the highest maximum in every case. We fitted 132,000 random models with one varying intercept, many
of them chosen to be difficult, and compared them with a fine grid of group variances. One log likelihood was 0.04 too
low, and no other was more than 0.01 too low. We also fitted 22,600 small random models with several group variances,
again with many difficult ones. We compared each with more than 100 other searches, 40 of them from random points. 35
results were too low, by up to 5.4. An intercept and a slope vary in all 35. With `UseSeveralStarts`, 19 were too low, by
up to 4.0.

The likelihood of counts can also have several maxima, but these models have no residual variance that suggests a higher
one. Their coefficients are part of the search, so the likelihood at a starting point says little about where a search
from there ends. The solver therefore searches once, unless you set `UseSeveralStarts`. It then adds one start with
standard deviations of 0.03 for all columns. It also adds two for each varying column, with 10 and 30 for that column and
0.03 for the others. All searches start from the coefficients of the fit without groups.

A likelihood can also have no maximum. If the coefficients and the group deviations can match every response, it can
grow without limit as the residual variance goes to zero. Maximum likelihood is more prone to this than REML. The
searches usually find it, and the fit then returns `NotConverged`.

For the [standard errors of counts](#standard-errors-for-counts), the solver takes central differences of the exact
gradient at the estimates, as in section 3.3 of [Stringer (2024)](https://doi.org/10.48550/arXiv.2310.01589). It first
turns the local columns to the principal axes of each `S`, and holds each axis without variance at zero. The result then
does not depend on the order or the origin of the local columns. A step is `1e-4` of a standard error for a coefficient,
and `1e-4` of the size of an axis for a factor. The solver compares the two estimates of each second derivative, one
from each of its parameters. It rejects the matrix if their disagreement could matter, or if the other parameters leave
less than `1e-6` of the information about one of them.

Rounding error in the likelihood can hide its last improvements and stop the line search. The
solver then continues from the same point and
[takes the change in value from the gradient](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Optimization.md#l-bfgs),
which is more accurate.

### Sparse mixed-model factorization

`GeneralizedLinearMixedModel.Fit` selects a sparse Cholesky factor when there are more observed group coordinates
than population coefficients, and the dense factor otherwise. A group with an intercept and a slope contributes two
coordinates. Override this choice to compare fits or account for the structure of a crossed design. With more than
46,340 coordinates the dense matrix does not fit in an array, and the fit returns `NotConverged` with zero iterations.

```csharp
var sparse = GeneralizedLinearMixedModel.Fit(spec, factorization: MixedModelFactorization.Sparse).GetFitOrThrow();
var dense = GeneralizedLinearMixedModel.Fit(spec, factorization: MixedModelFactorization.Dense).GetFitOrThrow();
```

`Factorization` reports the resolved choice. Both strategies support every method and preserve the fitted group order.
Bootstrap refits use each original fit's strategy.

Both strategies factor the system of the group coordinates alone and then project the population
columns off the group effects. The sparse path orders group coordinates by minimum degree, breaking
ties by fitted coordinate. It reuses the symbolic pattern throughout optimization.
The [selected inverse](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Regression/SparseMixedSystem.cs)
supplies the entries needed for each active row's gradient and leverage. Storage follows the nonzeros
in the factor, including fill introduced by elimination. A single random intercept with a fixed
population width uses linear storage in the number of groups. Densely crossed designs can still require quadratic storage.
The optional Kenward-Roger adjustment separately forms dense group projections.

Extremely large or small values can still overflow or underflow when forming cross products or expressing variances in
the original units. If a group mode or covariance overflows, the fit returns `NotConverged`.

It does the same when rounding error in nearly collinear predictors could dominate a standard error.
With n observations, predictors that differ by less than about `n * 2e-16` of their size are rank
deficient. You need not center a year before adding its square. Center a timestamp first if the values cover less
than about a day, because its square has more digits than a `double` can hold. In tests with Unix times that covered
11 minutes, the F statistic of a linear model was wrong by up to 19%, and a mixed model could fail to converge. Higher
powers can also lose their information to rounding when you compute them, so center the predictor first.

Large group effects alone do not prevent a fit. In tests, models with one varying intercept converged
with residuals 1e-8 times as large as the group effects.

For crossed groups, rounding error grows with the number of observations per group and the square of the ratio between
the standard deviations of the group effects and the residuals. In tests, fits with 60 crossed with 16 groups converged
at a ratio of 100,000. More than half returned `NotConverged` at a ratio of a million.

The same ratio limits `ModeErrors` for a group whose rows cannot separate its deviations, such as an intercept and a slope
from one row. In a test with nine groups, the relative error from rounding was at most 1e-7 at a ratio of 40,000 and 0.002
at a ratio of 4 million. At 40 million the fit returned `NotConverged`.

- Missing rows, rank failures, separation and non-convergence give
  [a reason instead of a fit](#handle-a-failed-fit). The solver requires at least two observed groups per block.
- Check `Iterations` and `ProjectedGradientNorm` against the chosen work limit and tolerance.
  Convergence is a local criterion. It cannot establish that all variance components are identifiable, or that the
  likelihood has no higher maximum elsewhere.
- `IsSingular` flags a factor diagonal whose product with the largest absolute value in its local column is below
  `1e-4`, relative to residual scale for Gaussian models. For an unstructured block these are the columns of `Q`, so the
  flag does not depend on the origin of a predictor. Zero variance is a valid boundary estimate.
- `IsSeparated` flags a binomial fit whose [groups separate the answers](#groups-that-separate-the-answers). The data may
  then set no upper limit on a variance.
- `IsVariationOverestimated` flags a [Laplace fit](#standard-deviations-that-laplace-overestimates) whose variance is too
  large. It covers models with one or two deviations in each row.
- The [tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/MixedModelTests.cs)
  include closed-form balanced designs and independent
  [R fixtures](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/mixed_models.R)
  from [lmer](https://lme4.github.io/lme4/reference/lmer.html) and
  [glmer](https://lme4.github.io/lme4/reference/glmer.html) with one quadrature point.
  Running the .NET tests requires no R installation.
