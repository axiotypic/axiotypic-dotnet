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
original users. A general matrix API and spatial models can follow separately. Examples that use existing APIs can
proceed independently.

## Condition a Gaussian vector

Use an internal calculation in `Axiotypic.Numerics` first. Forecasting already references it. Both Learning and Bayesian
can check the calculation without adding a dependency on Forecasting.

Given state mean `m`, covariance `P` and a measurement `y = Hx + b + e` with independent zero-mean Gaussian error of
covariance `R`, form the following quantities. For joint Gaussian inputs take the observation mean, cross-covariance and
observation covariance directly from the joint distribution.

| Quantity | Calculation |
| --- | --- |
| Innovation, cross-covariance and innovation covariance | `v = y − Hm − b`, `C = PHᵀ`, `S = HC + R` |
| Gain | Factor `S` once and solve `S Kᵀ = Cᵀ` |
| Conditional mean and covariance | `m + Kv` and `P − KCᵀ` |
| Normalized log density for d observed components | `−(d log(2π) + log det S + vᵀ solve(S, v)) / 2` |

Reuse the factor for solves and the log determinant. For a linear observation compare the Joseph covariance update
`(I − KH)P(I − KH)ᵀ + KRKᵀ` with the block result. Guard against cancellation, loss of symmetry and negative variance. A
sensor design should be able to ask for covariance alone.

Check dimensions, symmetry, finite entries and valid covariance blocks. Allow positive semidefinite state covariance and
noiseless observations when the innovation covariance is positive definite. Report a singular observation system
explicitly. Do not add jitter or take a pseudoinverse silently. Keep exact diffuse initialization separate from finite
conditioning.

**First check.** Start with zero mean and covariance `[[4, 1], [1, 2]]`. Observe the first coordinate as 5 with error
variance 1. The gain is `[4/5, 1/5]`, the new mean is `[4, 1]`, the covariance is `[[0.8, 0.2], [0.2, 1.8]]` and the log
density is `−(log(10π) + 5)/2`. Check all entries to absolute tolerance `1e−12`. The reference uses the posterior
precision instead of the gain.

Permute coordinates and undo the permutation. Split independent observations into scalar updates and compare with one
block. For correlated errors use a joint update or whiten the observations and the design together. Include a case in
which treating correlated errors as independent gives a different answer.

## Forecast a monthly series

Use one Kalman filter. Separate prediction, observation, parameter fitting and simulation so a fixed model can be
verified before optimizing anything.

1. **Changing level.** Predict with `Fm + a` and `FPFᵀ + Q`, then condition on the components observed in that period.
   Specify whether the initial state is already the first prediction. Keep a complete calendar. A missing period
   advances time without contributing an observation or log density. Track diffuse uncertainty separately for unknown
   starting values.
