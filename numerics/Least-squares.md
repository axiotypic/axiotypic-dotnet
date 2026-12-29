# Least squares and multiple linear regression

Use `LeastSquares` when you already have the design matrix. Use `MultipleLinearRegression` when you have
predictors and want coefficient tests, covariance, an overall F test or predictions. Both fit one response per
observation in double precision.

## Reuse a design

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using System.Numerics.Tensors;

double[] data = [1, 0, 1, 1, 1, 2, 1, 3];
var design = new ReadOnlyTensorSpan<double>(data, [4, 2]);
var solver = LeastSquares.Create(design);
double[] first = [1, 3, 5, 7];
double[] second = [5, 4, 3, 2];
var a = solver.Solve(first);  // coefficients [1, 2]
var b = solver.Solve(second); // coefficients [5, -1]
```

`LeastSquares.Solve(design, first)` factors and solves once. The solver owns its copy of the design and its factors.
Each result owns its coefficients, fitted values and residuals. Responses may be spans or rank-one tensor views. Strided
and transposed designs are read in logical row and column order.

The coefficients minimize the Euclidean norm of the residual vector. `Residuals` contains observed minus fitted
responses, in observation order. Compensated arithmetic can preserve residuals that would be lost by subtracting rounded
fitted values. `ResidualNorm` can remain finite when `ResidualSumOfSquares` overflows. A fit also keeps the scale of
any residual that would overflow or lose digits in the subnormal range. `RelativeResidualDifference(other)` uses that
scale to compare two fits with aligned rows, even if individual entries of `Residuals` round to zero or infinity.

## Minimum-norm solutions

When columns are dependent or there are fewer observations than coefficients, many coefficient vectors can have the
same residual norm. Use [`SvdFactorization`](Linear-algebra.md#singular-value-decomposition) to select the shortest
coefficient vector in the retained singular subspace.

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using System.Numerics.Tensors;

var design = new ReadOnlyTensorSpan<int>([1, 2, 2, 4, 3, 6], [3, 2]);
double[] response = [5, 10, 15];
var fit = LeastSquares.SolveMinimumNorm(design, response);
// Coefficients ≈ [1, 2], rank 1, residual degrees of freedom 2.
```

Every pair satisfying x₁ + 2x₂ = 5 fits these data exactly. Of those pairs, [1, 2] has the smallest Euclidean norm.
Rescaling a column changes which vector is shortest, so the SVD uses the design in its original units. Include a
constant column yourself if needed. The solver accepts the same response shapes as the QR solver.

`relativeTolerance` is a finite nonnegative fraction of the largest singular value. The SVD applies this cutoff
in the original units. When one column has much smaller entries than the others, the SVD can discard a direction
even when the column-scaled QR solver accepts the design. To retain that direction, consider rescaling the column
or using a smaller `relativeTolerance`.

Increasing the tolerance can remove poorly determined directions at the expense of a larger residual. `Rank`
counts the retained directions and `DegreesOfFreedom` is the observation count minus that rank. Fitted values and
compensated residuals are evaluated with the supplied matrix and returned coefficients. For repeated responses use
`SvdFactorization.Create(design)` once and call `Solve` on the result.

## Fit a model

```csharp
using Axiotypic.Numerics.Statistics;
using System.Numerics.Tensors;

double[] data = [0, 0, 1, 1, 2, 0, 3, 1, 4, 0, 5, 1];
var x = new ReadOnlyTensorSpan<double>(data, [6, 2]);
double[] y = [3, 4, 7, 9, 10, 12];
var fit = MultipleLinearRegression.Fit(x, y);
double prediction = fit.Predict([6, 1]); // approximately 13.9583
var test = fit.GetCoefficientTest(1);     // first slope, estimated as 1.875
var (lower, upper) = test.GetConfidenceInterval(0.95);
```

The first column here is a continuous predictor and the second is a zero-or-one indicator. The first slope estimates the
change in the response per unit increase of that predictor while holding the indicator fixed. `Predict` takes predictors
in the original order. The fitted intercept is supplied by the model.

If you only need predictions, `MultipleLinearRegression.FitPredictor(x, y)` returns the intercept,
slopes and a `Predict` method from the same scaled solve. It skips the fitted values, residual
statistics and covariance, and its size depends only on the number of predictors.

Call `Predict` instead of forming the dot product from the reported slopes. It keeps the origin shifts and scales of the
solver, so it stays accurate for features with large offsets and for a slope that rounds to zero. When terms cancel or
leave the range of a double, it computes the row again with exact sums, which can allocate temporary integer storage.

