# Gaussian conditioning and state-space models for Bayesian analysis

This proposal starts with one question. **How does a measurement of one quantity change our estimate of another?** A
regression coefficient, next month's level and an unobserved site all have the same Gaussian update. The time model also
has to carry uncertainty from one period to the next. Build and check those two calculations before choosing a general
public interface.

The examples follow Marcel van Oijen, [*Bayesian Compendium*, second edition](https://doi.org/10.1007/978-3-031-66085-6)
(2024). Chapter numbers refer to that edition. The [workplan](workplan.md) assigns each library to a stream.
[Forecasting](forecasting-plan.md) defines the first user-facing result. The
[Gaussian process design](gaussian-processes.md) governs kernel and prediction behavior.

## What to deliver first

| Priority | Result | Check before extending it |
| --- | --- | --- |
| 1 | Condition a Gaussian vector in Numerics and use it in the structural forecaster | A hand calculation, a batch solve and a sequence of updates agree on the mean, covariance and log density |
| 1 | Forecast a whole year with missing months and uncertain settings | Compare two simple methods, fit the Nile series and reproduce the annual coverage experiment |
| 2 | Expose fixed-parameter matrix filtering and general conditioning after review | A static regression, an autoregression and a moving sensor agree with independent references |
| 2 | Add known-covariance regression, exponential covariance, uncertain trends and spatial predictions | Compare independent solves, observed and latent uncertainty, and held-out sites |
| 3 | Compare models by their evidence, sample without derivatives and condition Gaussian networks | Check exact model probabilities, repeated states and conditional independence |
| 4 | Decide which specialized methods justify separate designs | Each needs an application, an independent check and an example where a simpler method fails |

Keep the existing [monthly forecast task](https://github.com/axiotypic/axiotypic-dotnet/issues/235) focused on its
original users. The averaging comparison, owner decision and independent references can proceed in parallel. Integrate
the monthly model after the finite update passes its checks. Coordinate shared Numerics edits with the
[regression task](https://github.com/axiotypic/axiotypic-dotnet/issues/236). A general matrix API and spatial models can
follow separately.

## Condition a Gaussian vector

The public [`GaussianConditioning`](../numerics/Gaussian-conditioning.md) in `Axiotypic.Numerics` does this calculation.
Forecasting calls it too. Both MachineLearning and Bayesian can check the calculation without adding a dependency on
Forecasting.

Given state mean `m`, covariance `P` and a measurement `y = Hx + b + e` with independent zero-mean Gaussian error of
covariance `R`, form the following quantities. For joint Gaussian inputs take the observation mean, cross-covariance and
observation covariance directly from the joint distribution.

| Quantity | Calculation |
| --- | --- |
| Innovation, cross-covariance and innovation covariance | `v = y − Hm − b`, `C = PHᵀ`, `S = HC + R` |
| Gain | Factor `S` once and solve `S Kᵀ = Cᵀ` |
| Conditional mean and covariance | `m + Kv` and `P − KCᵀ` |
| Normalized log density for d observed components | `−(d log(2π) + log det S + vᵀ solve(S, v)) / 2` |

The table gives the exact result. Factor `S` once for solves and the log determinant. For a linear measurement keep `R`
separate and use the Joseph form `(I − KH)P(I − KH)ᵀ + KRKᵀ` or a square-root update verified against it. For a joint
input use the supplied blocks. A covariance-only query needs no means or measured values. It must return the same
covariance as the full calculation without computing a density.

### Valid inputs and failures

- Require compatible dimensions, finite entries and symmetric covariance inputs. Check both triangles before factoring.
  For a linear measurement require positive semidefinite `P` and `R` independently. For a joint input require the
  **whole** matrix `[[P, C], [Cᵀ, S]]` to be positive semidefinite. A zero variance requires a zero row and column.
- Test rank after scaling each positive diagonal to one by the same change of units on rows and columns. For a scaled
  matrix `A` of order `n`, use `τ = 64 n 2⁻⁵³ max(1, ‖A‖∞)` as the proposed roundoff bound. An eigenvalue below `−τ`
  fails the covariance check. Allow numerical zero modes in a prior, noise or joint block. Test equivalent units and
  cases on either side of the bound.
- Require a positive definite innovation. Report an exactly singular `S` separately from a positive pivot too small to
  resolve reliably. Use the same scaled bound on the smallest eigenvalue for the precision check. Allow noiseless
  measurements when `S` remains usable. Keep exact diffuse initialization separate.
- Distinguish malformed inputs, invalid covariances, singular innovations and loss of numerical precision. A malformed
  input is an exception that names the argument. The other three depend on the values, so they are a status. Check finite
  results, symmetry and the full posterior covariance. Average only roundoff-sized discrepancies between computed
  triangles. On failure return no partial result and leave inputs untouched. Never silently add jitter, take a
  pseudoinverse, floor variances or project onto the positive semidefinite cone.

### Numerical checks

Use absolute tolerance `1e−12` for the following small examples unless specified otherwise. Test both representations
when they carry the same information.

1. **Two coordinates.** Start with zero mean and covariance `[[4, 1], [1, 2]]`. Observe the first coordinate as 5 with
   error variance 1. The gain is `[4/5, 1/5]`, mean `[4, 1]`, covariance `[[0.8, 0.2], [0.2, 1.8]]` and log density
   `−(log(10π) + 5)/2`. The reference uses posterior precision. Undo a coordinate permutation and compare every entry.
   Compare a block of independent observations with successive updates, including the sum of log densities.
2. **Cancellation.** With `P = 1e16`, `H = 1` and `R = 1`, binary64 rounds `S` to `P`. Subtracting the gain term gives
   zero. Joseph and the scalar precision calculation `1 / (1/P + 1/R)` give 1 to working precision. The
   supplied joint blocks `P = C = S = 1e16` describe a deterministic relation with zero conditional variance. They
   cannot recover lost noise.
3. **Rank and exact data.** With zero mean, two identical unit-variance coordinates, `H = [1, 0]` and `R = 0`, observing
   3 gives mean `[3, 3]` and zero covariance. Observing the same coordinate exactly again makes `S` singular. With
   `P = I₂`, `C = [0.8, 0.8]ᵀ` and `S = 1`, reject the joint block. The implied posterior has diagonal entries 0.36 but
   the variance of the sum is −0.56.
4. **Correlated errors.** Take scalar `m = P = 1`, `H = [1, 1]ᵀ`, `b = [1, −1]ᵀ`, `y = [3, −1]ᵀ` and
   `R = [[4, 1], [1, 3]]`. The residual is `[1, −1]ᵀ`, `S = [[5, 2], [2, 4]]` and `K = [2, 3] / 16`. Check mean `15/16`,
   variance `11/16` and log density `−3.630421427529236`. Dropping the correlation gives variance `12/19`. Changing `y`
   to `[2, 0]ᵀ` gives mean 1 with the same covariance.

For positive definite `R = LLᵀ`, whiten `y`, `H` and `b` by solving with `L`. Update one independent row at a time. To
compare densities in the original units, subtract `sumᵢ log Lᵢᵢ` from the sum of whitened predictive log densities. In
the correlated case the whitened log density is `−2.431473791130051`. Omitting the correction overstates it by
`log(11)/2`. Permute rows and both covariance axes together and repeat.

## Forecast a monthly series

Use one Kalman filter. Separate prediction, observation, parameter fitting and simulation so a fixed model can be
verified before optimizing anything. Reuse the internal Numerics update for finite observations. Keep the diffuse phase
in Forecasting and switch only when its diffuse rank reaches zero.

1. **Changing level.** Predict with `Fm + a` and `FPFᵀ + Q`, then condition on the components observed in that period.
   Specify whether the initial state is already the first prediction. Keep a complete calendar. A missing period
   advances time without contributing an observation or log density. Track diffuse uncertainty separately for unknown
   starting values.
2. **Uncertain settings.** Frank Buckley chose weighted draws after the
   [comparison on the issue](https://github.com/axiotypic/axiotypic-dotnet/issues/235#issuecomment-8044976338).
   Report the best exact diffuse maximum likelihood setting and average over settings by default. Use a flat initial
   location, uniform steady-state gain `a` on [0, 1] and independent density proportional to `1/s` for the steady-state
   innovation variance. Then `Q = s a²` and `R = s(1 − a)`. Profile the scale for estimation and integrate it out for
   averaging. Follow the [fit and weight checks](forecasting-plan.md#estimate-the-variances) for the proposal correction,
   refinement limits, sensitivity to the prior and unstable fits.
3. **Trend and season.** Add slope, damping, an identifiable seasonal effect and then driver coefficients. Carry
   uncertainty in the initial state and coefficients. Say how much history each season requires. Require future drivers
   and distinguish inputs known in advance from observations that only become available later.
4. **Paths and backtests.** Draw one setting and a joint terminal state per future, then propagate all months. Reserve a
   permanent [random stream operation](../numerics/src/Axiotypic.Numerics/RandomNumbers/RandomStreamOperation.cs) for
   replay by path and run. Back-transform each path before summarizing. Report the original-scale mean and median for a
   log model. Derive intervals for periods and `Forecast.Total` from the simulated values and path totals. Summing
   monthly interval endpoints gives an invalid range.

Preserve the history-only fit, the point and Student t forecasts and `TryGetInterval`. Add a separate way to supply a
driver matrix at fit time and at each forecast origin. Test the last value and last season beside the chosen method.
Change a held-out outcome and prove earlier fits and predictions stay fixed. Keep an incomplete total out of the score.

### Forecast checks

| Reference | What to reproduce |
| --- | --- |
| [Hand calculation](forecasting-plan.md) | First predicted level 10 and variance 1, process variance 0.5 and measurement variance 1. For 10, 12, 11, 13 the gain stays at 0.5, levels are 10, 11, 11, 12 and squared errors sum to 8. |
| Three months ahead | In units of one-step variance, the variances are 1, 1.25 and 1.5. The total has variance **7.25** because the three independent surprises enter the total with coefficients 2, 1.5 and 1. Ignoring covariance gives 3.75. |
| Fixed Nile variances | At R = 15,099 and Q = 1,469.1 check the exact diffuse log likelihood against −633.4645636488787 to 1e−9 absolute and −633.4646 to 0.00005 separately. Keep small batch comparisons within 1e−12 absolute. |
| Estimated Nile variances | Fit R = 15098.51832409628 and Q = 1469.176360309515 to 1e−8 plus 1e−7 times the reference magnitude. Check −633.464563636246 to 1e−9 absolute, both absolute log-variance scores at most 1e−5 and a likelihood gain above 1e−8 on the log scale. |
| Weighted draws | Check mean gain and endpoint probabilities within 2e−4, variance means within 0.2% and level and range endpoints within 0.05% of the corresponding 90% width. Check small fixed-weight summaries to 1e−12 and mass to 1e−14. |
| Simulated coverage | With gain 0.3 and 5,000 series each, accept 4,486–4,701 covered annual totals at 24 months, 4,432–4,656 at 36 and 4,378–4,610 at 60 and 120. See the [simultaneous limits](forecasting-plan.md#verify-annual-coverage). |
| Trend, season and gaps | Compare a simulated series with statsmodels and KFAS using the same initialization. Include consecutive gaps, gaps at the start, insufficient history, confounded drivers and worker-order replay. |

Use the paths in the [planning guide](https://github.com/axiotypic/axiotypic-dotnet/issues/238) with triangular and
log-normal inputs. Vary one input at a time and check the surplus and budget split in C# and F#. Review package
installation separately. Keep ordered Bayesian validation in the [workflow plan](bayesian-workflow-plan.md). Overlapping
windows need their own uncertainty calculation.

## General state-space models

Numerics owns a single conditional. Forecasting owns the time loop in
[`KalmanFilter`](../numerics/src/Axiotypic.Statistics.Forecasting/README.md#track-several-quantities-at-once) and calls
the same public methods. Review their shape again when the trend case works. Parameters are fixed and the initial
distribution is proper and finite. Transitions, offsets, process covariance, observation matrices and observation error
covariance can vary with time. The filter gives the final state or a history of predictions, updates, residuals and
their log densities.

- **The caller declares the starting time.** The initial state is either the prediction for the first period or the state
  one period earlier. There is no default, because programs differ and both choices give plausible results.
- **Each step is also public.** `FilterState.Predict` and `FilterState.Observe` return new states. The filter repeats
  them, so a caller can choose the next measurement from the current covariance. A moving sensor needs this.
- **Failures follow the conditional.** Inputs of the wrong shape throw when a setting is created. Failures that depend on
  the values are a status, and the history ends at that period.
- **Rounding.** Each entry of `Fm + a` and `FPFᵀ + Q` is an exact sum of products, rounded once. The cumulative log
  density keeps its sum unrounded.

Check it as follows.

- **Static regression, Chapter 14.** Use an identity transition and zero process variance. Compare the precision
  equations, the affine Gaussian process and sequential observations. Use the
  [three line observations](#reproduce-the-gaussian-process-predictions) with independent errors of variance 3. With
  independent priors of mean zero and variance 10,000 the intercept and slope are 3.947243788 and 0.2286180744 within
  `1e−8`. Ordinary least squares gives 3.95 and 0.2285. Check covariance and density too.
- **Autoregression, Chapter 22.** Set `α = exp(−Δt / range)` and innovation variance `v(1 − α²)` with stationary
  starting variance `v`. Compare a 31-point path with the exponential covariance factor using the same innovations
  within `1e−10`. Include a measurement that averages components, correlated errors and partially missing observations.
  Select observed rows of `y`, `b` and `H` and the corresponding principal submatrix of `R` before whitening. Check the
  log density in the original units using only observed components.
- **Full history.** Compare each filtered state and cumulative log density with a joint solve using only the
  observations so far. A later smoother should match conditioning on the complete history. Changing a future observation
  can affect smoothing while leaving earlier filtered states unchanged.

### A moving sensor

Chapter 24 uses a seven-by-seven grid. Let `Dᵢⱼ = 0.75^distance` for Euclidean grid distance. Start with `P₀ = 80D`,
transition `0.9I`, process covariance `20D` and measurement variance 10. Predict before the first observation. Minimize
the **mean cell variance**. The variance of a regional average also depends on off-diagonal entries and can select
another site.

For forecast covariance `P`, the fall in its trace at cell r is `sumᵢ(Pᵢᵣ²) / (Pᵣᵣ + 10)`. Select the largest reduction
and subtract `P[:,r] P[r,:] / (Pᵣᵣ + 10)` from the forecast covariance. This gives the sequential reference below. Use
one-based row-major cells and choose the lowest index within `1e−10` of the minimum mean variance. Each later row
assumes that tie rule.

| Step | Equally good cells | Mean variance after measurement |
| ---: | --- | ---: |
| 1 | 25 | 65.22311 |
| 2 | 9, 13, 37, 41 | 63.64602 |
| 3 | 34, 40 | 60.87079 |
| 4 | 37 | 59.60091 |
| 5 | 12 | 58.05884 |
| 6 | 32 | 58.71804 |
| 7 | 16 | 59.60309 |
| 8 | 27 | 59.76689 |

The batch check starts over for every candidate. Set `q₀ = 80` and `qₜ = 0.81qₜ₋₁ + 20`. The unconditional covariance
between times t and s is `0.9^abs(t − s) q_min(t,s) D`. Form the covariance of all measurements including the candidate
and add 10 to its diagonal. Solve for the conditional variance at each current site. Compare all 392 batch scores with
the sequential calculation to absolute tolerance `1e−10`. Check the ties separately and the rounded optima within
`5e−6`. Changing a reading should change the mean while leaving all design scores fixed.

## Regression and spatial predictions

1. **Known covariance, Chapters 4 and 14.** Whiten response and design with the same factor. Fit by rank-aware least
   squares. Check identity against ordinary least squares, diagonal against weighted least squares and correlated errors
   against a precision solve. Separate absolute covariance from covariance up to scale.
   [Robust errors](https://github.com/axiotypic/axiotypic-dotnet/issues/236) preserve the original coefficients.
2. **Exponential covariance.** Add Matérn 1/2 for feature matrices and stationary curves. Test parameter derivatives,
   zero distance, repeated inputs, very long and short ranges, and unequal variance and length scale. Document the cusp
   at coincident inputs. Keep the two published parameter orders and the [exact solver checks](gaussian-processes.md).
   Require accuracy and performance evidence before replacing specialized factors.
3. **Uncertain trend, Chapters 15 and 16.** Include the Gaussian coefficient mean and `X Σβ Xᵀ` terms in training, cross
   and query blocks. Distinguish a latent signal from a noisy new measurement. Check both examples below.
4. **Emulation.** Cross nine Latin hypercube settings with five times. Verify every stratum. Hold out complete settings
   separately from times. Propagate uncertainty to calibration and explain what independent output fits lose.
5. **Spatial uncertainty, Chapters 23 and 24.** First integrate a common variance with a scaled inverse chi-squared
   prior. Check Student t predictions against quadrature. Then vary the range on a discrete grid with prior masses and
   mix joint draws. Distinguish fitted settings from integrated predictions. Compare a product kernel on separate space
   and time columns with a Kronecker reference, then remove observations.

### Reproduce the Gaussian process predictions

The inputs are the constructed examples in Sections 15.3 and 16.9 of the cited second edition, consulted on December 27,
2026. The book credits the authors under exclusive license to Springer Nature Switzerland AG. Only the numerical facts
are used here. Use Euclidean distance and no additional measurement noise. The reported variances are for latent values.
In each case form training covariance `A`, cross-covariance `c` and query variance `d`. Solve `Aw = c`. Check
`m(query) + wᵀ(y − m)` and `d − wᵀc` before rounding.

- **Uncertain line, Section 15.3.** At `x = [10, 20, 30]` observe `[6.09, 8.81, 10.66]`. The intercept and slope have
  independent zero-mean normal priors with variance 10,000. Add residual covariance `3 exp(−|x − z| / 10)` to
  `10000(1 + xz)` in all three blocks. At 10.1 and 15 the respective mean and variance pairs are
  `(6.117023, 0.05926102)` and `(7.437081, 1.410466)` within `1e−5`.
- **Fourth site, Section 16.9.** Use constant mean 2 and covariance `1.47 exp(−distance / 1.9115)`. One placement
  realizing the given distances is `(0, 3), (4, 0), (4, 3)` with observations `[0.7, 3.1, 2.2]`. The query `(0, 0)` has
  distances 3, 4 and 5 to those sites. Check mean 1.862632 and variance 1.387985 within `1e−6`.

## Model comparison and inference

**Evidence, Chapter 11.** [Predictive stacking](bayesian-exploration.md) optimizes held-out predictions. Model
probabilities require prior model weights and normalized joint likelihoods for the same data, units, transformations and
conditioning history. Require proper priors. Reject arbitrary unnormalized terms and incompatible data. An exact diffuse
likelihood for fitting a time series cannot by itself establish comparable model odds.

Sum log likelihoods within each joint parameter draw. For normalized weights combine draws with
`log Z = logsumexp(log weight + joint log likelihood)`. For a second batch integrate over earlier posterior draws and
count the earlier data only once. Check one batch against two, report Monte Carlo error and weight concentration, and
withhold unreliable odds. Preserve one model and one parameter draw across all outputs and times. An equal mixture of
constants 10 and 20 has mean 15 and no mass there.

**Analytical check.** Observe 10 with measurement variance 9. Give the two models equal prior probability and parameter
priors with means 8 and 10 and variances 1 and 16 respectively. Integrate the normal priors to get predictive variances
10 and 25. The first model has probability 0.5641803271417954. Check the analytical calculation within `1e−12` and set a
separate statistical tolerance for simulation. A comparison of process models also needs a stated prior on every extra
parameter and evidence that the integral is well resolved.

**Sampling, Chapters 5 to 9 and 14.** For a deterministic simulator without derivatives, first try symmetric random-walk
Metropolis on a scalar log density. Define coordinates, support, Jacobians, rejected repeats, failure handling and
replay. Tune only in warm-up. Check a normal posterior with mean 0.75 and variance 0.25, correlated targets, bounds and
separated modes. Retain NUTS for differentiable models. Start rejection, importance sampling and conditional Gibbs with
checked examples.

**Gaussian networks, Chapter 16.** Keep the [graph library](causal-modeling-plan.md) independent of numerical code. In a
consumer, convert ordered regressions with independent errors into a joint Gaussian and recover the factors. Check
chains, forks, colliders, exact coefficient cancellation and conditioning versus intervention. Covariance alone cannot
orient causal arrows.

## Examples and later decisions

| Chapters | First useful comparison | Further decision |
| --- | --- | --- |
| 1 to 5 | Error propagation, finite odds, conjugate updates, maximum entropy and bounds and improper priors | Which constrained distributions need a public API |
| 6 to 10, 12 and 17 | Nonlinear growth, uncertain inputs, model discrepancy, three pooling choices, sensitivity and diagnostic plots | Which simulator adapters or adaptive samplers justify a separate trial |
| 13 and 14 | Linear Bayes, rejection ABC, information criteria and all thirteen straight-line routes with explicit assumptions | Respect the [Laplace trial](bayesian-laplace.md). Assess variational methods and INLA separately. Keep JAGS as an optional reference. |
| 18 and 19 | Compare paired risk estimators, expected utility and the value of information with a known optimum | Separate uncertainty about risk from simulation error |
| 20 and 21 | Compare a [smoothing spline](smoothing-splines.md) with regression, and naive with correlated classification. Check the ten Bernoulli terms after the network softmax. | Additive mixed models need their own design. Follow the [MachineLearning plan](machine-learning-plan.md) for estimators and training. |
| 22 to 25 | Test structural forecasts against baselines and sensor placement against a fixed grid | Require a real failure case before adding ARIMA, nonlinear or particle filters, spatial random fields, active emulation or Bayesian optimization |

## Verify the references

From the repository root, run the [example](bayesian-compendium-reference.cs) and the
[tests](../eng/test/Axiotypic.Engineering.Tests/GaussianExamplesTests.cs) with the pinned SDK.

```shell
dotnet run --file docs/bayesian-compendium-reference.cs -c Release --
dotnet test --project eng/test/Axiotypic.Engineering.Tests --filter-class Axiotypic.Engineering.Tests.GaussianExamplesTests
```

The [calculations](GaussianExamples.cs) use fixed examples and existing linear algebra. The tests check the
two-coordinate posterior, cancellation, whitening, the invalid joint block, the three Gaussian process predictions, the
forecast total, exact model odds and every sensor score. Future product tests must call the proposed APIs independently.

Export the full batch reference as CSV with one header and 392 rows. The columns are `step`, `cell` and `meanVariance`.
The first two are one-based. The last uses invariant round-trip precision. Compare by both indices.

```shell
dotnet run --file docs/bayesian-compendium-reference.cs -c Release -- --scores
```

Follow the [validation plan](numerical-validation.md) for provenance, independent reference programs and tolerances. Use
synthetic or permitted primary data. Keep external tools out of the .NET tests, record seeds and failures, and separate
long coverage studies from fast checks. Compare both C# and F# callers before publishing an API. Measure repeated fits
in Release JIT separately from startup and report allocations alongside numerical accuracy.