2. **Uncertain settings.** Report the best setting and average over settings by default. The
   [comparison on the issue](https://github.com/axiotypic/axiotypic-dotnet/issues/235#issuecomment-8044976338) favors
   weighted draws for three or four settings. Weighted draws and NUTS both gave 89.9% annual coverage in the 60-month
   comparison. The Forecasting owner should confirm the choice. Specify the prior, proposal correction, effective count,
   largest weight, refinement budget and failure rule. Check sensitivity to the prior with short histories and weight
   concentration with long ones.
3. **Trend and season.** Add slope, damping, an identifiable seasonal effect and then driver coefficients. Carry
   uncertainty in the initial state and coefficients. Say how much history each season requires. Require future drivers
   and distinguish inputs known in advance from observations that only become available later.
4. **Paths and backtests.** Draw one setting and a joint terminal state per future, then propagate all months. Reserve a
   permanent [random stream operation](../numerics/src/Axiotypic.Numerics/RandomStreamOperation.cs) for replay by path
   and run. Back-transform each path before summarizing. Report the original-scale mean and median for a log model.
   Derive intervals for periods and `Forecast.Total` from the simulated values and path totals. Summing monthly interval
   endpoints gives an invalid range.

Preserve the history-only fit, the point and Student t forecasts and `TryGetInterval`. Add a separate way to supply a
driver matrix at fit time and at each forecast origin. Test the last value and last season beside the chosen method.
Change a held-out outcome and prove earlier fits and predictions stay fixed. Keep an incomplete total out of the score.

### Forecast checks

| Reference | What to reproduce |
| --- | --- |
| [Hand calculation](forecasting-plan.md) | First predicted level 10 and variance 1, process variance 0.5 and measurement variance 1. For 10, 12, 11, 13 the gain stays at 0.5, levels are 10, 11, 11, 12 and squared errors sum to 8. |
| Three months ahead | In units of one-step variance, the variances are 1, 1.25 and 1.5. The total has variance **7.25** because the three independent surprises enter the total with coefficients 2, 1.5 and 1. Ignoring covariance gives 3.75. |
| Nile flow | Fit 100 years. Compare measurement and level variances to 15,099 and 1,469.1. Separately check the exact diffuse log likelihood of −633.4646 in statsmodels 0.14.6. Pin the full-precision inputs, normalization and tolerance before comparing rounded results. |
| Simulated coverage | At smoothing setting 0.3, generate 5,000 series at each of 24, 36, 60 and 120 months. The reference 90% intervals cover the next annual total in 92%, 91%, 90% and 90% of cases. Set simultaneous bounds before running, allowing for rounding and Monte Carlo error in both experiments. |
| Trend, season and gaps | Compare a simulated series with statsmodels and KFAS using the same initialization. Include consecutive gaps, gaps at the start, insufficient history, confounded drivers and worker-order replay. |

Use the paths in the [planning guide](https://github.com/axiotypic/axiotypic-dotnet/issues/238) with triangular and
log-normal inputs. Vary one input at a time and check the surplus and budget split in C# and F#. Review package
installation separately. Keep ordered Bayesian validation in the [workflow plan](bayesian-workflow-plan.md). Overlapping
windows need their own uncertainty calculation.

## General state-space models

Review the public boundary after the level and trend cases work. Numerics owns a single conditional. Forecasting owns
the time loop. Start with fixed parameters and a proper finite initial distribution. Allow time-varying transitions,
offsets, process covariance, observation matrices and observation error covariance. Offer a final-state result and
optional histories of predictions, updates, residuals and their log densities.

- **Static regression, Chapter 14.** Use an identity transition and zero process variance. Compare the precision
  equations, the affine Gaussian process and sequential observations under the same coefficient prior. With independent
  prior variances 10,000 and observation variance 3, the example gives 3.947243788 and 0.2286180744 within `1e−8`.
  Ordinary least squares gives 3.95 and 0.2285. Check covariance and density too.
- **Autoregression, Chapter 22.** Set `α = exp(−Δt / range)` and innovation variance `v(1 − α²)` with stationary
  starting variance `v`. Compare a 31-point path with the exponential covariance factor using the same innovations
  within `1e−10`. Include a measurement that averages components, correlated errors and partially missing observations.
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
and add 10 to its diagonal. Solve for the conditional variance at each current site. Compare the optimum with the table
within half a unit in the last decimal place. A future implementation should also compare every candidate and show that
changing a reading changes the mean while leaving the design scores fixed.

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
   and query blocks. Distinguish a latent signal from a noisy new measurement. At 10.1 and 15 check means 6.117023 and
   7.437081 and variances 0.05926102 and 1.410466 within `1e−5`. For the fourth site check mean 1.862632 and variance
   1.387985 within `1e−6`.
4. **Emulation.** Cross nine Latin hypercube settings with five times. Verify every stratum. Hold out complete settings
   separately from times. Propagate uncertainty to calibration and explain what independent output fits lose.
5. **Spatial uncertainty, Chapters 23 and 24.** First integrate a common variance with a scaled inverse chi-squared
   prior. Check Student t predictions against quadrature. Then vary the range on a discrete grid with prior masses and
   mix joint draws. Distinguish fitted settings from integrated predictions. Compare a product kernel on separate space
   and time columns with a Kronecker reference, then remove observations.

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
| 20 and 21 | Compare a [smoothing spline](smoothing-splines.md) with regression, and naive with correlated classification. Check the ten Bernoulli terms after the network softmax. | Additive mixed models need their own design. Follow the [Learning plan](machine-learning-plan.md) for estimators and training. |
| 22 to 25 | Test structural forecasts against baselines and sensor placement against a fixed grid | Require a real failure case before adding ARIMA, nonlinear or particle filters, spatial random fields, active emulation or Bayesian optimization |

## Verify the references

From the repository root, run the [example](bayesian-compendium-reference.cs) and the
[tests](../eng/test/Axiotypic.Engineering.Tests/GaussianExamplesTests.cs) with the pinned SDK.

```shell
dotnet run --file docs/bayesian-compendium-reference.cs -c Release --
dotnet test --project eng/test/Axiotypic.Engineering.Tests --filter-class Axiotypic.Engineering.Tests.GaussianExamplesTests
```

The [calculations](GaussianExamples.cs) use fixed examples and existing linear algebra. The tests check the
two-coordinate posterior, the forecast total, exact model odds and all eight sensor choices. They establish reference
values. Future product tests must call the proposed APIs independently.

Follow the [validation plan](numerical-validation.md) for provenance, independent reference programs and tolerances. Use
synthetic or permitted primary data. Keep external tools out of the .NET tests, record seeds and failures, and separate
long coverage studies from fast checks. Compare both C# and F# callers before publishing an API. Measure repeated fits
in Release JIT separately from startup and report allocations alongside numerical accuracy.