| Convention | Default | `includeIntercept: false` |
| --- | --- | --- |
| Coefficients | Intercept then slopes | Slopes only |
| Coefficient index 0 | Intercept | First slope |
| Total sum of squares | About the response mean | About zero |
| Total degrees of freedom for n observations | n − 1 | n |

For a design schema, Gaussian response, fixed offsets or term tests, use the
[Regression project](src/Axiotypic.Numerics.Regression/README.md). It uses these same solvers.

Use `EstimateLinearCombination(weights)` to include an arbitrary intercept weight in a linear
function of the coefficients. The solver applies that weight to both the predictor translations and
the response origin. This avoids cancellation in the rounded intercept for large predictor origins.
`LogResidualNorm` uses the scaled norm, so the logarithm can stay finite when the norm overflows.

`ApplyCovarianceFactor(weights, destination)` transforms a row of coefficient weights into scaled QR coordinates,
including the estimated residual standard deviation. Supply one element per fitted coefficient in both spans. The
output norm is the standard error of that linear combination. The dot product of two outputs gives their covariance.
The fit retains its rank-by-rank factor for these calculations. This avoids subtracting large covariance entries when an
intercept and a predictor with a large origin nearly cancel.

`StandardErrors` follows the coefficient order. `Covariance[i * Rank + j]` is the estimated covariance between
coefficients i and j. Each `GetCoefficientTest(i)` reports a two-sided Student t test of a zero coefficient
and can supply a confidence interval. `FStatistic` and `FProbability` test whether all slopes are zero, with
`ModelDegreesOfFreedom` numerator and `DegreesOfFreedom` denominator degrees of freedom. The tests and intervals assume
independent normally distributed errors of equal variance.

`GetCoefficientTest` and `ApplyCovarianceFactor` throw `InvalidOperationException` if rounding could
change the result by about 1% of a standard error, and `FStatistic` and `FProbability` are then NaN.
This nearly always has one of two causes:

- **The columns of the design nearly depend on each other.** Two predictors can be almost the same. Without
  an intercept, a predictor can also be more than 10¹² times as far from zero as its values are from each other.
- **The model fits the response exactly, with a coefficient that is not a `double`.** For example, each
  response is a third of its predictor. All of the residuals are then rounding.

Subtract an origin from each predictor that is far from zero, or keep only one of two predictors that nearly repeat each
other. `Coefficients`, `StandardErrors` and `Covariance` are still available, but the last two can be wrong.

The residual standard deviation uses n minus the number of estimated coefficients. Adjusted R² uses the ratio of
residual to total mean squares. A square design has no residual degrees of freedom, so inference and adjusted R² are
undefined. The coefficient estimates remain available, but standard errors, test statistics, p-values, interval limits
and adjusted R² are NaN. `ApplyCovarianceFactor` throws `InvalidOperationException`. Zero total variation makes R²
undefined. With positive model variation and exactly zero residual variance the F statistic is infinite and its
upper-tail probability is zero.

## Numerical behavior of QR and regression

- Both APIs require a nonempty design and one response per row. All values must be real and finite. Conversion to
  double can round large integers and decimals. Handle missing values before fitting.
- Each column is scaled by a power of two. When fitting an intercept, the calculation can first subtract a nearby origin
  to preserve small differences at large offsets. The solver uses [column-pivoted Householder QR](Linear-algebra.md).
  The rank check applies to the scaled design. Wide and numerically rank-deficient systems throw
  `InvalidOperationException`. Use `SolveMinimumNorm` explicitly for such designs.
- If the responses span too wide a range for one scale, the solver factors the design once and solves separately
  for large and small responses. It keeps both parts through prediction and residual calculation. It combines the
  response and predictor scales before rounding coefficients, standard errors and test statistics. A reported sum
  of squares can be infinite even when R² is finite. A residual standard deviation can round to zero while a slope's
  standard error remains finite and nonzero.
- For A P = Q R and residual r, a refinement step accumulates Aᵀr with compensated sums and products. It solves
  Rᵀz = PᵀAᵀr and Rδ = z and applies the correction in the original column order. This avoids building AᵀA.
  Inference uses triangular solves for the columns of P R⁻¹, with the same scale and origin transformations
  as the coefficient estimates.
