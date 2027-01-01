# A Laplace approximation for Bayesian models

**Recommendation for [#591](https://github.com/axiotypic/axiotypic-dotnet/issues/591): stop.** Add no Laplace method to
the library and keep NUTS. The [trial](bayesian-laplace/trial.md) supports only fast approximate means and 90% intervals
in a logistic regression, judged over batches of 512 rows. The maintainer has decided that users do not need fast
answers for single rows, and the trial did not show that single answers are accurate.

The trial fitted 165 models and compared 348 sets of regression predictions with long NUTS runs. The approximation met
both accuracy limits on 136 sets, and on 89 of the 90 sets without a warning. Even then, 59 of the 89 held at least one
row whose mean was off by 0.2 percentage points or more. Every set missed the limits for tail probabilities. Through
mean prediction it was at least four times as fast as NUTS in every timed pair, including the checks.

Weighting the draws by the density of the model does not change the recommendation. In a [later
comparison](bayesian-laplace/reweight.md) it repaired most means and 90% intervals. It did not repair the 1% tail with very
rare events, or the model with groups.

The rest of this page is the earlier case for [#476](https://github.com/axiotypic/axiotypic-dotnet/issues/476), which
led to the trial.

In the [logistic benchmark](bayesian-laplace/README.md), fitting 4,096 observations and predicting 512 new probabilities
took 14 ms with Laplace and 916 ms with four parallel NUTS chains. The mean absolute gap from a longer NUTS run was
0.067 percentage points for Laplace and 0.026 for the shorter NUTS fit. All eight seeds met the exploratory limits.
With 512 training rows, three of eight Laplace fits missed the probability limit. In the
[globe example](#a-bounded-probability), the approximation can even change whether at least one hit is more likely than
none.

The [stress tests](bayesian-laplace/stress.md) narrow the case for a trial. With strongly correlated predictors,
Gaussian integration met both accuracy limits on five of five datasets drawn from the same population. Rare events
and nearly separated classes missed both limits on every dataset, even with a single peak and accurate curvature.
In the eight-group hierarchy, Laplace put the chance of a new group's rate falling below 20% at 25.2%. The longer
NUTS run put it at 6.1%. Use NUTS for these cases. More Gaussian draws cannot repair a poor approximation.

The [diagnostic comparison](bayesian-laplace/screen.md) suggests a useful warning for a trial. Estimate how much
posterior asymmetry shifts the actual predictions using two extra gradients per coordinate and one at the mode.
At a tolerance of 0.2 percentage points this flagged all 42 inaccurate fits and two of 15 accurate ones. On 40 fresh
regressions checked by numerical integration, it caught all 11 mean failures with no false alarms. A small shift
cannot establish accurate tails or rule out another mode. Keep the warning separate from the numerical fit checks.

Add a [paired check of the tails](bayesian-laplace/tails.md) to the trial. It caught 20 of 20 inaccurate symmetric
single-peak examples where the skew estimate is zero. It also warned on three of ten accurate examples. A distant
or narrow peak can escape every probe. When several modes are plausible, search from dispersed starts and check
their relative mass before trusting a single Gaussian.

## Options

| Choice | Benefit | Cost or risk |
| --- | --- | --- |
| Teach with worked examples | Exact answers separate approximation error from variation between runs. | No speedup for users fitting their own models. |
| Try an opt-in method on regressions | Many draws share one factorization. Users can check a prediction with NUTS on the same model. | A public method would need a reliable mode search, curvature checks and support for approximate draws in both languages and the file format. |
| Rule it out | Keeps one inference path to support. | Gives up the measured time saving on a common model. |

The [trial](bayesian-laplace/trial.md) took the second option with code outside the library. It varied the priors,
predicted outside the training distribution and counted failed fits. Integrating each Gaussian projection directly was
faster than drawing and removed draw noise. That is enough for each row, and for the mean of an average over a
population. The interval for that average depends on the rows together, so it needs joint draws. Any wider proposal
would also need the failure reports and safeguards below.

## Which density to approximate

McElreath's [`quap`][quap] takes formulas for priors and observations, finds a mode and uses the curvature there to
approximate the posterior. Its [defaults][defaults] use BFGS and leave automatic conversion of bounded parameters off.
The appeal for teaching is moving from a model straight to predictions. A Gaussian fitted directly to a probability can
put mass outside its support.

[Stan][stan] starts with a mode, fits a Gaussian in unconstrained coordinates and transforms each draw back.
The [Jacobian option](https://mc-stan.org/cmdstanr/reference/model-method-laplace.html) must agree with the mode search.
For Axiotypic, include the adjustment throughout. C# and F# callers would build the same model as for NUTS and choose
the inference method on the compiled model.

1. Let `θ = T(u)` take unconstrained coordinates to declared values. Maximize `ℓ(u) = log p(y, T(u)) + log |det T′(u)|`,
   including any custom log factors.
   [`CompiledModel.Evaluate`](../bayesian/src/Axiotypic.Statistics.Bayesian/CompiledModel.cs) already includes the
   adjustment once. The identity contributes zero, the exponential contributes `u` and the inverse logit contributes
   `log(p(1 − p))`.
2. At a local maximum `m`, the precision is `Q = −∇²ℓ(m)` and the covariance is `Q⁻¹`. Factor `Q = LLᵀ`. For each
   independent standard normal vector `z`, solve `Lᵀδ = z` and use `T(m + δ)`. This needs no explicit inverse.
3. Evaluate derived quantities and predictions on each joint draw. Changing coordinates changes density heights.
   `T(m)` need not be a mode or a mean on the declared scale.

## What users would see

### A Gaussian posterior

In the [shared test](statistical-modelling-plan.md#shared-gaussian-acceptance-test), the intercept and slope have
independent standard normal priors and the noise variance is one. With `x = [−1, 0, 1]` and `y = [1, 4, 4]` the gradient
is `[9 − 4a, 3 − 3b]`. The log density is exactly quadratic. The mode and mean are `[9/4, 1]`, the precision is
`diag(4, 3)` and the covariance is `diag(1/4, 1/3)`. At `x = 2`, the mean response `a + 2b` has expectation 17/4 and
variance 19/12. Simulating a new observation adds one to give 31/12.

The [package consumer](../bayesian/test/PackageConsumers/Gaussian.Tests/Program.cs) already checks these quantities.
In a separate check, minimizing the negative log target from zero took six value and gradient calls. Four more calls
for central differences recovered the curvature. All the moments above agreed within 1e-8. This checks the calculation
without Monte Carlo noise. The call counts alone establish no speed advantage.

### A bounded probability

Use the uniform prior in the [globe example](../bayesian/src/Axiotypic.Statistics.Bayesian/README.md#predict-the-next-nine-tosses).
After `k` hits in `n` tosses, `p` has a Beta(a, b) posterior with `a = k + 1` and `b = n − k + 1`. On the log odds
scale the Jacobian changes the log target to `a log p + b log(1 − p)` plus a constant. Its gradient is `a − (a + b)p`.
The Gaussian has center `log(a/b)` and variance `1/a + 1/b`. Its center maps to `a/(a + b)`, here the exact mean.
For six hits in nine that is 7/11, while the mode on the probability scale is 2/3.

| Observed hits | Expected hits in next nine, exact | Expected hits, Laplace | Nine misses, exact | Nine misses, Laplace |
| --- | ---: | ---: | ---: | ---: |
| 60 of 90 | 5.967 | 5.952 | 0.011% | 0.012% |
| 6 of 9 | 5.727 | 5.632 | 0.238% | 0.266% |
| 0 of 9 | 0.818 | 1.137 | 52.632% | 42.495% |

With zero hits in nine the density peaks at the boundary `p = 0`. The transformed Gaussian stays in bounds, yet assigns
just 1.44% probability to `p < 0.01` against the exact 9.56%. It makes at least one hit in the next nine more likely
than none. The exact result favors nine misses. Drawing more often from this Gaussian cannot fix either error.

To reproduce the table, average `9p` and `(1 − p)⁹` over each distribution. The exact answers are `9a/(a + b)` and the
product of `(b + j)/(a + b + j)` for `j = 0,…,8`. For Laplace, apply the inverse logit to the Gaussian before averaging.
Simpson's rule over ten standard deviations on either side, with 2,048 and 4,096 subintervals, gives the same displayed
digits. Using just the transformed center would hide the error in expected hits.

### Two peaks

Take an equal mixture of unit variance normals centered at −4 and 4. The exact mean is zero and half the mass lies
below zero. Start the search at 3 and it finds a mode near 4 with precision near one. The Gaussian puts only about
0.0032% below zero. Starting at −3 gives the opposite answer. Both fits pass the local checks. Starting at zero gives
a zero gradient but precision −15, so the curvature check rejects it. Different starts can reveal competing modes.
The number of starts reaching each one does not estimate its posterior mass.

## Cost and failure reports

- **Search.** [L-BFGS](../numerics/Optimization.md#l-bfgs) can minimize `−ℓ` using the negated gradient. Each start
  pays for every evaluation, including rejected line search steps. Keep the unused parameter check from NUTS. Report
  the start, stop reason, iterations, evaluations, final target and gradient norm. Return no draws if optimization
  fails or the result is nonfinite. Limiting the Gaussian example to one step leaves a gradient infinity norm of 5.
- **Curvature.** Use fresh central differences of the gradient, two calls per coordinate. The optimizer's limited
  history cannot supply a reliable posterior covariance. The three examples used gradient tolerance `1e-9` and
  difference step `1e-5`. In general, scale the steps and check step sensitivity and symmetry. For `d` coordinates
  a dense matrix needs O(d²) storage, Cholesky costs O(d³) and each draw costs O(d²) before transforms and predictions.
- **Diagnostics.** Report the differencing steps, asymmetry and estimated conditioning. Reject unstable or nonfinite
  curvature and any precision that fails [Cholesky](../numerics/src/Axiotypic.Numerics/LinearAlgebra/CholeskyFactorization.cs).
  Name the failed check and return no draws. Never quietly add jitter or switch methods. Report distinct solutions
  across starts and withhold a single combined fit. Agreement cannot establish that the Gaussian covers the posterior.

## Keeping approximate draws distinct

These contracts were possible designs for an API that returns joint draws. None is planned. The trial works with arrays
of unconstrained coordinates.

- **Prediction.** Add `LaplaceDraws` as a kind of [`ParameterDraws`](../bayesian/src/Axiotypic.Statistics.Bayesian/ParameterDraws.cs).
  Reserve `Posterior` for NUTS. Preserve the kind through `Keep`. For `PredictExpected` and `Simulate`, expose it
  through `Predictions.Source`. The [evidence checks][reuse] currently test for `Posterior`. Extend them to reject
  an earlier approximation after adding evidence.
  Exclude updates and NUTS model comparison until their assumptions have been checked separately.
- **Summaries.** Label estimates and predictive intervals "Laplace, local approximation" even for a single variable.
  Show the draw count and fit diagnostics. Give independent draws their own row order. The default `RowOrder.Steps`
  triggers [chain diagnostics](../bayesian/src/Axiotypic.Statistics.Bayesian/VariableDraws.cs). Make R-hat, chain ESS,
  energy and divergences unavailable. Monte Carlo error here measures only precision under the fitted Gaussian.
- **Files.** The [posterior format](saved-files.md#the-fields-of-a-posterior) would need a new `laplace` kind. Save
  draws, transforms, coordinates, seed, mode and fit diagnostics without NUTS transitions. Preserve the label and
  apply the existing checks for reloaded draws. Both `Load<Posterior>` and older readers must reject this kind.
  Test the round trip and predictions in both languages.

[quap]: https://github.com/rmcelreath/rethinking/blob/63705e7fffb809f5a90bd2e641803840448bdb16/man/quap.Rd#L5-L26
[defaults]: https://github.com/rmcelreath/rethinking/blob/63705e7fffb809f5a90bd2e641803840448bdb16/R/map-quap.r#L26
[stan]: https://github.com/stan-dev/docs/blob/5c77548f13f4c97610b6824ffac8ff12a3ffd6c6/src/reference-manual/laplace.qmd#L7-L35
[reuse]: ../bayesian/Predictions.md#predict-with-an-earlier-fit
