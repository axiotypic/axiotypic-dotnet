# Axiotypic.Numerics.Regression

Fit Gaussian identity-link, binomial logit-link and Poisson log-link models using the shared
[specification](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Modeling/README.md),
[QR solver](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Least-squares.md)
and [SVD](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md).

You can [save a Gaussian, logistic or Poisson fit](#save-and-load-a-fit) and load it in a later run. A mixed-effects
fit cannot be saved yet, so keep the training data and fit the model again. In both cases, encode new rows with
`fit.Schema.Transform(frame)`. You can also
[save a design schema](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Modeling/README.md#save-and-load-a-schema)
on its own. A loaded schema encodes rows in the same way, but it is a new object. A fit accepts only rows from its own
schema.

`GeneralizedLinearModel.Fit(spec)` returns a `FitResult<RegressionFit>`. It holds either the fit or the
[reason why there is none](#handle-a-failed-fit). A `RegressionFit` has the rank, coefficients,
covariance, fitted means, residuals, likelihood, deviance, predictions, contrasts and Wald tests.
For Gaussian-only members such as residual variance, prediction intervals and nested F tests,
switch calls from `Fit` to `FitGaussian`. Use `FitBinomial` or `FitPoisson` for iteration controls.
An indexed contrast returns a `MarginalEstimate` with a
two-sided test and interval. Its degrees of freedom are absent for a normal reference.
`WaldTestResult` has denominator degrees of freedom only for an F reference.

For varying intercepts or slopes, see [mixed-effects models](#fit-a-mixed-effects-model).

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Fit a Gaussian model

The builder, series formula and named frame formula all return a `RegressionSpec`.
The same specification can be used in the [Bayesian graph](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/README.md).

```csharp
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Regression;
using static Axiotypic.Modeling.Formulas.SeriesFormula;

var x = Series.Create([-1d, 0, 1], name: "x");
var y = Series.Create([2d, 3, 6], name: "score");
var spec = Gaussian(y).On(Intercept + x, offset: Offset.Fixed([1d, -1, 2]));
var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();

double intercept = fit.Coefficients[0];  // 3
double slope = fit.Coefficients[1];      // 1.5
double variance = fit.Covariance[1, 1];  // 0.75
```

The solver fits the adjusted observations [1, 4, 4]. With an intercept, pass only predictors
to `MultipleLinearRegression` and let it center the design. Without an intercept, the solver
uses every column and computes uncentered R². An intercept-only model solves the explicit
column of ones and has no overall slope test. Pivoting preserves the schema's coefficient order.

`FittedValues` includes the original offsets. `Residuals` preserves the solver's compensated
differences before restoring the offsets. The example has one residual degree of freedom,
a residual sum of squares of 1.5 and estimated variance of 1.5. `LogLikelihood` uses the
maximum-likelihood variance RSS / n. The unbiased variance uses RSS / (n − rank).

## Predict on new rows

Transform with the training schema to reuse its centers, scales, factor levels and interactions.
An offset model needs one new known contribution per row, including an explicit zero when appropriate.

```csharp
ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d], name: "x")];
var rows = fit.Schema.Transform(frame);
var offset = Offset.Fixed([0d]);
double prediction = fit.PredictMean(rows, offset)[0];  // 6
var mean = fit.GetConfidenceIntervals(rows, offset, level: 0.95)[0];
var observation = fit.GetPredictionIntervals(rows, offset, level: 0.95)[0];
```

Intervals are pointwise. Both use the residual degrees of freedom and a Student t quantile.
At x = 2 the variance of the estimated mean is 3.5. An independent future observation adds
the residual variance, giving 5. Fixed offsets shift both bounds equally. Interval calculations
apply the prediction row to the covariance factor in scaled QR coordinates. This preserves
precision when predictors have large origins.

## Test coefficients and terms

The classical tests and intervals assume independent Gaussian errors with common variance.
A contrast acts on the coefficients alone. An offset difference must be added separately
when comparing response means.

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

- `Estimate` returns all linear functions and their joint covariance. Each indexed row
  provides a marginal two-sided t test against zero. `TTest` accepts one nonzero row and
  a chosen target. Its interval refers to the original estimate.
- `WaldTest` tests independent rows jointly with an F reference distribution. One
  restriction gives the square of the corresponding t statistic. The example gives F = 3
  for the zero slope test and the same result for the nested comparison.
- `CompareNested` accepts a strict reduction with the same response and offset objects.
  It verifies the retained column map and encoded row values. Use `Without` to preserve
  the training rows and transformations. The numerator uses the rank difference and the
  squared norm of the residual difference. `OverallTest` tests all slopes against zero.
- An exact fit with positive residual degrees of freedom has zero estimated error variance.
  `OverallTest` is absent and `WaldTest` and `CompareNested` throw `InvalidOperationException`,
  including for one restriction. Marginal t statistics follow the Numerics convention for zero
  standard error. They are infinite for a nonzero difference and NaN for zero divided by zero.

The solver retains residual and predictor scales through likelihoods, tests and intervals.
`ResidualStandardDeviation` and marginal standard errors can remain finite when squaring them
produces infinity or zero in double precision. Read these errors directly for inference.

## Fit logistic regression

Use successes and denominators directly. `Bernoulli(y)` is shorthand for one trial per row.
The response and any offsets follow the same row order as the predictors.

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

Each row contributes one binomial observation. The full and reduced ranks are 6 and 4. Offsets
add to log odds. `FittedValues` and `PredictMean` give probabilities per trial and `Residuals`
gives the observed proportion less that probability. Multiply predictions by fresh denominators
for expected counts. The estimated probability for B at 12 is 0.7. Use the two predicted
probabilities for their difference. Exponentiating a contrast gives an odds ratio for equal offsets.

The [solver](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Numerics.Regression/CountSolver.cs)
uses iteratively reweighted least squares. It scales columns by their maximum absolute entries, factors
the design by SVD and iterates on coefficients of the orthonormal left factor. This preserves precision when
predictors have large origins, such as calendar years, or are strongly correlated. The start is a projection of
finite empirical logits after subtracting offsets. Each iteration factors the square-root weighted design by SVD, solves
for a change in coefficients and halves the step if deviance increases. The default relative rank
threshold is the larger matrix dimension times machine epsilon. A singular original design fails
before iteration. Loss of numerical rank during iteration prevents inference.

Rounding can still prevent a fit in extreme cases. Center predictors whose origin is many millions
of times their spread, and remove the common part of offsets larger than about 1,000.

`FitBinomial(spec, maxIterations: 50, tolerance: 1e-9)` exposes the defaults. Convergence requires
a full step whose largest change in fitted log odds is at most the tolerance. A direction that
improves at least one pure row and worsens no observed outcome indicates
[complete or quasi-complete separation](https://search.r-project.org/CRAN/refmans/detectseparation/html/detect_separation.html).
This check uses the scoring directions. It can miss separating directions, in which case the
iteration limit or loss of rank can yield `NotConverged`. Examine the design in either case.

The final weighted SVD yields a covariance factor for the unscaled coefficients. Dispersion
is fixed at one. Inference remains available for a full-rank saturated fit with a finite maximum.
Marginal tests and intervals use the standard normal. Joint Wald tests use a chi-squared reference
with one degree of freedom per independent restriction. The nested comparison uses the reduction
in residual deviance and the rank difference. Both tests are asymptotic. Only compare fits derived
from the same response and offsets with matching encoded rows. The log likelihood includes the
log binomial coefficients, so expanding counts to binary observations changes its constant.

### Check against R

The [C# tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Numerics.Regression.Tests/BinomialFitTests.cs)
and [F# consumer](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/logistic-regression.fsx)
run without R. They compare this example with
[R's glm](https://stat.ethz.ch/R-manual/R-devel/library/stats/html/glm.html).
[A script](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Numerics.Regression.Tests/ReferenceValues/linear_models.R)
makes the reference values, and
[its guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Numerics.Regression.Tests/ReferenceValues/README.md)
says how to run it.

Full deviance is 0.01385 and reduced deviance is 0.39653. The joint Wald and likelihood ratio p-values are
0.82390 and 0.82585.

## Fit Poisson regression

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

The mean count is exposure times exp(Xβ). For a unit change in x at fixed g, exp(βₓ)
is the rate ratio. Supply new positive exposures when predicting. The log link uses
the same iteration and convergence controls as logistic regression. A separating direction
can send fitted counts for some zero rows toward zero while keeping all positive rows fixed.
Poisson dispersion is fixed at one.

Both count fits expose `PearsonResiduals`, `DevianceResiduals` and `Leverage`. The first use
count residuals divided by the fitted standard deviation. Squaring and summing the signed
deviance residuals gives the deviance. The leverages are the diagonal of the final
weighted projection matrix. Their sum equals the rank.

Rao's score test evaluates the larger specification at the restricted maximum, so only the
smaller fit must have finite estimates. The full weighted design must have independent
columns. The reference is asymptotically chi-squared with degrees of freedom equal to the
rank difference. For 3/10 and 7/10 successes, the binomial score test gives 3.2, the
uncorrected Pearson statistic. The Poisson example gives score 3.57855 and likelihood
ratio 3.74234 on one degree of freedom. The two-sided Wald p-value is 0.06422.

The [C# tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Numerics.Regression.Tests/PoissonFitTests.cs)
compare this example with R's [GLM](https://stat.ethz.ch/R-manual/R-devel/library/stats/html/glm.html) and
[analysis of deviance](https://stat.ethz.ch/R-manual/R-devel/library/stats/html/anova.glm.html).
[The same script](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Numerics.Regression.Tests/ReferenceValues/linear_models.R)
makes these reference values.

## Bootstrap a nested test

Use the reduced and full fits from the Poisson example above. The same entry point accepts two
Gaussian fits or two binomial fits. Construct the smaller specification with `Without`.

```csharp
var test = ParametricBootstrapTest.Compare(reduced, fit, replicates: 999, seed: 17);
if (test.Failed == 0)
    Console.WriteLine($"Bootstrap p = {test.PValue:F4}");
else
    Console.WriteLine($"{test.Failed} failed. Possible p from {test.LowerBound:F4} to {test.UpperBound:F4}.");
```

Under the null, draw one response vector from the reduced fit and refit both models to it with
the default solver controls. `RegressionSpec.WithResponse` retains the design, original column
indices and offsets of a complete specification. Each group's trial count stays fixed. Poisson
fitted counts already include exposure. Gaussian draws use the reduced residual standard deviation.

The statistic is the nested F for Gaussian responses and the likelihood-ratio deviance difference
for counts. For B replicates the upper-tail estimate is (1 + extreme) / (B + 1). Count ties within
1e-12 × max(1, observed). The null model uses estimated parameters, so this is a bootstrap approximation.
See Davison and Hinkley, *Bootstrap Methods and their Application* (1997), chapter 4.

Inspect `Replicates[i]` for the statistic and both refit statuses. A null status indicates that no fit
was returned. Any failed simulation, refit or comparison makes `PValue` NaN. The bounds classify all
failures as non-extreme or extreme and describe sensitivity to missing results. They are not confidence
intervals. In particular, separation can be frequent with small binomial groups.

Replicate i uses Philox child i with the user seed in the low 64 bits and 0x42535450 in the high
32 bits. Set `maxDegreeOfParallelism: 1` for serial replay. Cancellation aborts the test.

## Pairs bootstrap intervals

Use this when the independent sampling units are entire rows. A resampled binomial row carries
both successes and trials. A Poisson row carries its exposure. All rows keep their predictors,
offsets and response together. For repeated measurements on a participant, resampling individual
visits would break the dependence within participants.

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
var interval = pairs.Intervals[0];
if (pairs.Failed == 0)
    Console.WriteLine($"{pairs.Labels[0]} = {interval.Estimate:F3}, 95% CI [{interval.Lower:F3}, {interval.Upper:F3}]");
else
    Console.WriteLine($"{pairs.Failed} of {pairs.Replicates.Count} refits failed.");
```

The estimated log rate ratio is 0.550 with a 95% pairs interval of [0.217, 0.916].

Omit `contrast` to obtain one interval per coefficient. Supply a stacked contrast to evaluate
several linear combinations on each refit. Limits are marginal and on the coefficient scale.
For the Poisson example, exponentiate the group estimate and both limits to report a rate ratio.
Each replicate draws n rows with replacement and refits once using the default solver controls.
The original centers, scales, category levels and coding stay fixed, so the contrast keeps the
same meaning. See Efron and Tibshirani, *An Introduction to the Bootstrap* (1993), chapters 9 and 14.

The default is a two-sided 95% percentile interval. Use `level`, `alternative` and `method` as in
[Numerics](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Numerics/README.md#bootstrap-jackknife-and-permutation-tests).
The basic interval reflects the quantiles about the estimate. BCa also needs n delete-one refits and may
have undefined limits if the acceleration cannot be estimated.

The earlier eight-row Poisson example illustrates a limitation. With the same seed and 1,999
replicates, some samples lose a group or exhibit separation. Inspect `Replicates[i].Status` and
`Succeeded`. A failed replicate stays in its slot and makes the standard error and limits NaN.
A failed `Jackknife[i]` invalidates only the BCa limits. Check `Failed` and `FailedJackknife`
before reporting results.

Frequent failures make pairs intervals unreliable. Dropping failed samples would condition on
estimability. Reconsider the design and sample size. If a large-sample approximation is justified,
`fit.Estimate(Contrast.ForTerm(group))[0]` gives a Wald interval on the original fit.

Philox child i uses the seed in the low 64 bits and 0x50414952 in the high 32 bits.
Use `maxDegreeOfParallelism: 1` for serial replay. Cancellation aborts the calculation.

## Permutation tests of nested models

Use `RegressionPermutationTest.Compare` when the design makes rows exchangeable under the
null hypothesis. For example, suppose six independent participants were randomly allocated
to two equal groups and the outcome is binary.

```csharp
var assignment = new DesignMatrixBuilder().Intercept()
    .Continuous("treated", [0d, 0, 0, 1, 1, 1]).Build();
var binary = new RegressionSpec(assignment, Response.Bernoulli([0, 0, 0, 1, 1, 1]), Link.Logit);
var control = GeneralizedLinearModel.Fit(binary.Without(assignment.Schema.Term("treated"))).GetFitOrThrow();
var test = RegressionPermutationTest.Compare(control, binary, permutations: 999, seed: 17);
Console.WriteLine($"{test.Extreme} of {test.Permutations}, p = {test.PValue:F3}");
```

The full logistic fit separates. The score statistic still exists because only the reduced
fit needs finite estimates. The observed score is 6. Of 720 possible row orders, 72 give a
score at least that large, so p = 0.100. Repeated outcomes keep their multiplicity.

If you have already fitted the full model, pass `fit.Specification`.

Choose the permutation scheme from the study design.

- **Exchangeable responses** (default) shuffle entire outcomes within each block. Supply
  `blocks: [0, 1, 2, 0, 1, 2]` for three matched pairs or omit the argument for one block.
  Within each block the reduced predictors, offsets including log exposures, and binomial trial
  counts must match exactly. The caller must still establish exchangeability. For example,
  dependence between observations may invalidate an unrestricted shuffle.
- **Freedman–Lane** (`scheme: PermutationScheme.FreedmanLane`) is available for Gaussian
  regression with nuisance predictors. It shuffles reduced-model residuals within blocks,
  restores the fitted null means including offsets, and refits both models. This requires
  exchangeable errors within blocks. With nuisance predictors the inference is generally
  approximate even after enumerating every permutation. See
  [Winkler et al. (2014)](https://doi.org/10.1016/j.neuroimage.2014.01.060).

Gaussian comparisons use the partial F statistic. Both schemes permute only the response, so
the reduced and full designs are factored once and each permuted response is solved against
them. The residuals match those of a fresh fit. A perfect full fit with positive residual
variation under the null gives positive infinity. We treat a full residual norm within eight
machine epsilons of zero relative to the reduced norm as perfect. If the reduced residual
norm is zero, the comparison is undefined.

Binomial and Poisson comparisons use Rao's score statistic. The null fit and information
matrix stay fixed under the allowed shuffles. With an intercept the score calculation removes
common predictor offsets before scaling. Without an intercept, shifting a predictor changes
the model, and a large origin relative to its spread can obscure ties. Large decimal Gaussian responses with a small
spread can also lose precision. Choose a suitable origin before converting to `double`
where the model permits it.

`IsExact` reports exhaustive enumeration when the product of the block factorials fits the
budget. The identity comes first and the p-value is the fraction in the upper tail. Otherwise
each permutation uses an independent Philox child, with 0x5045524D in the high seed word.
Use `maxDegreeOfParallelism: 1` to replay serially. The Monte Carlo p-value is
(extreme + 1) / (permutations + 1), following
[Phipson and Smyth (2010)](https://doi.org/10.2202/1544-6115.1585).
Numerical ties within 1e−12 × max(1, observed) count as extreme. Undefined comparisons stay
in `Statistics` as NaN and make `PValue` NaN. Inspect `Failed`, `LowerBound` and `UpperBound`.

## Handle a failed fit

A failed fit has no estimates, so there is no fit object to read them from. `FitResult<TFit>` is a C# union of the fit
and the reasons for a failure. The compiler warns if a `switch` misses one.

```csharp
var message = GeneralizedLinearModel.Fit(spec) switch
{
    RegressionFit success => $"{success.Rank} coefficients",
    MissingData missing => $"Missing input values: {missing.Observations.Count}",
    RankDeficient => "The columns are linearly dependent, or there are too few rows",
    Separated => "There is no finite estimate",
    NotConverged stopped => $"The solver stopped after {stopped.Iterations} iterations",
    null => "The result is empty",
};
```

If a failure would be a mistake in the program, call `GetFitOrThrow`. It returns the fit, or throws an
`InvalidOperationException` that gives the reason. F# has no patterns for a C# union, so match its `Value`:

```fsharp
match GeneralizedLinearModel.Fit(spec).Value with
| :? RegressionFit as fit -> $"{fit.Rank} coefficients"
| :? Separated -> "There is no finite estimate"
| other -> $"No fit: {other}"
```

| Case | Meaning |
| --- | --- |
| `MissingData` | Check `Observations` for input names and original row indices. No rows are discarded, even in a reduced fit. |
| `RankDeficient` | The design is wide or failed the QR or SVD rank check. No aliased coefficient is silently dropped. To see which column to change, use [`DesignRank`](#find-dependent-columns). To estimate what the data can without a change to the design, use [`FitEstimable`](#estimate-those-contrasts). That section says what to do if it fails too. |
| `Separated` | A detected separating direction rules out finite maximum-likelihood estimates. |
| `NotConverged` | The iteration limit, SVD nonconvergence or numerical precision prevented a reliable fit. |
| `GaussianFit` with zero residual degrees of freedom | Coefficients, fitted means and predictions are available. `HasResidualVariance` is false, variance and covariance entries are NaN and `OverallTest` is absent. |

With an intercept, `FitGaussian` also gives `RankDeficient` if another column is constant apart from rounding. An
example is a total of shares that is 1 in some rows and 0.9999999999999999 in others. The limit is a range of
8 × 2.2e−16 times the largest absolute value in the column. A time stamp in milliseconds that varies within one minute is
far above it. The check misses two cases:

- A total of about 50 or more shares can collect more rounding than this and still fit.
- It looks at one column at a time. A column that repeats another in different units, such as a time stamp in
  milliseconds and in seconds, can still fit with coefficients that have no meaning.

`DesignRank` [finds both](#find-dependent-columns).

Requesting Gaussian variance-based inference without residual degrees of freedom throws `InvalidOperationException`.
Use the [F# example](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/gaussian-regression.fsx)
or [C# tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Numerics.Regression.Tests/GaussianFitTests.cs)
for executable checks.

### Find dependent columns

`DesignRank.Create` names each column that is a combination of the columns before it, and counts the independent ones.
Here one column repeats another in different units:

```csharp
double[] milliseconds = [1766534400250, 1766534407125, 1766534415500, 1766534431875];
double[] seconds = [.. milliseconds.Select(time => time / 1000)];
var design = new DesignMatrixBuilder().Intercept()
    .Continuous("milliseconds", milliseconds).Continuous("seconds", seconds).Build();

var result = DesignRank.Create(design);
int rank = result.Rank;                              // 2 of the 3 columns
string name = result.AliasedColumns[0].DisplayName;  // seconds
```

```fsharp
let milliseconds = [| 1766534400250.0; 1766534407125.0; 1766534415500.0; 1766534431875.0 |]
let seconds = milliseconds |> Array.map (fun time -> time / 1000.0)

let design =
    DesignMatrixBuilder()
        .Intercept()
        .Continuous("milliseconds", ReadOnlySpan milliseconds)
        .Continuous("seconds", ReadOnlySpan seconds)
        .Build()

let result = DesignRank.Create design
let rank = result.Rank // 2 of the 3 columns
let name = result.AliasedColumns[0].DisplayName // seconds
```

- **Order.** It takes the columns in design order. If two repeat each other, it reports the later one.
- **Rule.** It rebuilds each column as closely as possible from the columns that it kept. The column is a combination if
  what is left is at most 1e−13 of the size of the column plus the sizes of the pieces that rebuild it. The rule does not
  depend on the units of a column. Rounding can change the answer if what is left is within about 1% of the limit, and
  then so can a change of units.
- **Tolerance.** Pass `tolerance` to use another value than 1e−13. The result reports the value in `Tolerance`.
- **Input.** A design can have more columns than rows. It cannot have missing values.
- **Fits.** The fits keep their own checks. `FitGaussian` can fit a design in which `DesignRank` finds a combination, and
  a fit can refuse a design in which it finds none.

The rule assumes that the data have about 15 correct digits. It has these limits:

| Data | Result | What to do |
| --- | --- | --- |
| Time stamps that are very close together. Times in 2025 that are spread evenly must span about 1.2 ms in Unix time, or 44 ms in .NET ticks, and more than that if most rows have the same time | Reported, beside an intercept, although they vary | Subtract the first value, before you convert to `double` |
| A start and an end that are very close together, such as Unix microseconds about 100 µs apart | The end is reported, although it is independent | Use the duration instead of the end, or lower the tolerance |
| A combination that was rounded to 12 digits or fewer, or stored in single precision | Missed | Raise the tolerance, for example to 1e−6 for single precision |
| Rounding that builds up over many rows, such as a clock that adds 0.1 for each of 100,000 rows | Missed | Calculate each value directly, for example from the row number |

### Check which contrasts the data can estimate

If a column is a combination of others, many sets of coefficients fit the data equally well. A contrast is estimable if
they all give it the same value. `AreEstimable` answers this for each row of a contrast. Here every group has a column,
and there is an intercept too. `Categorical` does not build such a design, so each column is added by itself:

```csharp
var groups = new DesignMatrixBuilder().Intercept()
    .Continuous("a", [1d, 1, 0, 0]).Continuous("b", [0d, 0, 1, 1]).Build();
var single = Contrast.ForColumn(groups.Schema.Columns[1]);
var difference = Contrast.Linear(groups.Schema, [0, 1, -1], "a minus b");

bool[] estimable = DesignRank.Create(groups).AreEstimable(Contrast.Stack(single, difference));  // false, true
```

```fsharp
let groups =
    DesignMatrixBuilder()
        .Intercept()
        .Continuous("a", ReadOnlySpan [| 1.0; 1.0; 0.0; 0.0 |])
        .Continuous("b", ReadOnlySpan [| 0.0; 0.0; 1.0; 1.0 |])
        .Build()

let single = Contrast.ForColumn groups.Schema.Columns[1]
let difference = Contrast.Linear(groups.Schema, ReadOnlySpan [| 0.0; 1.0; -1.0 |], "a minus b")
let estimable = (DesignRank.Create groups).AreEstimable(Contrast.Stack(single, difference)) // false, true
```

- **Tolerance.** The rule uses the tolerance that `DesignRank.Create` was given. It allows for the rounding of the
  contrast and of the design. The remarks on `AreEstimable` state it in full.
- **Limit.** The rule can refuse `Contrast.Difference` for two rows that are almost equal, although it is estimable. An
  example is a design with the time in milliseconds and in seconds. If the times spread over one minute, it can refuse
  two that are 1 ms apart. If they spread over one day, it can refuse two that are about 1 second apart. The rounding of
  the seconds is then too large a part of the difference. Do not subtract the rows yourself, because that rounds in the
  same way. Write weights that follow from the units with `Contrast.Linear`, such as 1 for the milliseconds and 0.001 for
  the seconds.

### Estimate those contrasts

`Fit` refuses a design if it finds dependent columns, but it [can miss them](#handle-a-failed-fit). `FitEstimable`
accepts such a design, and estimates only the contrasts that the data can. This continues the example above:

```csharp
var measured = new RegressionSpec(groups, Response.Gaussian([3d, 5, 8, 10]), Link.Identity);
var groupFit = GeneralizedLinearModel.FitEstimable(measured).GetFitOrThrow();

MarginalEstimate change = groupFit.Estimate(difference)[0];   // -5, with standard error 1.41
WaldTestResult joint = groupFit.WaldTest(difference.EqualTo());
string alias = groupFit.DesignRank.AliasedColumns[0].DisplayName;  // b
```

```fsharp
let measured = RegressionSpec(groups, Response.Gaussian(ReadOnlySpan [| 3.0; 5.0; 8.0; 10.0 |]), Link.Identity)
let groupFit = GeneralizedLinearModel.FitEstimable(measured).GetFitOrThrow()

let change = groupFit.Estimate(difference)[0] // -5, with standard error 1.41
let joint = groupFit.WaldTest(difference.EqualTo())
let alias = groupFit.DesignRank.AliasedColumns[0].DisplayName // b
```

- **Only contrasts.** An `EstimableFit` has no `Coefficients`, because the data do not determine all of them. To ask for
  one, use `Contrast.ForColumn`. It also has no fitted values, residuals, predictions, deviance or likelihood. You cannot
  save it or compare it with another fit.
- **Refusals.** `Estimate` and `WaldTest` throw an `ArgumentException` if the data cannot estimate a row of the contrast.
  The message gives the label of each such row, so label the rows that you make with `Contrast.Linear`. Call
  `DesignRank.AreEstimable` first if you do not know the answer.
- **Degrees of freedom.** A Gaussian fit needs more rows than `DesignRank.Rank`. If it has no more, both methods throw an
  `InvalidOperationException` for every contrast that the data can estimate. A design with more columns than rows often
  has no more.
- **Models.** It fits Gaussian, binomial and Poisson models, with offsets. It does not fit mixed-effects models. Binomial
  and Poisson models use the default iteration limit and tolerance. To change them, leave out the columns in
  `AliasedColumns`, and call `FitBinomial` or `FitPoisson`.
- **Tolerance.** Pass `rankTolerance` to use another value than 1e−13. The fit treats each column in `AliasedColumns` as
  an exact combination, even if it is one only within the tolerance. So look for a column that you expected to be
  independent, such as a time stamp that varies very little.
- **Failures.** The result is `RankDeficient` if every column is zero, or if the columns that are left are too close to
  dependent for the solver. The solver's limit grows with the number of rows. Subtract the first value from a time stamp.
  If the design has a start, an end and a duration, add the duration before the end, because the fit keeps the first
  independent columns. The other [reasons for a failure](#handle-a-failed-fit) apply too.
- **Same answers.** If every column is independent, the estimates are those of `Fit`.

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

F# uses the same methods.

```fsharp
let save (fit: RegressionFit) path =
    use file = File.Create path
    fit.Save file

let predict path (frame: IReadOnlyDataFrame) =
    use file = File.OpenRead path
    let fit = GeneralizedLinearModel.Load<PoissonFit> file
    fit.PredictMean(fit.Schema.Transform frame, Offset.LogExposure(ReadOnlySpan [| 1.0 |]))
```

`Load<RegressionFit>` accepts any of the three types. The loaded fit has a new schema, so build its rows and contrasts
from `loaded.Schema`. On the same kind of processor, its results have the same bits as those of the original.

The file holds no training rows. An operation that needs them throws `InvalidOperationException` with a message that
starts with `TrainingDataRequired`. Fit the model again to use one.

| After a reload | Members |
| --- | --- |
| Works | `PredictMean`, `GetConfidenceIntervals`, `GetPredictionIntervals`, `Estimate`, `GetCoefficientTest`, `TTest`, `WaldTest`, `OverallTest`, `Save` and every property that is not listed below |
| Needs the training rows | `Specification`, `FittedValues`, `Residuals`, `PearsonResiduals`, `DevianceResiduals`, `Leverage`, `CompareNested`, `LikelihoodRatioTest`, `ScoreTest`, `ParametricBootstrapTest`, `PairsBootstrap` and `RegressionPermutationTest` |

`CompareNested` and `LikelihoodRatioTest` need the rows of both fits to check that they are the same.

- **Mixed-effects fits** cannot be saved yet. An `EstimableFit` cannot be saved either.
- **Privacy.** `fit.TrainingData` is `None`, but that does not make the file anonymous. Category keys can be names. The
  file of a Gaussian fit can also hold one training response and one value of each predictor exactly. See
  [the fields of a fit](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/saved-files.md#the-fields-of-a-regression-fit).
- **Errors.** `Save` throws `NotSupportedException` and writes nothing if the schema has no saved form. `Load` throws
  `FormatException` for a file that is damaged, inconsistent, from a newer version or too large. The types,
  comparers and limits are those of a [saved schema](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Modeling/README.md#save-and-load-a-schema).

The
[saved fit tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Numerics.Regression.Tests/SavedFitTests.cs)
show the exact text of version 1.

## Fit a mixed-effects model

Pass a [varying specification](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/hierarchical-formulas.md) to
`GeneralizedLinearMixedModel.Fit`. Each block describes a local design, a group lookup and
a diagonal or unstructured covariance. Blocks can be crossed. For nested groups, use a key
that identifies each nested group uniquely. This example fits a random intercept.

```csharp
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Regression;
using static Axiotypic.Modeling.Formulas.SeriesFormula;

var score = Series.Create([0d, 1, 2, 2, 3, 4, 4, 5, 6, 6, 7, 8], name: "score");
var school = Series.Create([1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4], name: "school",
    categories: new CategorySet<int>([1, 2, 3, 4]));
var spec = Gaussian(score).On(Intercept + Varying(Intercept, school));
if (GeneralizedLinearMixedModel.Fit(spec) is MixedModelFit fit)
{
    var population = fit.Coefficients[0];             // 4
    var schools = fit.Varying[0];
    var variance = schools.Covariance[0, 0];         // 19 / 3
    var deviation = schools.Modes[0, 0];             // -2.85
    var conditional = fit.FittedValues[0];           // 1.15
}
```

Use `var line = Intercept + Effect(age);` and `line + Varying(line, school)` to fit a correlated
intercept and slope. Supply `Covariance.Diagonal` as the third argument for independent deviations.
Use a local slope without an intercept for slope-only variation. The same solver accepts
specifications built with `WithVarying` or a named formula.

| Response | Default method | Alternative |
| --- | --- | --- |
| Gaussian, identity | Restricted maximum likelihood (REML) | `MixedModelMethod.MaximumLikelihood` |
| Binomial, logit | Laplace approximation | Includes Bernoulli and grouped counts |
| Poisson, log | Laplace approximation | Supports log exposure |

`LogLikelihood` includes normalizing constants. Use ML when comparing Gaussian models with
different fixed effects. REML integrates out the population coefficients and depends on the
population design. `Dispersion` is the fitted Gaussian residual variance and is one for counts.
`Covariance` estimates population coefficient uncertainty conditional on the fitted variance
parameters. It uses the final working information for counts.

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

Degrees of freedom are approximate and can differ by contrast. The calculation uses the
observed information for the variance parameters, including residual scale uncertainty.
It leaves `fit.Covariance` unchanged. The first request computes and caches the derivatives.
They are exact, and Newton steps first move the variance parameters from the fitted values to
the maximum of the likelihood. The degrees of freedom therefore stay accurate when the group
variance is many orders of magnitude larger than the residual variance. The estimate and its
standard error come from the fit itself. If the fit stopped early, they keep its error.

Singular fits and poorly identified covariance parameters cannot supply these tests, and a
request throws `InvalidOperationException`. For example, two rows per group at the same two
predictor values cannot identify an unstructured intercept and slope, and two terms for the
same groups share one variance. This applies even where the contrast variance is estimable.
Remove the redundant term to test the contrast. When the residual variance is very small, rounding
can hide such a redundancy between a varying slope and a repeated intercept.

A request also throws when the fit is too far from the maximum, or when the maximum has a group
variance of zero that the fit did not reach. An identified model can fail in this way after a fit
with a loose `tolerance`. Refit it with a smaller one before you remove a term.

A joint F test requires independent restrictions. A single restriction gives the squared
t statistic. For multiple restrictions, each row and target are divided by the largest
absolute coefficient in the row before the covariance is decomposed. Changing the units of a
restriction therefore preserves both the F statistic and the denominator degrees of freedom.
For comparison with other implementations, use the same normalized rows. Component degrees
of freedom that agree within a relative `1e-4` share their mean, including values below two.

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

The first request computes and caches the adjustment. The original `fit.Covariance`
and Satterthwaite tests remain available. The t test uses the adjusted standard error.
A single restriction gives its squared t statistic with scaling one. For independent
joint restrictions the reported F statistic includes the moment-matched multiplier.
Degrees of freedom depend on the restrictions. ML and count models require a different
method. A singular covariance or unidentifiable variance components
cannot supply the adjustment.

The implementation uses the linear covariance components of the Gaussian model and
expected REML information. It projects the group design using the joint penalized
system, avoiding an observation-by-observation covariance matrix. It supports diagonal
and unstructured blocks and crossed groups. See
[Kenward and Roger (1997)](https://doi.org/10.2307/2533558) and
[Halekoh and Højsgaard (2014)](https://doi.org/10.18637/jss.v059.i09).

The [reference script](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Numerics.Regression.Tests/ReferenceValues/mixed_models.R)
checks both approximations against [lmerTest](https://doi.org/10.18637/jss.v082.i13) and
[pbkrtest](https://hojsgaard.github.io/pbkrtest/reference/kr-modcomp.html).

#### Bootstrap comparisons of mixed models

For a nested comparison of population terms, use a parametric bootstrap of the likelihood
ratio. Start with a full specification containing a population term named `x`. Fit both
Gaussian models by ML. For binomial or Poisson models, use `MixedModelMethod.Laplace`.

```csharp
var reduced = spec.Without(spec.Design.Schema.Term("x"));
var small = GeneralizedLinearMixedModel.Fit(reduced, MixedModelMethod.MaximumLikelihood).GetFitOrThrow();
var large = GeneralizedLinearMixedModel.Fit(spec, MixedModelMethod.MaximumLikelihood).GetFitOrThrow();
var comparison = ParametricBootstrapTest.Compare(small, large, replicates: 999, seed: 123);
```

Keep the grouping, local designs and covariance structure fixed. Each replicate samples
fresh deviations under the reduced fit, simulates one response with the original offsets and
trial counts, and refits both models. Results are reproducible across worker counts. Inspect
`Failed` before reporting `PValue`. Any failed replicate makes it `NaN`. Use `LowerBound`
and `UpperBound` to see how much the failures could affect the result.

For replay, replicate i uses Philox child i with the seed in the low 64 bits and
0x4D495842 in the high 32 bits. Both refits use the default solver controls. In observed
and simulated comparisons, likelihood ratios within `1e-12 × (1 + |reduced log likelihood|)`
of zero count as ties. For Laplace fits the tie tolerance is at least `1e-8` to allow for
the inner and outer optimizations. A larger negative difference invalidates the comparison.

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

For fresh keys use the original `GroupIndex<T>.Map` lookup. Unknown keys fail. Declared levels
absent from training have zero conditional mode. Supply fresh offsets when the specification
has an offset. Binomial means and residuals use proportions. `FittedValues` and `Residuals`
condition on the group modes.

### Estimation and limits

The Gaussian solver uses [profiled penalized least squares](https://doi.org/10.18637/jss.v067.i01).
It writes the group deviations as a repeated lower triangular factor times spherical coordinates.
It profiles out those coordinates, the population coefficients and the residual variance. For
counts a damped Newton iteration finds the conditional mode at each outer trial. The Laplace
criterion includes the log determinant of the conditional curvature. Its analytic gradient
accounts for changes in the mode. This approximation can be inaccurate with few observations
per group, especially for binary data.

The solver factors the population design as `X = QR`, works with the
[orthonormal columns](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Numerics.Regression/PopulationColumns.cs)
of `Q` and transforms the estimates and their covariance back. This preserves precision when
predictors lie far from zero, such as a calendar year and its square, or are strongly correlated.

Both paths use L-BFGS-B with nonnegative factor diagonals. For each local predictor column,
the optimizer multiplies the corresponding row of the covariance factor by the column's
largest absolute value. For count models it also searches over the coefficients of `Q`, each
multiplied by the largest absolute value in its column. This keeps a change of measurement units
from shrinking the gradient enough to trigger early convergence.

The likelihood depends on relative changes of a very large factor, so its gradient can meet an
absolute tolerance too early. When a search converges, the solver multiplies each derivative by
the scaled diagonal of its row. If a product exceeds 0.1, it measures the factor in units of
its own size and searches again. This limits the error in a standard error to about 5% for two
groups and less for more. `ProjectedGradientNorm` and `tolerance` use these scaled coordinates.
Estimates, covariance matrices and group modes use the original units.

A search also stops when a factor is within the tolerance of zero, whatever its derivative. The
solver applies the same check there and searches again in smaller units if the product exceeds
0.1. Those units work only for tolerances up to 0.2, so `Fit` treats a larger `tolerance` as 0.2.

Rounding error in the likelihood can hide its last improvements and stop the line search. The
solver then continues from the same point and
[takes the change in value from the gradient](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Optimization.md#l-bfgs),
which is more accurate.

### Sparse mixed-model factorization

`GeneralizedLinearMixedModel.Fit` selects a sparse Cholesky factor when there are more observed
group coordinates than population coefficients, and the dense factor otherwise. A group with an
intercept and a slope contributes two coordinates. Override this choice to compare fits or
account for the structure of a crossed design.

```csharp
var sparse = GeneralizedLinearMixedModel.Fit(spec, factorization: MixedModelFactorization.Sparse).GetFitOrThrow();
var dense = GeneralizedLinearMixedModel.Fit(spec, factorization: MixedModelFactorization.Dense).GetFitOrThrow();
```

`Factorization` reports the resolved choice. Both strategies support Gaussian ML
and REML, binomial and Poisson Laplace fits, and preserve the fitted group order. Bootstrap
refits use each original fit's strategy.

Both strategies factor the system of the group coordinates alone and then project the population
columns off the group effects. The sparse path orders group coordinates by minimum degree, breaking
ties by fitted coordinate. It reuses the symbolic pattern throughout optimization.
The [selected inverse](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Numerics.Regression/SparseMixedSystem.cs)
supplies the entries needed for each active row's gradient and leverage. Storage follows the nonzeros
in the factor, including fill introduced by elimination. A single random intercept with a fixed
population width uses linear storage in the number of groups. Densely crossed designs can still require quadratic storage.
The optional Kenward-Roger adjustment separately forms dense group projections.

Extremely large or small values can still overflow or underflow
when forming cross products or expressing variances in the original units. If a group mode or
covariance overflows, the fit returns `NotConverged`.

It does the same when rounding error in nearly collinear predictors could dominate a standard error.
With n observations, predictors that differ by less than about `n * 2e-16` of their size are rank
deficient. You need not center a year or a timestamp before adding its square. Higher powers can
lose their information to rounding when you compute them, so center the predictor first.

Large group effects alone do not prevent a fit. In tests, models with one varying intercept converged
with residuals 1e-8 times as large as the group effects.

For crossed groups, rounding error grows with the number of observations per group and the square
of the ratio between the standard deviations of the group effects and the residuals. In tests, fits
with 60 crossed with 16 groups converged at a ratio of 100,000. More than half returned
`NotConverged` at a ratio of a million.

- Missing rows, rank failures, separation and non-convergence give
  [a reason instead of a fit](#handle-a-failed-fit). The solver requires at least two observed groups per block.
- Check `Iterations` and `ProjectedGradientNorm` against the chosen work limit and tolerance.
  Convergence is a local criterion. It cannot establish that all variance components are identifiable.
- `IsSingular` flags a factor diagonal whose product with the largest absolute local
  predictor value is below `1e-4`, relative to residual scale for Gaussian models.
  Zero variance is a valid boundary estimate.
- The [tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Numerics.Regression.Tests/MixedModelTests.cs)
  include closed-form balanced designs and independent
  [R fixtures](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Numerics.Regression.Tests/ReferenceValues/mixed_models.R)
  from [lmer](https://lme4.github.io/lme4/reference/lmer.html) and
  [glmer](https://lme4.github.io/lme4/reference/glmer.html) with one quadrature point.
  Running the .NET tests requires no R installation.