- Without an intercept, a steep slope over a predictor far from zero has large terms that cancel. Rounding a coefficient
  to a `double` can then move the fitted values by more than the residuals. A regression with inference limits that
  movement by 2⁻⁵³ Σ |wⱼ| ‖aⱼ‖ / s, for the weight wⱼ and the length of each scaled column aⱼ and the residual standard
  deviation s. If this is more than 0.01, the solver repeats the refinement with residuals from both the weights and
  a second `double` for each, which holds the lost digits. It stops when the last step moves the fitted values by
  less than 0.01/16 residual standard deviations. The residuals are compensated sums, and for p columns their total
  rounding is at most (4p 2⁻⁵³)² Σ |wⱼ| ‖aⱼ‖. If this is more than 0.01/16 residual standard deviations, the solver
  keeps the first solution and its tests are refused. The terms are then about 3 × 10²⁷ / p² times the standard
  deviation. Predictions, linear combinations, residuals and tests use both parts. `FitPredictor` and `LeastSquares`
  do not do this. Neither does a regression whose responses reach about 10⁷⁷ or are all below about 10⁻⁷⁷. Its tests
  are refused if the movement is too large.
- The second part cannot correct P R⁻¹, whose relative error is about 2⁻⁵³ times the condition number of the
  scaled design. Tests are refused if that product is more than 0.01. The condition number is ‖A‖ ‖P R⁻¹‖ in
  the Frobenius norm. In 2,103 simulated designs that were nearly dependent, no accepted standard error was
  wrong by more than 0.7%. Of the 327 refused fits, 237 had standard errors within 1%.
- The error of P R⁻¹ does not grow with the number of rows. In a column that repeats a value, every rounding can go the
  same way. A plain sum over 100,000 rows can then lose hundreds of times as much as one rounding, or thousands without
  vector instructions. The factorization therefore adds up the products of two columns in groups of eight vectors, and
  the total carries its rounding error.
- The rounding of each product remains, and it also goes the same way in every row. In simulations of short designs with
  such columns, it changed a standard error by up to 4.1 times 2⁻⁵³ times the condition number. If that product is more
  than 0.01/8, the solver therefore corrects P R⁻¹. With the right factor F, the columns of W = A F have length one and
  are at right angles to each other. The solver calculates W with compensated sums. For WᵀW = L Lᵀ, F L⁻ᵀ is the right
  factor. In 3.4 million of those designs, no accepted standard error was then wrong by more than 0.46%.
- For ridge with an unpenalized intercept, the internal fitting path computes origins from observations alone. The added
  penalty rows have zero response and zero intercept entries. Each slope's scale includes its own penalty entry, so
  shifting the observations leaves the penalty in the original feature units. The caller can supply a different square
  root of the penalty for each column to account for proportional features. After the rank check, ridge estimates the
  1-norm condition number of the scaled R. It solves Rᵀx = s, choosing each sign in s to maximize the magnitude of
  the next entry of x. The estimate ‖R‖₁ ‖x‖∞ captures growth from off-diagonal entries and can underestimate the true
  condition number. An estimate of at least 2²⁶ triggers higher-precision refinement of all slopes. A weighted fit with
  fewer than 32 groups of varying predictors uses 2¹⁰ instead, because multiplying the rows by the square roots of
  the weights rounds the entries.
- Very ill-conditioned designs can lose precision even at full numerical rank.
  Rescale predictors or choose a better-conditioned basis where possible.

## Reference values and benchmarks

The [NIST linear least-squares collection](https://www.itl.nist.gov/div898/strd/lls/lls.shtml) supplies 11 datasets,
including the no-intercept cases, Longley, Filip and Wampler1–5. Tests compare the published coefficients, standard
errors, residual standard deviations, R², sums of squares and F statistics. The tolerance is 2 × 10⁻¹² relative
for the finite nonzero certified values, except for the raw tenth-degree Filip design (2 × 10⁻⁷). The exact decimal
polynomials use absolute bounds on numerical residuals and errors. Conversion of Wampler2 to binary floating
point introduces small residuals.

Fifteen additional designs compare both APIs with NumPy least squares and SciPy's pivoted QR solver. SciPy's SVD-based
pseudoinverse supplies an independent covariance calculation. The tests check residual orthogonality, predictions,
adjusted R², tests and confidence intervals. The .NET suite uses the checked-in JSON files offline.

To regenerate the fixtures, run the following from the repository root.

```shell
cd numerics/test/Axiotypic.Numerics.Tests/ReferenceValues
uv run --locked least_squares.py
```

The generator downloads NIST's original data. Pass `--nist-directory PATH` for local copies. The
[performance measurements](benchmarks/Least-squares-performance.md) compare fitting, reusing the design and predicting
a new response. The [SVD benchmarks](benchmarks/Spectral-performance.md) also measure minimum-norm fits and compare
coefficient solves from existing QR and SVD factors.
