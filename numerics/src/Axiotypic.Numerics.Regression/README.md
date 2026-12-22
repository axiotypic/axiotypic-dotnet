# Axiotypic.Numerics.Regression

Fit Gaussian identity-link, binomial logit-link and Poisson log-link models using the shared
[specification](../Axiotypic.Modelling/README.md), [QR solver](../../Least-squares.md)
and [SVD](../../Linear-algebra.md). Packaging remains disabled.

`GeneralizedLinearModel.Fit(spec)` returns a `RegressionFit` with status, rank, coefficients,
covariance, fitted means, residuals, likelihood, deviance, predictions, contrasts and Wald tests.
For Gaussian-only members such as residual variance, prediction intervals and nested F tests,
switch calls from `Fit` to `FitGaussian`. Use `FitBinomial` or `FitPoisson` for iteration controls. Check the
status before accessing estimates. An indexed contrast returns a `MarginalEstimate` with a
two-sided test and interval. Its degrees of freedom are absent for a normal reference.
`WaldTestResult` has denominator degrees of freedom only for an F reference.

For varying intercepts or slopes, see [mixed-effects models](#fit-a-mixed-effects-model).

## Fit a Gaussian model

The builder, series formula and named frame formula all return a `RegressionSpec`.
The same specification can be used in the [Bayesian graph](../../../bayesian/src/Axiotypic.Bayesian/README.md).

```csharp
using Axiotypic.Modelling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Regression;
using static Axiotypic.Modelling.Formulas.SeriesFormula;

var x = Series.Create([-1d, 0, 1], name: "x");
var y = Series.Create([2d, 3, 6], name: "score");
var spec = Gaussian(y).On(Intercept + x, offset: Offset.Fixed([1d, -1, 2]));
var fit = GeneralizedLinearModel.FitGaussian(spec);
if (fit.Status != FitStatus.Success)
{
    throw new InvalidOperationException($"Fit returned {fit.Status}.");
}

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
var reduced = GeneralizedLinearModel.FitGaussian(spec.Without(term));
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
var counts = Binomial(hits, 10).On(Intercept + Continuous(age, Centre.Mean) * Categorical(group));
var full = GeneralizedLinearModel.Fit(counts);
if (full.Status != FitStatus.Success)
{
    throw new InvalidOperationException($"Fit returned {full.Status} after {full.Iterations} iterations.");
}

var slopes = full.Schema.Interaction("age", "group");
var wald = full.WaldTest(Contrast.ForTerm(slopes).EqualTo());
var smaller = GeneralizedLinearModel.Fit(counts.Without(slopes));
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

The [solver](CountSolver.cs) uses iteratively reweighted least squares. It scales columns by
their maximum absolute entries, factors the design by SVD and iterates on coefficients of the
orthonormal left factor. This preserves precision when predictors have large origins, such as
calendar years, or are strongly correlated. The start is a projection of finite empirical logits
after subtracting offsets. Each iteration factors the square-root weighted design by SVD, solves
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

The [C# tests](../../test/Axiotypic.Numerics.Regression.Tests/BinomialFitTests.cs) and
[F# consumer](../../../docs/logistic-regression.fsx) run without R. Reproduce the reference numbers
with [R's glm](https://stat.ethz.ch/R-manual/R-devel/library/stats/html/glm.html).

```r
age <- rep(c(-2, 0, 2), 3)
group <- gl(3, 3, labels = c("A", "B", "C"))
hits <- c(2, 3, 4, 3, 5, 7, 4, 6, 8)
m <- glm(cbind(hits, 10 - hits) ~ age * group, family = binomial(),
         control = glm.control(epsilon = 1e-13))
small <- update(m, . ~ . - age:group)
g <- coef(m)[5:6]
w <- drop(crossprod(g, solve(vcov(m)[5:6, 5:6], g)))
list(coef(m), fitted(m), vcov(m), logLik(m), deviance(m), deviance(small),
     pchisq(w, 2, lower.tail = FALSE),
     pchisq(deviance(small) - deviance(m), 2, lower.tail = FALSE))
```

Full deviance is 0.0138490194092 and reduced deviance is 0.3965262411520.
The joint Wald and likelihood ratio p-values are 0.8239011831 and 0.8258528980.

## Fit Poisson regression

```csharp
var events = Series.Create([0, 2, 4, 3, 1, 5, 7, 10], name: "events");
var x = Series.Create([-1d, 0, 1, 2, -1, 0, 1, 2], name: "x");
var g = Series.Create([0d, 0, 0, 0, 1, 1, 1, 1], name: "g");
var time = Offset.LogExposure([1d, 2, 1, 1, 1, 2, 2, 1]);
var spec = Poisson(events).On(Intercept + x + g, offset: time);
var group = spec.Design.Schema.Term("g");
var reduced = GeneralizedLinearModel.Fit(spec.Without(group));
var score = ScoreTest.Compare(reduced, spec);
var fit = GeneralizedLinearModel.FitPoisson(spec);
var ratio = LikelihoodRatioTest.Compare(reduced, fit);
var wald = fit.WaldTest(Contrast.ForTerm(group).EqualTo());
```

The mean count is exposure times exp(Xβ). For a unit change in x at fixed g, exp(βₓ)
is the rate ratio. Supply new positive exposures when predicting. The log link uses
the same iteration and convergence controls as logistic regression. A separating direction
can send fitted counts for some zero rows towards zero while keeping all positive rows fixed.
Inspect `Status` before using estimates. Poisson dispersion is fixed at one.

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

Reproduce the [reference checks](../../test/Axiotypic.Numerics.Regression.Tests/PoissonFitTests.cs)
with R's [GLM](https://stat.ethz.ch/R-manual/R-devel/library/stats/html/glm.html) and
[analysis of deviance](https://stat.ethz.ch/R-manual/R-devel/library/stats/html/anova.glm.html).

```r
y <- c(0,2,4,3,1,5,7,10)
x <- rep(c(-1,0,1,2), 2)
g <- rep(c(0,1), each=4)
time <- c(1,2,1,1,1,2,2,1)
m <- glm(y ~ x + g + offset(log(time)), family=poisson(), control=glm.control(epsilon=1e-13))
small <- update(m, . ~ . - g)
list(coef(m), fitted(m), vcov(m), logLik(m), deviance(m), hatvalues(m),
     residuals(m, type="pearson"), residuals(m, type="deviance"))
anova(small, m, test="Rao")
anova(small, m, test="LRT")
```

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
var rates = GeneralizedLinearModel.FitPoisson(Poisson(groupCounts).On(Intercept + treated));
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
[Numerics](../Axiotypic.Numerics/README.md#bootstrap-jackknife-and-permutation-tests). The basic
interval reflects the quantiles about the estimate. BCa also needs n delete-one refits and may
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
var control = GeneralizedLinearModel.Fit(binary.Without(assignment.Schema.Term("treated")));
var test = RegressionPermutationTest.Compare(control, binary, permutations: 999, seed: 17);
Console.WriteLine($"{test.Extreme} of {test.Permutations}, p = {test.PValue:F3}");
```

The full logistic fit separates. The score statistic still exists because only the reduced
fit needs finite estimates. The observed score is 6. Of 720 possible row orders, 72 give a
score at least that large, so p = 0.100. Repeated outcomes keep their multiplicity.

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

Gaussian comparisons use the partial F statistic. A perfect full fit with positive residual
variation under the null gives positive infinity. We treat a full residual norm within eight
machine epsilons of zero relative to the reduced norm as perfect. If the reduced residual
norm is zero, the comparison is undefined.

Binomial and Poisson comparisons use Rao's score statistic. The null fit and information
matrix stay fixed under the allowed shuffles. Pass either the full specification or a fit
of it. With an intercept the score calculation removes common predictor offsets before
scaling. Without an intercept, shifting a predictor changes the model, and a large origin
relative to its spread can obscure ties. Large decimal Gaussian responses with a small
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

## Availability

| Outcome | Meaning |
| --- | --- |
| `MissingData` | Check `fit.Specification.Missing` for input names and original row indices. No rows are discarded, even in a reduced fit. |
| `RankDeficient` | The design is wide or failed the QR or SVD rank check. No aliased coefficient is silently dropped. |
| `Separated` | A detected separating direction rules out finite maximum-likelihood estimates. |
| `NotConverged` | The iteration limit, SVD nonconvergence or numerical precision prevented a reliable fit. |
| Gaussian `Success` with zero residual degrees of freedom | Coefficients, fitted means and predictions are available. `HasResidualVariance` is false, variance and covariance entries are NaN and `OverallTest` is absent. |

Accessing unavailable estimates or requesting Gaussian variance-based inference without residual degrees of freedom
throws `InvalidOperationException`. Use the [F# example](../../../docs/gaussian-regression.fsx)
or [C# tests](../../test/Axiotypic.Numerics.Regression.Tests/GaussianFitTests.cs) for executable checks.

## Fit a mixed-effects model

Pass a [varying specification](../../../docs/hierarchical-formulas.md) to
`GeneralizedLinearMixedModel.Fit`. Each block describes a local design, a group lookup and
a diagonal or unstructured covariance. Blocks can be crossed. For nested groups, use a key
that identifies each nested group uniquely. This example fits a random intercept.

```csharp
using Axiotypic.Modelling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Regression;
using static Axiotypic.Modelling.Formulas.SeriesFormula;

var score = Series.Create([0d, 1, 2, 2, 3, 4, 4, 5, 6, 6, 7, 8], name: "score");
var school = Series.Create([1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4], name: "school",
    categories: new CategorySet<int>([1, 2, 3, 4]));
var spec = Gaussian(score).On(Intercept + Varying(Intercept, school));
var fit = GeneralizedLinearMixedModel.Fit(spec);
if (fit.Status == FitStatus.Success)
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
parameters. It uses the final working information for counts. It omits uncertainty in covariance
parameters and does not supply small-sample degrees of freedom or fixed-effect hypothesis tests.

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

Both paths use L-BFGS-B with nonnegative factor diagonals. The design stores only the active
group entries per row. The joint Cholesky factor is dense, requiring quadratic storage in
the number of observed group coordinates plus fixed coefficients. Use it for modest group counts.
Scale continuous predictors sensibly because the solver forms cross products.

- Inspect `Status` before accessing estimates. Missing rows, rank failures, separation and
  non-convergence withhold estimates. The solver requires at least two observed groups per block.
- Check `Iterations` and `ProjectedGradientNorm` against the chosen work limit and tolerance.
  Convergence is a local criterion. It cannot establish that all variance components are identifiable.
- `IsSingular` flags a fitted factor diagonal below `1e-4` in optimization units, relative to
  residual scale for Gaussian models. Zero variance is a valid boundary estimate.
- The [tests](../../test/Axiotypic.Numerics.Regression.Tests/MixedModelTests.cs) include closed-form
  balanced designs and independent [R fixtures](../../test/Axiotypic.Numerics.Regression.Tests/ReferenceValues/mixed_models.R)
  from [lmer](https://lme4.github.io/lme4/reference/lmer.html) and
  [glmer](https://lme4.github.io/lme4/reference/glmer.html) with one quadrature point.
  Running the .NET tests requires no R installation.
