# Reference values

The Bayesian tests compare their results with the JSON and CSV files in this directory. Python and R scripts write
most of them. The .NET build and tests only read the files, so they do not need Python, R or the network.
The [NetMC files](netmc/README.md) and the [energy files](energy/README.md) have their own pages.

| Script | Writes | Contents |
| --- | --- | --- |
| `distributions.py` | `distributions.json` | Log densities and their derivatives, from [mpmath](https://mpmath.org/) at 700 digits. [`DistributionReferenceTests`](../DistributionReferenceTests.cs) reads them. |
| `multivariate_normal.py` | `multivariate_normal.json` | Joint normal log densities and gradients for complete and incomplete rows. [`MultivariateNormalTests`](../MultivariateNormalTests.cs) reads them. |
| `negative_binomial_posterior.py` | `negative_binomial_posterior.json` | The exact [posterior](#negative-binomial-posterior) of a model with two parameters, by numerical integration. [`NegativeBinomialPosteriorTests`](../NegativeBinomialPosteriorTests.cs) reads it. |
| `count_mixtures.py` | `count_mixtures.json` | [Fish per trip](#fish-per-trip): exact results for three laws of counts, by numerical integration, and the maximum of one likelihood. [`CatchModelTests`](../CatchModelTests.cs) and the test of the sample programs read them. |
| `CheckHunters.cs` and `count_mixtures.py --hunters` | No file | Check the [published hunter counts](#published-hunter-counts) in `hunters.csv` and compare two posterior means with Table 13.6. |
| `best_fit.py` | `best_fit.json` | [Best-fit estimates](#best-fit-estimates) of two models with their standard errors, at 40 digits. [`FindBestFitTests`](../FindBestFitTests.cs) reads them. |
| `published_posteriors.py` | `published_posteriors.json` | Data, posterior means and mean squares from [posteriordb](https://github.com/stan-dev/posteriordb), with their Monte Carlo standard errors. The script checks each average against the 10,000 reference draws from Stan. |
| `stan_gradients.py` | `stan_gradients.json` | Log densities and [gradients from Stan](#gradients-from-stan) for the nine published posteriors at fixed points. [`PublishedGradientTests`](../PublishedGradientTests.cs) reads them. |
| `pareto_smoothing.py` | `pareto_smoothing.json` | [Pareto smoothing](#pareto-smoothing) with ArviZ Stats. The file holds the log likelihoods, tail shapes, held-out log densities and package versions. One case also records the weights, their effective sample size and a predictive percentile. |
| `stacking.py` | `stacking.json` | [Rankings and stacking weights](#stacking-weights) with ArviZ Stats, and the same weights at 40 digits. [`ModelRankingTests`](../ModelRankingTests.cs) reads them. |
| `group_average.py` | `group_average.json` | [Averages over a group effect](#averages-over-a-group-effect), by numerical integration at 25 digits. [`GroupAverageTests`](../GroupAverageTests.cs) reads them. |
| `log_sum_exp.py` | `log_sum_exp.json` | [Sums of logarithms](#sums-of-logarithms) at 60 digits. [`LogSumExpTests`](../LogSumExpTests.cs) reads them. |
| `normal_probability.py` | `normal_probability.json` | [Normal probabilities](#normal-probabilities) in both tails at 700 digits, and the posterior of a signal detection model by numerical integration. [`NormalProbabilityTests`](../NormalProbabilityTests.cs) reads them. |
| `ordered_logistic.py` | `ordered_logistic.json` | [Ordered answers](#ordered-answers): probabilities and slopes at 100 digits, a posterior by numerical integration, and an example with the answers no and yes. [`OrderedLogisticTests`](../OrderedLogisticTests.cs) reads them. |
| `nist_mcmc.py` | `nist_mcmc.json` | The observations of NIST's six MCMC datasets, with every certified result and the [digits to require](#digits-to-require) of each. [`NistMcmcTests`](../NistMcmcTests.cs) reads them. |
| `batch_comparison.py` | `batch_comparison.json` | [Workflow batches](#workflow-batches): held-out scores and shares of simulated datasets for three models and two sets of labels. |
| `batch_studies.py` | `batch_studies.json` | [Batch studies](#batch-studies): how often a planned study claims that one process is better. [`BatchStudiesTests`](../BatchStudiesTests.cs) reads them. |
| `probability_priors.py` | `probability_priors.json` | [Priors set through probabilities](#priors-set-through-probabilities): beta shapes for stated quantiles, and the priors and posteriors of coefficients. [`BetaElicitationTests`](../BetaElicitationTests.cs) and [`ProbabilityPriorTests`](../ProbabilityPriorTests.cs) read them. |
| `replication.R` | `replication.csv` | [Grouped binomial replication](#grouped-binomial-replication) with Wald intervals and posterior grid integration. |
| `prior_scales.py` | `prior_scales.json` | [Other prior scales](#other-prior-scales) for the first of these studies, on a grid. |
| `held_out_logit.py` | `held_out_logit.json` | [Scores of rows that a fit did not see](#scores-of-rows-that-a-fit-did-not-see) for the first of these studies, on a grid. |
| `rows_without_trials.py` | `rows_without_trials.json` | [Standard errors without empty rows](#standard-errors-without-empty-rows): exact scores of two beta-binomial models, for rows and for groups. [`UnitsWithoutTrialsTests`](../UnitsWithoutTrialsTests.cs) reads them. |
| `chain_diagnostics.R` | `chain_diagnostics.json` | [Chains of draws](#chain-diagnostics-from-r) with their rank diagnostics from R's [posterior](https://mc-stan.org/posterior/) package, or their diagnostics on the original scale from base R. |
| `precision.py` | `precision.json` | [Monte Carlo errors and effective sample sizes](#monte-carlo-precision) from ArviZ Stats. |

## Hunter counts

**C45-synthetic.** The [C#](../HunterTests.cs) and
[F#](../../Axiotypic.Statistics.Bayesian.FSharp.Tests/HunterTests.fs) tests use original, fictional counts created
December 29, 2026 under this repository's MIT license. The three blocks have 12, 14 and 12 hunters aged 30, 40 and 50
with 20, 33 and 50 trips each. Keep every row, including the first zero. The 38 hunters made 1,302 trips. Their mean
age is 40 when each person counts once. The unequal exposures make weighting age by trips detectable.

### Check the density

At intercept −1.5, slope 0.02 per year and quadratic coefficient −0.006 per year squared, the three log rates before
individual effects are −2.3, −1.5 and −1.9. Use precision 4, first effect −0.25, remaining effects zero and a fresh
standard normal variate of zero. Compute the log joint by adding these terms independently of the graph.

- For each hunter add y log λ − λ − log(y!), where λ is trips times the exponential of log rate plus effect.
- For each coefficient b add −log(2000π)/2 − b²/2000.
- With a = 0.001, the gamma prior on log precision contributes a log(4a) − 4a − log Γ(a), including the change of
  variable. The series for log Γ(1 + a) minus log a gives log Γ(a) = 6.907178885383853.
- In the noncentered case add 39 standard normal log densities, one at −0.5 and 38 at zero. This gives
  −178.5448912036486. In the centered case add 38 log 2 for the scale of the fitted effects, giving −152.20529834237067.
  Compare to 10⁻¹⁰. Omitting the log precision Jacobian alone changes the result by log 4.

### Integrate the posterior

The independent reference uses double precision grid sums. Integrate out each hunter separately, then combine the
three age groups. Let r be the log rate per trip at a given age before any individual effect, t the number of trips,
s the random-effect standard deviation and v the log count intensity. For each observed y integrate
`exp(y v − exp(v) − (v − log(t) − r)² / (2s²)) / s` over v. Multiply these integrals within each age group.
The omitted factorials and normalizing constants cancel from the posterior means.

For log rates (L, M, H) in age order the coefficients are M, b = (H − L)/20 and q = (H + L − 2M)/200. The Jacobian is
constant. Multiply the three group products by `exp(−(M² + b² + q²)/2000 − 0.002 log(s) − 0.001/s²)`, including the
gamma prior transformed to log s. Sum the weights, the weights times q and the weights times s over all triples and
log s. Divide the last two sums by the first.

Use left endpoints from −6 to 2 for each log rate with spacing h and from −5 to 2 for log s with spacing h/2.
For v use −12 to 6 with spacing min(h, s), including that spacing in each integral to resolve narrow normal densities.
At each s omit group products smaller than 10⁻¹⁸ times that group's maximum. Halving h from 0.1 to 0.05 gives
−0.00589859350448 and 0.56023112039. Both means change by less than 10⁻¹¹. Widening the three ranges to
[−7, 3], [−6, 2.5] and [−20, 8] at h = 0.1 also changes them by less than 10⁻¹¹. These are convergence checks.

Seeds 4501 and 4502 drive separate centered and noncentered fits. Each has four chains of 20,000 draws after 1,000
warm-up steps. Require no divergences or depth hits, rank-normalized split R-hat at most 1.01 and bulk and tail
effective sizes of at least 8,000 for both quantities. For each of the four means allow four Monte Carlo standard
errors plus 10⁻⁹ for q or 10⁻⁶ for s. For simulated counts (seed 4503) allow five conditional standard deviations
for each total given the draws.

The new hunter's mean rate exp(r + s²/2) at fixed parameters has no finite posterior average here. To see why, keep
the coefficients and all fitted effects in a bounded box of positive volume. The likelihood has a positive minimum
there. For s ≥ 1, the 38 normal densities together are bounded below by a positive constant times s⁻³⁸. The gamma
prior gives s a density proportional to `s^(-1.002) exp(−0.001/s²)`. No such power of s can offset exp(s²/2) in the
integral. This is why the example uses predictive intervals and the test conditions on the draws.

### Compare mixtures

For C03 fix the log rate at log(0.2) − log(1.5)/2 and s² at log(1.5). Completing the square gives E[exp(sZ)] =
exp(s²/2) for a standard normal Z. Ten trips then give a random intensity with mean 2 and variance 2. Conditional
Poisson variation adds 2 to the variance. The [gamma mixture](../../../../numerics/test/Axiotypic.Statistics.Tests/CountMomentsTests.cs)
has the same moments. Its zero probability is 1/4. For the lognormal mixture integrate exp(−λ) against the standard
normal density on [−12, 12] at spacing 0.1 to get 0.2289163806762373. A fixed intensity of 2 gives exp(−2).
For 50,000 draws (latent seed 303, count seed 304) allow 0.05 on each mean, 0.25 on intensity variance, 0.35 on
count variance and 0.009 on each zero frequency. The two mixtures' zero frequency intervals are disjoint.

### Published hunter counts

[PublishedHunterTests](../PublishedHunterTests.cs) checks [C45](../../../../docs/categorical-models-checks.md#c45)
against section 13.5 of Ronald Christensen's [Log-Linear Models and Logistic Regression](https://doi.org/10.1007/978-3-031-69038-9)
(third edition, 2025). Table 13.5 on page 499 gives the measurements for 38 hunters. Table 13.6 on page 500 gives
the posterior means. The published data and C45-synthetic both total 1,302 trips, but the individual rows differ.

We consulted the book on December 29, 2026. The [source decision][hunter-source] allows us to transcribe only the
measurements under the [publication rule](../../../../docs/numerical-validation.md#where-real-data-comes-from).
The book remains under copyright. [hunters.csv](hunters.csv) records age in years, trips and total armadillo kills
in printed row order. We kept all six zero counts and all 38 ages. The table spans 16.5 to 65.8 years, although
the text on page 501 gives 20 to 66.

We read the rows visually, then read the PDF text independently by column for [HunterData](../HunterData.cs).
[CheckHunters.cs](CheckHunters.cs) compares every entry and checks the printed totals of 38 hunters and 1,302 trips.
CSV SHA-256 (UTF-8, LF) `57BEBE9BD105FC8BD09AE1DF8988BE8730B47727ACB79E8E5881DE4487912561`.

Run these checks from this directory. Only the second command needs Python.

```shell
dotnet run --file CheckHunters.cs --
uv run --locked count_mixtures.py --hunters
```

Each hunter contributes one age to the mean, 1408.3 / 38 years. Trips set the exposure in the Poisson model. With age
in years, the three coefficients have independent normal priors with mean zero and variance 1,000. The precision of
the effects has a gamma prior with shape and rate 0.001. These are the priors on page 500. The author's
[companion program](https://www.stat.unm.edu/~fletcher/R-LOGLIN3.pdf#page=145) uses variance 10,000 and gamma shape and
rate 0.0001. Both fits use the sample's design in decades. Divide the quadratic coefficient by 100 to recover the
coefficient in years. The centered test draws each effect directly. The noncentered fit uses `CatchModel.LogNormalRates`
to multiply a standard normal draw by the standard deviation of the effects.

We [set the limits][hunter-source] before fitting either form. Each uses four chains with 1,000 warm-up steps and
10,000 retained draws per chain at target acceptance 0.95. The centered form uses seed 4501 and the noncentered form
uses 4502. Both must pass `CheckSampling`.

Table 13.6 reports posterior standard deviations s of 0.000676 and 0.098589. It gives no effective sample sizes.
The companion program retains 50,000 draws. To allow for dependence between successive draws, we assume that the
book's estimates have the precision of 1,000 independent draws. Each fit must give at least 4,000 effective draws for
each mean and a Monte Carlo standard error of at most s / √4000. For each difference we allow half a unit in the last
printed place plus four combined standard errors, `0.0000005 + 4s √(1/1000 + 1/4000)`. Numerical integration uses no
random draws, so omit the 1/4000 term. On a finer, wider grid the two integrated means must change by less than 1e-9
and 1e-6, respectively.

| Posterior mean | Table 13.6 | Integration | Centered | Noncentered |
| --- | ---: | ---: | ---: | ---: |
| Quadratic coefficient per year squared | −0.002747 | −0.00272406 | −0.00272556 | −0.00272548 |
| Standard deviation of the effects | 0.437528 | 0.435966 | 0.434926 | 0.436426 |

Both forms passed the sampling checks. Changing only the priors to those in the companion program moved the integrated
means to −0.00272394 and 0.435775. The differences from the book exceed rounding alone but fit within the allowance
for simulation error.

For a new hunter 7.5 years above the mean, fix the coefficients in years at (−1, 0.06, −0.003) and σ at 0.5.
Draw 100,000 fresh effects with seed 4503. The average rate must be within five standard errors of
`m = exp(xβ + σ²/2)`, where the standard error is `m √((exp(σ²) − 1) / 100000)`. Only the effect varies.
Averaging that rate over the posterior would give an infinite mean under this prior.

[hunter-source]: https://github.com/axiotypic/axiotypic-dotnet/issues/1402#issuecomment-8192720719

## Coal mining counts

[`coal.json`](../../../samples/ChangeYear/coal.json) records the 111 annual counts in Code 1 of
[Abril-Pla et al. (2023)](https://doi.org/10.7717/peerj-cs.1516), published September 1, 2023. We transcribed the
measurements on December 27, 2026 under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).
See the [notice](../THIRD-PARTY-NOTICES.txt). The code's year range excludes 1962. The two missing counts in 1890 and
1934 are null. The 109 observed counts total 188.

[`MarginalizationTests`](../MarginalizationTests.cs) gives each year from 1851 through 1961 the same chance of being
the first year at the new rate. With independent exponential priors of rate one, a segment with n observations
and s events contributes s! / (n + 1)^(s + 1) after integrating out its rate. The omitted count factorials are the
same for every split. Multiply the two segment contributions and normalize over the 111 years.

For seed 279 and four chains of 1,000 retained draws, allow absolute errors of 0.18 years in the mean, 0.20 years
in the standard deviation, 0.012 in each year probability and 0.05 and 0.025 in the two mean rates. For scale, the
conditional standard deviations near the change are about 0.28 and 0.12 events per year. With 1,000 independent
draws the errors allowed for the rates are about six standard errors. Averaging conditional probabilities removes
the variation from sampling a year at each draw.

## Update the values

Install [uv](https://docs.astral.sh/uv/), then run a script from this directory:

```shell
uv run --locked distributions.py
uv run --locked multivariate_normal.py
uv run --locked negative_binomial_posterior.py
uv run --locked count_mixtures.py
uv run --locked published_posteriors.py
uv run --locked --group stan stan_gradients.py
uv run --locked --group arviz pareto_smoothing.py
uv run --locked --group arviz stacking.py
uv run --locked --group arviz precision.py
uv run --locked group_average.py
uv run --locked log_sum_exp.py
uv run --locked normal_probability.py
uv run --locked ordered_logistic.py
uv run --locked nist_mcmc.py
uv run --locked batch_comparison.py
uv run --locked batch_studies.py
uv run --locked probability_priors.py
uv run --locked prior_scales.py
uv run --locked held_out_logit.py
uv run --locked best_fit.py
```

With nothing changed, a script should leave its file as it was. The ArviZ values can differ in their last digits, as
[Pareto smoothing](#pareto-smoothing) explains. To move to newer packages, edit `pyproject.toml` and run `uv lock` first.
Commit `uv.lock` and the JSON together, and check any value that moved.

## Multivariate normal rows

The script uses synthetic measurements. It builds the covariance from standard deviations and correlations, then
from loadings, factor correlations and residual variances. For each row it selects the measured columns and computes
the determinant and quadratic form with mpmath at 60 digits. It checks the log density against SciPy and uses
`mp.diff` to differentiate the total, including the LKJ prior on the logit scale. The absolute tolerance of 1e-12
allows for rounding in the double precision matrix operations on these small examples.

## Averages over a group effect

Each case is one group with a few or many rows. The script multiplies the likelihoods of the rows at one value of the
effect and integrates the product over the normal prior of the effect, which has mean 0.3 and standard deviation 1.2.
All the numbers are invented.

| List | Response | Groups |
| --- | --- | --- |
| `yesNo` | Yes or no answers to questions with known slopes and difficulties | Mixed answers, all yes, all no, and 1, 20 or 200 rows |
| `counts` | Poisson counts with rate exp(effect) | No events, few events and many |
| `studentT` | Measurements with Student t noise, 4 degrees of freedom and scale 0.25 | Rows close together, and rows so far apart that the product has a shoulder or two peaks |

mpmath integrates between points around each peak. SciPy's adaptive integration must agree to one part in 10⁹. The
integral stops 30 standard deviations from the mean of the prior, which leaves out less than exp(-440) of its area.
`LogLikelihood` halves its steps until that changes the logarithm by at most 1e-6, so the tests allow that much.

## Negative binomial posterior

The model fits eight invented counts: 3, 0, 10, 0, 5, 1, 2 and 6. The mean has a gamma prior with shape 2 and rate 0.5.
The precision has an exponential prior with rate 0.5. For mean m and precision r, the variance of a count is m + m²/r.

The script multiplies the prior by the likelihood and adds the products over a grid that is even in the logarithms of
both parameters. The products are almost zero at the edges of the grid, so the sum approaches the integral quickly.
Halving the space between points, or widening the grid, must change no result by more than 1e-14 of its value. SciPy's
negative binomial distribution and two-dimensional integration must agree to 1e-7. The file holds the posterior mean of
each parameter, then the mean of its square.

## Fish per trip

The [CatchRates sample](../../../samples/CatchRates/README.md) fits [24 fictional anglers](../../../samples/CatchRates/Catches.csv).
The ages, trips and counts are original work under the repository's MIT license. They are not the data of the
[hunter counts](#hunter-counts), which cover case C45. This section checks three laws for the counts against each other,
and a fit without priors.

The script reads the sample's data file and measures age in years from its mean. Each coefficient has a normal prior with
mean 0 and variance 1000. The precision of the effects, and the precision of the gamma multipliers, have a gamma prior
with shape and rate 0.001. For each law the script integrates over the coefficients around their most likely values, and
over the logarithm of the precision or standard deviation on an even grid. It averages each Poisson probability over the
normal effect on a second grid. It writes the file only if these checks pass:

- A finer and wider grid must change each result by at most 1e-6 of its size. For the held-out score the limit is 1e-3.
- SciPy's adaptive integral of its own densities must agree with mpmath to 1e-8 for each probability with a normal effect.
- The search for the maximum likelihood must reach the same point from two starts.

The file gives the mean and standard deviation of each quantity in `betaInYears`, `sd`, `precision` and `knownRate`.
`known` stands for angler 19, and `new` for a new angler of the same age. `None` is the probability of no fish in ten
trips and `Many` of 20 or more. `elpd` is the exact leave-one-out score. The posterior mean of a new angler's rate is
[infinite](#integrate-the-posterior), so the file gives the probability that the rate is at most 0.5.

We chose the limits below before the first comparison, except for the 15%. We set that after we had seen the output of
the sample. It is about 4.5 standard errors at the same effective size.

| Comparison | Limit |
| --- | --- |
| Log density, against the formula in years | 1e-10 |
| Averaged log probabilities, against mpmath | 1e-9 |
| 14 posterior averages, seed 20261229, four chains of 10,000 draws | Total chance of a false alarm 0.001, in Monte Carlo standard errors |
| Means and probabilities that the sample prints | 4.5 standard errors at an effective size of 1,000, plus rounding |
| Standard deviations that the sample prints | 15% |
| Leave-one-out scores of the two mixtures | 0.3 |

The slow test also puts an angler with effect zero in place of a new angler. Both of those comparisons must fail.

## Best-fit estimates

Both datasets are invented. The priors of the models play no part.

- **Recall.** On days 0, 1, 3, 7 and 14, some of 60 people recall a fact: 51, 44, 35, 22 and 12 of them. The probability
  on day d is s × exp(−r d), with a start s between 0 and 1 and a rate r above 0.
- **Orders.** A workshop finishes 0, 0, 1, 0, 2, 0, 3, 0, 1 and 0 orders on ten days. Nobody works on a share of the days,
  and the count is then zero. On other days it has a Poisson distribution.

The script solves the two equations in which both slopes of the log likelihood are zero, with mpmath at 40 digits. The
standard errors come from the second derivatives at that point. As a check, it also tries a grid of 9,751 points, then
searches from the best of them with SciPy. It stops if that search ends more than 1e-6 from the solution.

## Distributions

The script evaluates the textbook formulas. They are differences of log gamma values. For large inputs those values are
far larger than their difference, so ordinary arithmetic loses most of its digits. 700 digits leave enough for every case
here. Each input is the exact value of its `double`.

The script also compares the moderate cases with [SciPy](https://docs.scipy.org/doc/scipy/reference/stats.html), and
stops if the two disagree. This checks that the script has the right formula.

### Cases

| List | Checks | Cases |
| --- | --- | --- |
| `logGamma` | Value and derivative | Arguments from 1e-300 to 1e300 |
| `beta` | Density of the log odds, and derivatives for both shapes and the log odds | Shapes from 1e-300 to 1e300, and log odds from -1000 to 1000 |
| `betaBinomial` | Log probability, and derivatives for both shapes | No successes, all successes, shapes from 1e-305 to 1e305, up to 2,147,483,647 trials, and both sides of each change of formula |
| `betaShapes` | A beta shape `k p` from the log odds of `p` and the concentration `k`, and its derivatives for both, times a weight | Log odds from -3000 to 1000, with both sides of ±700, and concentrations from 1e-300 to 1e308 |
| `dirichletMultinomial` | Joint log probability and derivatives for all shapes | Two to eight categories, empty cells, rows with no trials, shapes from 1e-300 to 1e300 and up to 2,147,483,647 trials |
| `binomialProbability` | Log probability, and the derivative for the probability | No successes, all successes, probabilities from 1e-300 to 1 - 2⁻⁵³, and up to 2,147,483,647 trials |
| `binomialLogit` | Log probability, and the derivative for the log odds | The same counts, and log odds from -700 to 1000 |
| `poissonRate` | Log probability, and the derivative for the rate | No events, rates from 1e-300 to 1e300, and up to 2,147,483,647 events |
| `poissonLog` | Log probability, and the derivative for the logarithm of the rate | The same kind of counts, and logarithms from -1000 to 700 |
| `poissonRanges` | Log of a sum of Poisson probabilities and its derivative | Both limits included, rates far above and below the range, and logarithms down to -1000 |
| `logNormal` | Density of the logarithm, and derivatives for the log mean, the log standard deviation and the logarithm | Values up to exp(705) and down to exp(-705) |
| `halfNormalData` | Density of an observed value, and the derivative for the scale | Values of 0, of the smallest and the largest `double`, and up to 30 scales |
| `logNormalData` | Density of an observed value, and derivatives for the log mean and the log standard deviation | Values from the smallest to the largest `double` |
| `betaData` | Density of an observed value, and derivatives for both shapes | Values from the smallest `double` to 1 - 2⁻⁵³, and shapes from 1e-300 to 6e90, some with a mean that is exactly the value |
| `gammaPrior`, `gammaData` | Log density and derivatives for shape, rate and any free coordinate | Shape one, the smallest positive value and values close to the mean at large shapes |
| `gammaScalePrior`, `gammaScaleData` | The same, with a scale in place of the rate | As above, with scales from 1e-308 to the largest `double` and values one rounding error from the mean |
| `inverseGammaPrior`, `inverseGammaData` | Log density and derivatives for shape, scale and any free coordinate | Values from the smallest to the largest `double`, shapes from 1e-300 to 1e300, and values close to the mean at large shapes |
| `studentPrior`, `studentData` | Log density and derivatives for degrees of freedom, location, scale and any free coordinate | Values at the center and in both tails, with degrees of freedom from 1e-10 to 1e15 |
| `halfStudentPrior`, `halfStudentData` | As for Student t, with a fixed center and the change of variables for a prior | Zero, log coordinates of ±1000 and the half-Cauchy case |
| `negativeBinomial`, `negativeBinomialLog` | Log probability and derivatives for the mean or log mean and the precision | Zero events, the largest count, precisions near the Poisson limit and log means of ±1000 |
| `repeatedCounts` | Log probability and derivatives for the log mean and the precision, by the method that looks up what depends only on the count | Counts from 0 to 65,536, precisions from 2e-8 to 9e7 and log means of ±300 |
| `negativeBinomialRanges` | Log of a sum of negative binomial probabilities, and its derivatives | Both limits included, ranges that start at zero, means from 1e-300 to 1e300, precisions from 1e-100 to 1e100 and log means of ±1000 |

The beta and log-normal densities include the change of variables from the value to its coordinate. For observed values
it is the change back, from the coordinate to the value. The JSON holds the log of that term as `jacobian`. The tests
check that each result would fail without it, wherever the term is not zero.

### Tolerances

The script sets each tolerance from the inputs. It does not use our results. Each one is `16 × ε` times a scale, where
`ε` is 2⁻⁵². The scale adds up the sizes of the terms that a good method cannot avoid. A plain difference of log gamma
values fails these bounds for large inputs.

Write `d(O, E)` for `O ln(O / E) - O + E`. It is never negative, and it is zero when `O` and `E` agree. The scales use
these symbols:

- For the beta, `x` is the probability, `y` is `1 - x`, `s` is `α + β` and `e` is `|β x - α y|`. The balance point is
  the log odds `ln(α / β)`, where `e` is zero. `t` is the size of `ln(α / β)` for log odds within 1 of that point, and
  zero elsewhere. `r` is `e + α y t`.
- For the beta-binomial, `k` is the successes, `m` is the failures, `n` is `k + m` and `N` is `α + β + n`. `E` is the
  count that would make the observed rate and the prior rate agree, such as `(α + k)(α + β) / N` for `α`.
- For the Dirichlet-multinomial, `K` is the number of categories, `A` the sum of the shapes and `L` the log probability.
  The derivative for shape `α` with count `k` is the gain `ψ(α + k) - ψ(α)` less the loss `ψ(A + n) - ψ(A)` for the
  whole row of `n` trials. Allow for rounding at each split. With no trials every tolerance is zero.
  No case has an empty cell whose shape and later shapes are all tiny, after a cell with counts. The splits then add
  terms near `1 / α` that cancel. With counts 2, 4 and 0 and shapes 1, 1e-200 and 1e-200, the last derivative is 0 and
  not -2.45. The error times `α` stays near one rounding error, so the derivative for `ln α` is still accurate.
- For the derivatives, `q(z)` is `(1 + |ln min(z, 1)|) / (1 + z)`, the size of `ln z - ψ(z) - 1 / z`. The reciprocals in
  the digamma values can be huge and nearly equal, and `c` is the size of what is left of them. It is `β / (α (α + β))`,
  or `n / ((α + β) N)` without successes.
- For the binomial, `p` is the probability, `q` is `1 - p`, and `k`, `m` and `n` are as above. `C` is the log of the
  number of ways to choose `k` of `n`.
- For the Poisson, `k` is the events, `λ` is the rate and `F` is the log of the factorial of `k`.
- For the log-normal, `z` is `(ln x - μ) / σ`. For the half-normal, `s` is its scale and `z` is `x / s`.
- For a log-normal observed value, `v` is its logarithm. A `double` holds `v` with a relative error, and the terms with
  `v` allow for it. A beta observed value has no such term, because the density comes from the value itself.

| Result | Scale |
| --- | --- |
| Log gamma of `z` | `1 + (1 + z) \|ln z\|` |
| Its derivative | `1 + \|ln z\| + 1 / z` |
| Beta | `1 + \|ln α\| + \|ln β\| + \|ln s\| + e t + d(α, s x) + d(β, s y)` |
| Beta, derivative for `α` | `β / (α s) + q(α) + r / α + \|ln(s x / α)\|`, and the same for `β` with `y` |
| Beta, derivative for the log odds | `r` |
| Beta-binomial | `1`, plus `\|ln\|` of `α`, `β`, `α + β`, `α + k`, `β + m`, `N` and `n`, plus `d(O, E)` for `α`, `β`, `k` and `m` |
| Beta-binomial, derivative for `α` | `c + q(α) + \|k β - m α\| / (N α) + \|ln(E / α)\|`, and the same for `β` |
| Beta shape and its derivatives | The size of the result |
| Dirichlet-multinomial | `K (1 + \|L\| + ln(1 + n))` plus the sum of `\|ln α\|` over categories |
| Dirichlet-multinomial, derivative for `α` | `K (gain + loss)` |
| Binomial | `1 + C + k \|ln p\| + m \|ln q\|` |
| Binomial, derivatives | `k / p + m / q` for the probability, `k q + m p` for the log odds |
| Poisson | `1 + k \|ln λ\| + λ + F` |
| Poisson, derivatives | `k / λ + 1` for the rate, `k + λ` for its logarithm |
| Poisson range | Absolute log probability, plus the absolute derivative for a log rate when the lower limit is positive |
| Poisson range, derivatives | As for Poisson with the conditional mean in place of `k`. For a range from zero use the absolute derivative, which can be much smaller. |
| Log-normal | `1 + \|ln σ\| + z²` |
| Log-normal, derivatives | `\|z\| / σ` for `μ` and for the logarithm, `(1 + z²) / σ` for `σ` |
| Half-normal value | `1 + \|ln s\| + z²` |
| Half-normal value, derivative for `s` | `(1 + z²) / s` |
| Log-normal value | `1 + \|ln σ\| + z² + \|v\| + \|z v\| / σ` |
| Log-normal value, derivatives | `(\|z\| + \|v\| / σ) / σ` for `μ`, `(1 + z² + 2 \|z v\| / σ) / σ` for `σ` |
| Beta value | The beta scale with a `t` of zero, plus `\|ln x\| + \|ln y\|` |
| Beta value, derivatives | The beta scales with a `t` of zero |

The terms with `t` allow for the rounding of `ln(α / β)`. They matter only for large shapes close to the balance point.

The same factor of 16 × ε applies to these distributions:

- For gamma shape a, rate b and value x, set z = b x. The density scale includes `d(a, z)`, the log of the shape
  and, for data, the log of the value. For a prior near the mean, allow for rounding the log mean as above. The rate
  and log coordinate derivatives depend on the difference `a - z`. The shape derivative adds the error of replacing
  the digamma by a logarithm, bounded by 1/a. For a scale s, b is the exact reciprocal.
- For inverse gamma shape a, scale b and value x, set z = b / x. The scales are those of the gamma distribution, with one
  change. The density is flat at z = a, so for a prior near the mean the rounding of the log mean counts only through its
  square. `density` in the JSON is the log density of x itself, without the change of variables. The tests compare it
  within 10⁻¹², relative to its size.
- For Student t, let t be the distance from the center in units of scale, ν the degrees of freedom, and
  `p = t² / (ν + t²)`. The log density scale includes the logs of ν and the scale, `(ν + 1) ln(1 + t²/ν)` and any
  change of variables. For the derivative with respect to ν, use `1/(ν (1 + ν))` for the peak and
  `ln(1 + t²/ν) - p + p/ν` for the tail. The other derivatives use the sizes of their terms before subtraction.
- For negative binomial count k, mean μ and precision r, the log probability scale includes the size of the result.
  For positive counts it also includes 1 and the logs of r and k + 1. The log mean derivative scale is
  `(k + μ) r / (r + μ)`. Divide by μ for a mean. The precision derivative scale is
  `k / (r (k + r)) + d(r, (r + k) r / (r + μ)) / r`. Both terms tend to zero as r grows.
- A model with many rows and few different counts looks up the terms of the negative binomial that depend only on the
  count. This is faster and less accurate, because the terms are larger than their sum. Write `e` for `μ / r`, `p` for
  `e / (1 + e)` and `a` for `1 + |ln μ| + |ln r|`, which allows for the rounding of `ln μ - ln r`. The log probability
  scale is `a + k (1 + |ln μ|) + ln k! + (k + r) (ln(1 + k/r) + ln(1 + e) + p a)`. The log mean derivative scale is
  `(k + r e) / (1 + e) + (k + r) p a / (1 + e)`. The precision derivative scale is
  `ψ(r + k) - ψ(r) + ln(1 + e) + (k + r e) / (r (1 + e)) + p a (1 + (k + r) / (r (1 + e)))`.
- For a negative binomial range, sum the masses and their derivatives at 700 digits. Use the upper limit for k in the
  log probability scale and average the derivative scales over the counts conditional on the range. For a range from
  zero, use the absolute log probability and absolute derivatives so that losing a small tail fails the check.

### Extreme counts in a new group

The QuickStart check in [DistributionIntegrationTests](../DistributionIntegrationTests.cs) uses the same locked SciPy
version. Given the spread s, the sum of the average and the new group's deviation is normal with mean zero and variance
2.25 + s². Given success probability p, the chance of zero or ten successes in ten trials is (1 − p)¹⁰ + p¹⁰.
By symmetry, integrate over positive standard normal values and double the result. The following calculation gives
0.18785754 for the half-normal spread and 0.21097229 for the exponential spread. The omitted tails together have
probability below 3 × 10⁻²⁰. The simulation allows five binomial standard errors.

```python
from math import exp, pi, sqrt

from scipy.integrate import quad
from scipy.special import expit


def probability(s):
    def integrand(z):
        x = z * sqrt(2.25 + s * s)
        return (expit(x) ** 10 + expit(-x) ** 10) * exp(-z * z / 2) * sqrt(2 / pi)

    return quad(integrand, 0, 11)[0]


for density in [lambda s: sqrt(2 / pi) * exp(-s * s / 2), lambda s: exp(-s)]:
    print(quad(lambda s: probability(s) * density(s), 0, 45)[0])
```

## Sums of logarithms

`log_sum_exp.py` adds up the exponentials directly. mpmath has exponents of any size, so none of them
rounds to zero or overflows, and 60 digits are enough. The script stops if SciPy's `logsumexp` disagrees.

| List | Checks | Cases |
| --- | --- | --- |
| `vectors` | The logarithm of one total, and its derivatives | One term, equal terms, and terms from -1e6 to 1e6 |
| `pairs` | The same for two operands, element by element | Both orders, ties, and terms from -1e6 to 1e6 |
| `ties` | The same for two terms of 0 and up to 200,000 small ones | Each small term alone rounds away beside a 0 |
| `scales` | A factor times the logarithm of a total of two probabilities | The first share rounds to zero, and its derivative does not |
| `spreads` | The same for 3,000 to 10,000 terms | The test repeats the arithmetic that makes the terms. The JSON holds some of the derivatives |

Each tolerance is `16 × ε` times a scale, as above. `M` is the largest term, `R` is the result and `w` is the
derivative, which is the share of a term in the total. `d` is the distance of a term from `M`, and `D` is the average of
`d` with the shares as weights. An exponential carries the rounding of its own distance, which is where `d` and `D` come
from.

| Result | Scale |
| --- | --- |
| Logarithm of the total | `1 + \|M\| + \|R\| + D` |
| Derivative for a term | `w (1 + d + D)` |
| Factor `F` times the logarithm of the total `P` | `\|F\| (1 + \|R\|)` plus `\|F\|` times the larger `\|ln p\|` |
| Its derivative for a probability `p` | `\|F\| / P` times `1` plus the sizes of both `ln p` |

A share computed as the exponential of the term minus the result fails these bounds. At 1e6 the result alone has a
rounding error of about 1e-10.

## Normal probabilities

`normal_probability.py` computes the probability that a standard normal value is below x from the complementary error
function in mpmath. Each case holds this probability, the normal density at x, the logarithm of the probability and the
slope of that logarithm. The slope is the density divided by the probability. The values of x run from -1.5e154 to
1.5e154 and include both sides of each point where a result rounds to zero, to one or below the smallest normal
`double`. The script stops if SciPy's `ndtr` or `log_ndtr` disagrees.

Each tolerance is `16 × ε` times the size of the expected result, with no absolute floor. The one exception is a result
below the smallest normal `double`, which can differ by one step of the smallest `double`. For a count, the scale adds
up the sizes of the terms for successes and failures, because their slopes have opposite signs and can cancel.

The second part is a model with two parameters. There are 60 hits in 100 trials with a signal and 11 false alarms in 100
trials without one:

```text
d            ~ Normal(1, 1)
b            ~ Normal(0, 1)
hits         ~ Binomial(100, Φ(d / 2 − b))
false alarms ~ Binomial(100, Φ(−d / 2 − b))
```

The script adds up the density on a grid of equally spaced points at 25 digits. It stops if a grid with half the
spacing or a wider grid moves a result by more than 1e-14, or if SciPy's `dblquad` differs by more than 1e-7. All these
limits are relative. The posterior means are 1.46667 for `d` and 0.48270 for `b`, and the logarithm of the evidence is
-8.69349.

## Answers with no order

[`CategoricalTests`](../CategoricalTests.cs) reads `categorical.json`. The inputs are synthetic. Each row of `cases`
gives two predictors a and b, an answer position, its log probability and the derivatives with respect to a and b.
All three answers occur at every pair of predictors. The grid includes equal predictors, very unlikely answers and
answers whose probability rounds to one. The expected values use mpmath 1.4.1 at 420 decimal digits. This leaves more
than 40 digits after subtracting a probability near 1 from 1, even at a predictor of 800.

To reproduce a row with the locked environment in this directory, use the following calculation. Supply the inputs
as Python floats, so mpmath reads the same binary values as the test.

```python
from mpmath import mp

mp.dps = 420
a, b, k = 800.0, -800.0, 1
weights = [1, mp.exp(a), mp.exp(b)]
p = [w / sum(weights) for w in weights]
values = [mp.log(p[k]), (k == 1) - p[1], (k == 2) - p[2]]
print([mp.nstr(v, 40) for v in values])
```

The test allows a relative error of 1e-12 plus twice the smallest positive double. The absolute allowance covers the
rounding of subnormal results. The limits, draws and seed were fixed before the comparison.

For `means`, the three counts are 50, 30 and 20. The first answer is the reference. The two predictors have independent
normal priors with mean 0 and standard deviation 1.5. The following grid integrates the posterior with NumPy. The
weight at each point is the likelihood times the prior density, up to a common factor. Widening the grid and halving
the spacing changes each mean by less than 1e-12.

```python
import numpy as np


def integrate(limit, step):
    x = np.arange(-limit, limit + step, step)
    a, b = x[:, None], x[None, :]
    denominator = 1 + np.exp(a) + np.exp(b)
    log_mass = 30*a + 20*b - 100*np.log(denominator) - (a*a + b*b)/4.5
    mass = np.exp(log_mass - log_mass.max())
    return [float((mass * w / denominator).sum() / mass.sum()) for w in (1, np.exp(a), np.exp(b))]


means = integrate(8, 1/64)
assert np.max(np.abs(np.subtract(means, integrate(12, 1/128)))) < 1e-12
print(means)
```

## Ordered answers

`ordered_logistic.py` computes the probability of the lowest, of the highest and of a middle answer. It subtracts two
values of the logistic function in mpmath at 100 digits. The smallest probability is near 4e-30, so at least 40 digits
are left after the subtraction. The library multiplies three factors instead, so the two share no formula. Each
threshold minus the predictor runs from -40 to 40. The two thresholds of a middle answer are between 1e-12 and 800
apart, and 1e-6 is one of the distances. The script stops if a numerical derivative disagrees with a slope, or if SciPy
disagrees with a probability. It skips SciPy where the thresholds are less than 0.1 apart, because the subtraction then
loses digits.

The tolerance is `64 × ε` times the size of the expected result, with no absolute floor. Where an exact slope is zero,
the result must be zero. A `double` near 40 can be wrong by half of its spacing, which is `16 × ε`. The exponential
turns that into a relative error of the same size, and a middle answer has two such factors. The rest is room for other
roundings.

The second part, `model`, has the log density of one middle answer in a model with the priors `first ~ Normal(0, 1)` and
`gap ~ HalfNormal(1)`, and its slopes for the predictor, the first threshold and the logarithm of the gap. The smallest
gap is near 1e-16. Moving the first threshold moves both thresholds. If the gap is small, the slopes for these two are
large and opposite, so a program that adds them loses digits. The slopes are numerical derivatives at 100 digits. The
script stops if the slope for the first threshold is not minus the slope for the predictor, apart from the slope of the
prior. Each slope is a sum of terms that are at most about 1, so the tolerance here is `64 × ε` times the result or 1,
whichever is larger.

The third part, `posterior`, is a model of ten invented answers, of which the last five have x = 1:

```text
change ~ Normal(0, 1)
first  ~ Normal(-1, 1.5)
gap    ~ HalfNormal(2)
P(answer <= never)     = Logistic(first - change x)
P(answer <= sometimes) = Logistic(first + gap - change x)
```

The script adds up the density on a grid of equally spaced points, with the logarithm of the gap as the third variable.
It stops if a finer or a wider grid moves a result by more than 1e-11, or if SciPy's `cubature` over the gap itself
differs by more than 1e-8. All these limits are relative.

The fourth part, `yesOrNo`, has ten answers, no or yes, at x from 0 to 9. It holds the threshold and the slope with the
largest likelihood, and the probability of yes at each x. No prior takes part, so any program that fits a logistic
regression or a cumulative logit model by maximum likelihood should give the same probabilities. A logistic regression
reports the intercept, which is minus the threshold.

## Pareto smoothing

The script passes log likelihoods from a formula to `array_stats.psislw` in
[ArviZ Stats](https://github.com/arviz-devs/arviz-stats). This function negates them to obtain the log importance
ratios. It returns normalized log weights and the fitted shape. For 467, 213 and 1,037 draws, rounding down gives
tails of 64, 42 and 121 draws. These three cases distinguish the rule in
[Vehtari et al. (2024), Appendix H](https://jmlr.org/papers/volume25/19-556/19-556.pdf#page=52) from rounding up.

For 125 draws the script also computes a predictive percentile. Predictions repeat 0 through 6. The percentile at 2
is the sum of the weights for predictions 0, 1 and 2, including every tie. The .NET test reverses both arrays to check
that each prediction keeps its weight. It allows an absolute difference of 5e-11.

Run the check from this directory:

```shell
uv run --locked --group arviz pareto_smoothing.py --check
```

This compares the file with new results and writes nothing. It lists each difference and then fails. The structure of
the file, the versions and the values that identify a case must match exactly. For the other numbers it allows a
relative difference of 1e-13, because NumPy picks its code to suit the processor. For the same reason, writing the file
on another processor can change the last digits. After you move to newer packages, run the check and explain any value
that moved before you write the file.

## Stacking weights

The script makes pointwise scores from normal densities and passes them to `compare` in ArviZ Stats 1.4.0. The file holds
the order, the differences from the best model, their standard errors and the weights.

ArviZ stops its optimizer when a step changes the total score by less than 1e-6, so its weights are not exact. The script
therefore solves each case again with mpmath at 40 digits. It proves that solution from the slope of the score, which
must be one for each model with a weight and less than one for the others. The largest error in ArviZ is 3.5e-6. The
script stops if one is above 1e-5, and the .NET test allows 1e-5 from ArviZ. It also allows 1e-9 from the weights at 40
digits, and a relative difference of 1e-12 in the differences and standard errors.

To compare the file with new results, run `uv run --locked --group arviz stacking.py --check`.

## Published posteriors

The script names the posteriordb commit that it reads and the day it was read.

posteriordb uses the BSD 3-Clause License. Its [notice](../THIRD-PARTY-NOTICES.txt) covers the values here.
Its [licensing rules](https://github.com/stan-dev/posteriordb/blob/91027f9cdd13b7e76283fec3f2898f59d4b83ec4/README.md#licensing)
say that a dataset under another license names it in its own entry. The script stops if one does. The file holds only
the data that the models use.

| Dataset | Origin |
| --- | --- |
| `eight_schools` | Eight estimates and standard errors that [Rubin (1981)](https://doi.org/10.3102/10769986006004377) published. A [posteriordb script](https://github.com/stan-dev/posteriordb/blob/91027f9cdd13b7e76283fec3f2898f59d4b83ec4/posterior_database/data/data-raw/eight_schools/eight_schools.R) lists them. |
| `sblrc` | Simulated by a [posteriordb script](https://github.com/stan-dev/posteriordb/blob/91027f9cdd13b7e76283fec3f2898f59d4b83ec4/posterior_database/data/data-raw/sblr/sblr.R). |
| `kidiq` | A [subsample](https://github.com/stan-dev/rstanarm/blob/master/R/doc-datasets.R) of the National Longitudinal Survey of Youth. |
| `radon_mn` | Home radon measurements in Minnesota, from [survey files](https://github.com/stan-dev/posteriordb/tree/91027f9cdd13b7e76283fec3f2898f59d4b83ec4/posterior_database/data/data-raw/radon) that posteriordb holds. |
| `wells_data` | A [survey](https://github.com/stan-dev/rstanarm/blob/master/R/doc-datasets.R) of households in Bangladesh. |
| `nes_logit_data` | The [1992 American National Election Study](https://electionstudies.org/data-center/1992-time-series-study/). |
| `gp_pois_regr` | Simulated for Stan's [benchmarks](https://github.com/stan-dev/stat_comp_benchmarks/tree/master/benchmarks/gp_pois_regr): 11 inputs, with a continuous response for one model and a count for the other. |
| `low_dim_gauss_mix` | Simulated for Stan's [benchmarks](https://github.com/stan-dev/stat_comp_benchmarks/tree/master/benchmarks/low_dim_gauss_mix): 1,000 values from two normal distributions that lie well apart. |

For `kidiq`, `radon_mn`, `wells_data` and `nes_logit_data`, posteriordb cites Gelman and Hill, *Data Analysis Using
Regression and Multilevel/Hierarchical Models*.

## Gradients from Stan

The script evaluates Stan's own version of each published posterior at ten fixed points. It reads the Stan programs and
the data from the posteriordb commit above. [BridgeStan](https://roualdes.us/bridgestan/latest/) compiles each program
into a library that Python can call. The file records the versions of BridgeStan and Stan, the compiler and its options.

You need `make` and a C++ compiler, but not Microsoft's, which
[BridgeStan does not support](https://roualdes.us/bridgestan/latest/getting-started.html). The first run downloads the
source code of BridgeStan and Stan into `~/.bridgestan`. To use another copy, set the environment variable `BRIDGESTAN`
to its directory.

For each point, the file holds these values:

- **`positions`** are unconstrained coordinates in the order of `coordinates`. The first five are near the posterior,
  and the other five are random. Near the posterior, each parameter that the model samples and the reference summarizes
  lies within one posterior standard deviation of its reference mean. The references do not summarize `theta_trans` and
  `f_tilde`, which have standard normal priors, so the script draws those within 1 of zero. The parameters `theta` and
  `f` are calculated from them, and can lie far from their own means.
- **`logDensities`** and **`gradients`** include every constant in Stan's density and the change of variables for each
  bounded parameter.
- **`values`** are the parameters in the order of `parameters`. The tests use them to check that a coordinate means the
  same in both programs.

Run the check from this directory:

```shell
uv run --locked --group stan stan_gradients.py --check
```

This compares the file with new results and writes nothing. The versions of BridgeStan and Stan must match, and so must
the posteriordb commit, the seed and the number of points near the posterior. Every number must be finite. The numbers
can differ by 1e-9 of the largest one at the same point, or of 1 if that is larger, because another compiler or processor
can round differently.

The comparison has its own tests, which CI runs. They need neither a compiler nor a copy of Stan:

```shell
uv run --locked --group stan python -m unittest
```

## NIST posteriors

The script downloads the six [MCMC datasets](https://www.itl.nist.gov/div898/strd/mcmc/mcmc.html) of NIST, such as
[`mcmc01.dat`](https://www.itl.nist.gov/div898/strd/mcmc/mcmc01.dat). The JSON records the address of each file and the
day it was read, because the files have no version number. The files and the pages that describe them state no terms of
use. To read local copies, pass `--nist-directory PATH`.

Each dataset has 11 values from a normal distribution with unknown mean `mu` and standard deviation `sigma`. The prior
density is `1 / sigma`. NIST certifies the mean, the standard deviation and the 2.5%, 50% and 97.5% quantiles of the
posterior of each parameter. The script calculates all ten from the
[formulas of NIST](https://www.itl.nist.gov/div898/strd/mcmc/mcmc01_cmd.html) at 60 digits, and stops if a certified
value differs.

### Digits to require

The script sets the number of correct digits that a test requires. It uses the data and the exact posterior, and never
our results. It adds three errors:

- **`dataError`** is the distance from the certified value to the exact result for the data in `double`. It includes the
  rounding of the certified value.
- **`arithmeticError`** allows for draws of `mu` that are doubles. For the mean and the quantiles of `mu`, it is half the
  distance between two doubles of that size. Rounding also adds the variance of a uniform error to `mu`, and to each
  deviation from it. The other results allow for that.
- **`monteCarloError`** is 4.31 standard errors of an estimate from 10,000 independent draws. A correct sampler has a
  nominal chance of 0.001 to exceed it in any of the 60 comparisons. Each comparison gets an equal share, in two tails.

The test must have at least 10,000 effective draws for each result, so the last error does not depend on how well the
chains mixed. The digits have two decimals, because whole digits would allow up to ten times the error.

## Monte Carlo precision

`precision.py` generates the first two sets of four synthetic chains with NumPy seed 720. The first has 128 independent
draws per chain. The second has 129 draws, adding 0.65 times the previous draw to each new standard normal.
The file stores the inputs as integers to divide by 10,000. It records the versions of NumPy, SciPy and
[ArviZ Stats](https://python.arviz.org/projects/stats/en/stable/api/generated/arviz_stats.mcse.html).

Two more cases check the boundaries of the calculation.

- In two chains of 25 draws, each 10% tail has exactly five expected draws. Both tails have enough effective
  observations. Comparing the requested probability with the limits 0.1 and 0.9 avoids rounding the upper count
  below five. Moving one representable number farther into either tail must give `UnresolvedQuantile`.
- In twelve chains of 15 draws, the first six draws of each chain exceed 0.5. The split halves have seven draws
  each and the lag pairs stay positive. ArviZ Stats retains one more pair here than R posterior. The event ESS
  is 28.32776909. The separate bulk and tail diagnostics retain the R convention.

Each triple gives the estimate, effective sample size (ESS) and Monte Carlo standard error. For the probability
above 0.5, ArviZ uses the mean of the event indicators. The other rows use the 10th percentile, median, 90th
percentile and sample standard deviation. C# and F# allow 1e-12 absolute error for estimates and errors, and
1e-10 relative error for ESS. The latter accumulates rounding from lag products and sums in a different order.

The explicit [calibration test](../PrecisionCalibrationTests.cs) uses the 32 pairs of seeds from the
[replication experiment](#grouped-binomial-replication). For each cohort it checks the probability above zero,
the 2.5th, 50th and 97.5th percentiles and the standard deviation of the contrast. All 32 fits must contribute.
Compare the square root of the mean squared reported error with the sample standard deviation of the estimates.
With only 31 degrees of freedom for the spread and noisy tail estimates, allow a ratio from 0.5 to 2. This still
distinguishes a single fit from the average of 32, whose error is smaller by a factor of about 5.66.

The [study and change check](../StudyPrecisionCalibrationTests.cs) runs the same 32 disjoint pairs through the planned
Wald and Bayesian methods. It keeps the release schedule and all 12 reference checks. A two-sample jackknife over chains
estimates the error of the change. For each of the three probabilities above zero and six endpoints, the ratio of the
root mean square of the reported errors to the spread of individual runs must be between 0.5 and 2. A failed fit or
missing estimate prevents acceptance. Only the average over 32 repeats uses the spread divided by the square root of 32.

Run the additional check from the repository root.

```shell
dotnet test --project bayesian/test/Axiotypic.Statistics.Bayesian.Tests -c Release --explicit only \
  --filter-class "*StudyPrecisionCalibrationTests" --output Detailed
```

The [small product and enumerated jackknife](../StudyPrecisionTests.cs) use absolute tolerance 1e-12 for
interpolated endpoints and standard errors. Separate tests use both languages to exchange the settings, run
records and saved draws in new processes and reproduce the reported values bit for bit.

## Chain diagnostics from R

`chain_diagnostics.R` writes `chain_diagnostics.json`, which [`RankDiagnosticsTests`](../RankDiagnosticsTests.cs) and
[`ChainDiagnosticsTests`](../ChainDiagnosticsTests.cs) read:

- **Rank diagnostics** come from R's [posterior](https://mc-stan.org/posterior/) package. One case tests the cap
  that it puts on a sample size.
- **Diagnostics on the original scale** come from R's `var` and `acf`. The script ends the sum of autocorrelations as
  [`ChainDiagnostics`](../../../src/Axiotypic.Statistics.Bayesian/ChainDiagnostics.cs) does, because `posterior` uses
  another rule. These values check the arithmetic, but not the choice of rule.

The file holds the draws as well as the results, so a port to another language can check the same cases without R or C#.
Each case has these fields:

| Field | Meaning |
| --- | --- |
| `operation` | The calculation to check: `rankDiagnostics` or `originalScaleDiagnostics`. |
| `centering` | `none` for draws as they were made. `eachHalf` if the script has already subtracted the mean of each half of each chain. |
| `chains` | One array for each chain, with its draws in sampling order. |
| `rHat` and the effective sample sizes | The results from R. |
| `tolerances` | The largest absolute difference allowed for each result. |

**Every case holds whole chains, and the operation splits them.** Pass `chains` to the .NET methods as they are. A
function that expects split chains needs the two halves of each chain instead. The early half is the first ⌊n/2⌋ of the
n draws, and the late half is the last ⌊n/2⌋. An odd chain therefore leaves out its middle draw. The 65 draws of each
chain in `ties` test this. `splitAndCentered` also holds whole chains. They are the chains of `split` after the
centering, so do not center them again.

`rankDiagnostics` is `ChainDiagnostics.EvaluateRanks`. In `posterior`, the results are `rhat`, `ess_bulk` and `ess_tail`:

- **`bulkEffectiveSampleSize`** splits the chains, and then replaces each draw with a normal score. The score is the
  standard normal quantile of (r − 3/8) / (S + 1/4). Here S is the number of draws left after the split, and r is the
  rank among them. Tied draws share their average rank.
- **`rHat`** is the larger of two values. One is the R-hat of those scores. The other uses the distance of each draw
  from the median, and then splits and scores the distances in the same way.
- **`tailEffectiveSampleSize`** is the smaller of two sizes. One is for the indicator that a draw is at most the 5%
  quantile, and the other for the indicator that it is at least the 95% quantile. The indicators are split but not scored.
- **The median and the quantiles** use every draw, with the middle draw of an odd chain. The quantiles interpolate
  linearly between ordered draws, as R does by default.

`originalScaleDiagnostics` is `ChainDiagnostics.SplitRHat` for `rHat`, and `ChainDiagnostics.EffectiveSampleSize` for
`effectiveSampleSize`. It splits the chains and uses the draws without ranks.

Both operations use these formulas on the split values, which are draws, scores or indicators. Each half has m values,
and S is the number of values in all the halves.

1. W is the mean of the variances of the halves, with divisor m − 1. V is W(m − 1)/m plus the variance of the means of the
   halves, with divisor one less than the number of halves. R-hat is √(V/W).
2. C(t) is the mean over the halves of the autocovariance at lag t, with divisor m. The autocorrelation at lag t is
   1 − (W − C(t))/V, or exactly 1 at lag 0.
3. Add the autocorrelations in pairs of lags: 0 and 1, then 2 and 3, and so on. Stop at the first pair whose sum is not
   positive. `rankDiagnostics` also stops when the even lag of a pair is at least m − 5, whatever the sum of the pair.
4. Lower each sum before the stop to the smallest sum so far. τ is twice their total, minus 1.
5. Add the autocorrelation at the even lag of the pair at the stop, if it is positive. `rankDiagnostics` adds a negative
   one too if the sum of the pair is not negative. If `rankDiagnostics` stops at the first pair, τ is 2.
6. The effective sample size is S divided by the larger of τ and 1/log₁₀(S).

The [Regression guide](../../../../numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/README.md#check-the-values)
says how to install R and the locked packages. Its commands work in this directory too. To check the file, run:

```shell
Rscript chain_diagnostics.R --check
```

The draws, labels and tolerances must match exactly. The check allows a difference of 5e-14 for R-hat, 5e-13 for a
sample size on the original scale and 5e-12 for the others. These limits are at most a tenth of the recorded
tolerances. To lock newer packages, name `jsonlite`, `posterior` and `renv` in `renv::snapshot`.

## Priors set through probabilities

`probability_priors.py` writes `probability_priors.json` with mpmath at 50 digits. The stated quantiles, the counts and
the six-profile design are invented. The two priors at 55 and 75 °F are those in the
[plan for categorical models](../../../../docs/categorical-models-checks.md#c40c45-bayesian-reference-calculations).

- **Beta shapes for two quantiles** solve the two equations for the distribution function.
- **Beta shapes for three quantiles** are where both derivatives of the sum of squares are zero, for each of the two losses.
  The script stops if SciPy finds a smaller loss from any of 25 starting points.
- **Prior densities** of the coefficients come from the determinant of the profiles and the beta functions. The points
  include log odds in the hundreds.
- **The posterior mode** comes from Newton's method for a logistic regression that has the shapes of each prior as an extra
  row of fractional counts. The information is the negative Hessian there. The C# test finds the mode without that extra
  row. It maximizes the model's log density and takes differences of its gradient.
- **Posterior integrals** for the two temperatures are over the two probabilities, so they need no density for the
  coefficients. An error in the change of variables would make the C# integral over the coefficients differ. The script
  compares two step sizes and stops if they differ by more than 1e-12.

We set these tolerances before the first comparison:

| Check | Largest difference allowed |
| --- | --- |
| Shapes from two quantiles | 1e-10, relative |
| Shapes from three quantiles | 1e-6, relative |
| Loss at the minimum | 1e-9, relative, plus 1e-18 |
| Log density and gradient of the prior | 1e-10, plus 1e-8 times the size of the reference |
| Posterior mode | 1e-6 posterior standard deviations |
| Hessian entry (i, j) | 1e-6 times the square root of the product of diagonal entries i and j |
| Posterior integrals | 1e-7, relative |
| Averages of random draws | 5 standard errors, with a fixed seed |

## Binary links and inverse responses

[`FlightTests`](../FlightTests.cs) uses the logit, probit and complementary log-log links. The two quantities of
interest are the probability of a failure at 65 °F and LD25, the temperature at which the probability is 0.25.
[`BinaryLinkTests`](../../Axiotypic.Statistics.Bayesian.FSharp.Tests/BinaryLinkTests.fs) uses the same three links with
the two recruitment priors of C40. Seven and nine successes in twelve trials per group give independent Beta(11, 9)
and Beta(13, 4) posteriors.

### Flight data and case numbers

David Draper (1993), [Challenger USA Space Shuttle O-Ring](https://doi.org/10.24432/C5PW2T), UCI Machine Learning
Repository, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The file
[`o-ring-erosion-or-blowby.data`](o-ring-erosion-or-blowby.data) is the unmodified erosion or blowby series from the
August 1993 deposit, retrieved December 30, 2026. Its SHA-256 with LF line endings is
`7f38e97b501414fe1c08dfef29432065f0114ed997f5099ce28036086ef1c236`. The erosion-only series differs on launch 21.

Use one trial per flight. An event means that at least one primary field joint showed thermal distress. Sort by
temperature in degrees Fahrenheit, then by this event indicator and finally by launch order. All 23 temperature and
event pairs agree with the [author's companion example](https://www.stat.unm.edu/~fletcher/R-LOGLIN3.pdf#page=85).
There are seven events. Cases 13 and 14 both have events at 70 °F. Case 18 is launch 21, the event at 75 °F.
Keep the case numbers fixed when omitting a row.

### Independent values and tolerances

The [prior generator](probability_priors.py) also writes [`binary_links.json`](binary_links.json). It checks the source
checksum before reading the rows. Run it with the locked environment as above. The .NET tests read the committed files
offline.

- [`CloglogTests`](../CloglogTests.cs) compares values and slopes with mpmath at 500 digits, using numerical
  differentiation. Allow 2e-13 times the magnitude, or one step for a subnormal result. Rounding exp(x) can affect the
  outer exponential by about 750 times the relative error. For a difference of slopes use the sum of their magnitudes.
- C07 uses the [centered information](../../../../docs/categorical-models-checks.md#c07) for the likelihood alone.
  Allow 0.001 for the rounded intercept and 1e-6 for the slope and its standard error.
- C40 and C41 use independent Beta(1, 0.577) and Beta(0.577, 1) probabilities at 55 and 75 °F. Integrate over two
  uniforms by Gauss–Legendre quadrature. Transform each pair to probabilities, fit the line through their link values
  and weight by the product of Bernoulli probabilities. The sampled model instead uses the two predictors as coordinates
  and includes the Jacobian of each transformation. The priors stay fixed in all 23 refits.
- The first mean slope in each list uses all flights. The rest omit cases 1 through 23 in order. For all flights and
  for omission 18, also compute the mean probability at 65 °F and the 5%, 50% and 95% quantiles of slope and LD25.
  Going from 800 to 1200 nodes per dimension must change means by at most 1e-6, slope quantiles by 0.0005 and LD25
  quantiles by 0.02 °F. These are checks of grid resolution, not bounds on integration error.
- Use four chains and seed 1065. Allow six Monte Carlo standard errors plus the grid allowance for quantiles. Require
  no divergences or depth hits. The two longer fits need at least 2000 effective draws for means and 500 for quantiles
  with rank-normalized R-hat at most 1.01 for the means. The other deletions need 300 effective draws and R-hat at most
  1.025. The F# means need 500 effective draws.
- Compute LD25 on each paired draw. Read `QuantilePrecision` in the original chain order. A horizontal line makes the
  inverse response undefined and projection reports the offending chain, draw and element. For simulation with seed
  2065, condition on each probability p. The residual has variance p(1 − p) and its square has variance
  p(1 − p)(1 − 2p)². Allow six standard errors for the sums of residuals and squared residuals.

### Flight results

These are the quadrature estimates. The slope is per degree Fahrenheit on each link scale. The interval for LD25
runs from the 5th to the 95th percentile of the posterior.

| Link | Flights | Mean slope | Mean probability at 65 °F | Median LD25 (°F) | 90% interval (°F) |
| --- | --- | ---: | ---: | ---: | ---: |
| Logit | All | −0.20115 | 0.46254 | 69.80 | 65.14 to 76.27 |
| Logit | Omit 18 | −0.26385 | 0.43075 | 68.14 | 64.03 to 72.85 |
| Probit | All | −0.11882 | 0.47378 | 70.15 | 65.74 to 76.17 |
| Probit | Omit 18 | −0.15198 | 0.44016 | 68.44 | 64.60 to 72.86 |
| Complementary log-log | All | −0.14906 | 0.42448 | 69.40 | 64.70 to 76.47 |
| Complementary log-log | Omit 18 | −0.18047 | 0.36934 | 67.58 | 63.32 to 73.26 |

### Outstanding source comparisons

The C07 slope standard error from centered information is 0.10823652. The printed 0.1073 still needs reconciliation.
The C40 recruitment counts are invented. C42 checks inversion on the six synthetic profiles with the age by injury type
interaction from the prior checks. The original 300 trauma rows, their coding and the case-specific comparisons still
need verification and clearance. These tests do not qualify the book's trauma results.

## What one flight or one prior changes

`flight_sensitivity.py` calculates what the [LaunchRisk sample](../../../samples/LaunchRisk/README.md) estimates. It
covers the evidence for three links, the effect of each of the 23 flights and the effect of each part of the prior. The
flights, case numbers and links are those of the [section above](#flight-data-and-case-numbers). The script uses no random
numbers and takes less than a minute. The .NET tests read its results from
[`flight_sensitivity.json`](flight_sensitivity.json).

```shell
uv run --locked flight_sensitivity.py
```

### How the script integrates

The stated prior has independent Beta(1, 0.577) and Beta(0.577, 1) chances at 55 and 75 °F. The script adds up the
posterior over equal steps in the log odds of each chance, from −70 to 70. There the integrand is smooth and falls to zero
on both sides, so the error of the sum falls exponentially with the step. The script stops unless these agree:

- Steps of 0.2 and 0.25 for the evidence, slopes and divergences, within a relative 1e-10.
- The sums and a Gauss–Legendre rule on the unit square, within 2e-6. This rule uses other points and another change of
  variable. It converges more slowly, so its limit is wider.
- Steps of 0.4 and 0.6 for the prior checks, within 1e-6. Steps of 0.25 and 0.35 for the number of events, within 1e-10.

### What it calculates

Let f be the chance of what happened on one flight. Write "all" for the posterior of every flight and "rest" for the
posterior without that one. The ratio of the two densities is f / F, where F is the average of f over the rest. F is also
the ratio of the two evidences. The Kullback-Leibler divergences are

```text
all to rest = average of ln(f) over all − ln(F)
rest to all = ln(F) − average of ln(f) over the rest
```

The predicted divergence adds the Bernoulli divergence of the mean chances over the 23 temperatures. `unlikelyData` is
the chance that a new set of results from the prior has no more evidence than the real set, as in
[Box (1980)](https://doi.org/10.2307/2982063). Flights at one temperature are exchangeable, so the script sums over the
number of events at each of the 16 temperatures. A tie counts. `priorEvents` and `posteriorEvents` are the chances of 0
to 23 events.

| Link | Evidence | Ratio to logit | Without case 18 | Ratio | All to rest, case 18 | Rest to all | `unlikelyData` |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Logit | 4.33500e-6 | 1 | 5.99632e-5 | 1 | 0.31862 | 0.39126 | 0.56151 |
| Probit | 4.72615e-6 | 1.09023 | 7.03746e-5 | 1.17363 | 0.36762 | 0.48106 | 0.58010 |
| Complementary log-log | 6.12539e-6 | 1.41301 | 6.84800e-5 | 1.14203 | 0.22570 | 0.26171 | 0.60348 |

### Six profiles with exact answers

C42 needs trauma records that we are not cleared to use. `profiles` replaces them with 300 invented records, all at the
six profiles of the prior. With a logit link, each chance then keeps a beta posterior of its own. The means and both
divergences have exact formulas, which the script evaluates with mpmath at 40 digits.

### Tests and tolerances

- [`FlightIntegralTests`](../FlightIntegralTests.cs) compares the grid of the sample. Allow 1e-10 plus 1e-8 of the value.
- [`SplitTTests`](../SplitTTests.cs) compares weighted draws from a split t distribution
  ([Geweke, 1989](https://doi.org/10.2307/1913710)). A conjugate example has an exact total, mode and curvature. Other
  tests require a refusal for a saddle, a flat top, a ridge, unstable weights and a missed precision.
- [`OmissionTests`](../OmissionTests.cs) refits without each flight, compares the weights of leave-one-out scores and
  leaves out each part of the prior.
- [`ProfileOmissionTests`](../ProfileOmissionTests.cs) does the same for the six profiles.
- [`LinkEvidenceTests`](../LinkEvidenceTests.cs) compares `EstimateEvidence` and checks what it refuses.

Allow four standard errors for a single simulated result, as in the
[review of simulations](../../../../docs/categorical-models-checks.md). Allow five in a test with many comparisons. If the
errors are right, 100 comparisons all pass a limit of five with a chance above 0.9999. A wrong prior and a missing
Jacobian must each miss by more than ten.

### Outstanding comparisons for C41 to C44

- The book gives about 0.58 for Box's global check from simulation. The exact value for the logit is 0.5615. A simulation
  of 600 sets has a standard error of 0.02, so the two may agree, but we do not know how many sets the book used.
- We do not know the definition behind the book's local checks near 0.43 and 0.37, so no test compares them. The tests
  check the chance of each result from the other flights instead.
- The trauma diagnostics near 0.55, 0.51 and 0.30 for cases 52, 232 and 173 need the original records.

## Workflow batches

The [Workflow sample](../../../samples/Workflow/README.md) fits three models to 20 made-up batches of ten trials, with
two sets of labels. `batch_comparison.py` reads the same [batches](../../../samples/Workflow/Batches.csv) and calculates
what the fits should give. It uses no random numbers, and takes one to two minutes.

**Scores.** For each batch, the score is the log probability of its successes given all the other batches. Common and
separate rates have a formula, which the script evaluates with exact fractions. The varying rate needs an integral over
the mean p and over z, the log of the concentration minus 1. The script uses 110 Gauss-Legendre points for p and 180
midpoints for z from −9 to 9. The
[sample tests](../../Axiotypic.Statistics.Bayesian.Samples.Tests/ReferenceValues/README.md#independent-scores) give the
formulas, and calculate the same scores in C# with other grids. The two agree within 1e-10.

**Shares.** `shares` has the exact probabilities that the sample estimates by simulation, before and after the fit.
`spread` is the chance that new counts vary at least as much as the data. `gapAtLeast` and `gapAtMost` are the chances
of at least and at most the observed gap between the means of A and B, ignoring its sign. Both include ties.

At fixed rates the batches are independent. The script takes the characteristic function of the counts of one batch,
raises it to the number of batches, averages over the prior or the posterior, and inverts the result with a fast Fourier
transform. The variation depends only on the sum of the counts y and the sum of y (y − 1) / 2, so two dimensions are
enough.

**Grids.** The script then changes one choice at a time: more points for p, more midpoints for z, or wider limits for z
at the same spacing. `changes` records the largest change of a single result.

| Results | Largest change | The script stops above |
| --- | ---: | ---: |
| Scores | 4e-15 | 1e-11 |
| Shares | 4e-12 | 1e-6 |

A small change shows that these choices do not matter. It is not a proven bound on the error.

**Repeated fits.** [`WorkflowSimulationTests`](../WorkflowSimulationTests.cs) fits each model 200 times for each set of
labels. It checks that the averages agree with the file within five standard errors, and prints the standard deviation of
one run. It runs only on request, and takes about 75 seconds on four cores.

```shell
dotnet test --project bayesian/test/Axiotypic.Statistics.Bayesian.Tests/Axiotypic.Statistics.Bayesian.Tests.csproj -c Release --explicit on \
  --filter-class Axiotypic.Statistics.Bayesian.WorkflowSimulationTests --output Detailed --show-stdout All
```

## Batch studies

A planned study takes 20 batches of ten items from each of two processes and counts how many items pass. The analysis has
one pass rate for each process, with a Beta(2, 2) prior. It claims that process B is better if the posterior probability
of a higher rate is above 0.975. `batch_studies.py` calculates how often that happens.

In half of the cases every batch of a process has the same pass rate. In the others, each batch has a rate of its own
from a beta distribution whose two parameters add up to ten. The analysis does not know about this. Process A passes
half of its items on average, and process B passes the same share or 15 points more.

The claim depends only on the two totals. The script works out the probability of each total and the posterior
probability for each pair of totals, which is a finite sum because all the parameters are whole numbers. It then adds up
the probabilities of the pairs that lead to a claim.

| Gain | Batches of a process | Claims |
| --- | --- | ---: |
| None | The same rate | 2.6% |
| None | Rates that differ | 7.4% |
| 15 points | The same rate | 85.9% |
| 15 points | Rates that differ | 78.8% |

The script uses floating-point numbers for these sums. It first compares them with exact fractions for four batches,
and stops if a rate differs by more than 1e-12. It takes about half a minute.

## Grouped binomial replication

The [two synthetic studies](../../../../docs/statistical-replication.md#2-the-worked-study) have independent rows and
fixed trial counts. The coefficient priors are six independent standard normals. The target is the log odds for B
minus A at age 12, with age in years centered at 10. Change always means replication minus original.

### Recompute the reference

Run in this directory with base R and its stats package (4.6.2 for both, as in [renv.lock](renv.lock)). Retain the
printed session information with a regeneration. Both commands check the 12 published posterior values and report
the largest shifts across the two refinements. The first also compares all 48 numbers with the CSV to absolute
tolerance 1e-10. The second replaces the CSV at 17 significant digits only after the checks pass.

```shell
Rscript --vanilla replication.R --check
Rscript --vanilla replication.R
```

The initial CSV uses double-precision Newton iteration and radix-2 FFT integration, independently calculated from
the study counts. The generator uses R `glm` with treatment coding and recomputes the Fisher information at the final
iterate. It checks the result against two separate Newton fits centered at 12. The three Wald rows give estimate,
standard error and 95% limits. Add the two variances for the change. The .NET fits allow 1e-7 absolute error for
iteration and interval arithmetic.

The remaining rows give mean, probability above zero and the two 95% limits. Follow the
[numerical procedure](../../../../docs/statistical-replication.md#numerical-reference-procedure).
The main, coarse and wide grids use (N, H) of (1024, 12), (512, 12) and (1024, 15). Index zero comes first in FFT
order, then the positive indices and finally −N/2 through −1. With h = 4H/N use coordinates (ih, jh/2) and
accumulate the mass at i + j without wrapping. Correlate the B likelihood with the integrated A and C factors.
Convolve the replication weights with the reversed original weights for the change.

At each index add half the current weight and (previous − next)/24 to the mass strictly below it. Invert that CDF
by bisecting a monotone four-node cubic for 50 steps. The main results must round to the published nine digits.
Use the larger absolute shift from the two other grids for each target. Require shifts below 1e-10 for means,
0.0000071 for probabilities and 0.000054 for endpoints. These sensitivities are empirical.

### Other prior scales

`prior_scales.py` fits the original study with coefficient priors of standard deviation 0.5, 1, 2 and 4, for the
[sample with four priors](../../../samples/PriorScales/README.md). It uses NumPy and SciPy and takes about 15 seconds. It
also gives the mean for the prior at the powers 0.99 and 1.01, which `BayesianLogitResult.Sensitivity` must predict from
the draws. A normal density with standard deviation 1 raised to the power p is one with standard deviation 1/√p, up to a
constant.

The line of each group has an intercept a at age 10 and a slope b. The lines of B and C are that of A plus differences with
the same priors. On a grid of a and b, convolve the likelihood of C with the prior of a difference. Multiply by the prior
and the likelihood of A. Correlate the result with the likelihood of B to get the density of the difference (Δa, Δb), and
multiply by its prior. Add up the mass along Δa + 2Δb. The step is 0.03 for a and half of that for b, with a within ±15.
Invert the same corrected cumulative sum as above for the limits, with a monotone cubic.

The script stops if a step of 0.06 or a range of ±18 moves any value by more than 1e-4, or if a standard deviation of 1
does not give the values in `replication.csv` within 1e-4.

### Scores of rows that a fit did not see

`held_out_logit.py` gives the log probability of some rows of the original study, given all the other rows. It does this
for each row and for each group, and for a model with and without the product of age and group. Each coefficient has a
normal prior with a mean of 0 and a standard deviation of 1. It uses NumPy and SciPy and takes about 30 seconds.

The score of some rows is log p(all rows) − log p(the other rows). Given the line of A, the lines of B and C are
independent, so each of the two sums is one over the line of A. It multiplies the likelihood of A by that of B and of C,
each averaged over the prior of its difference from A. The step is 0.04, with the intercept and the slope of A within ±8
and those of B and C within ±16. The script stops if a step of 0.08 or a range of ±10 moves any score by more than 1e-6.

The totals are −15.155 for the rows and −17.365 for the groups without the product, and −17.401 and −20.238 with it. The
tests compare `BayesianLogitResult.Score` with these values. An estimate for a row that has no warning must be within
0.3. The estimates for whole groups have warnings, and a refit without the group must be within 0.15.

### Standard errors without empty rows

`rows_without_trials.py` uses the successes of the same study with one chance of success for all nine rows. The prior of
the chance is Beta(1, 1) for the reference and Beta(8, 2) for the candidate. The chance of some rows given the others is
a product of binomial coefficients and a ratio of beta functions. The script calculates it with mpmath at 40 digits.

The script never sees a row without trials. The test adds nine such rows between the others. Three belong to groups that
have trials, and six form three more groups. `standardErrorWithEmptyUnits` counts each empty unit with a score of 0, as
the R package loo does. The test fails if the library gives that value.

| Units | Value | Total | Standard error | If empty units counted |
| --- | --- | ---: | ---: | ---: |
| Rows | Reference | −19.952 | 2.411 | 5.375 |
| Rows | Candidate | −20.055 | 2.182 | 5.305 |
| Rows | Difference | −0.103 | 0.893 | 0.867 |
| Groups | Reference | −20.618 | 1.360 | 9.301 |
| Groups | Candidate | −20.685 | 1.931 | 9.410 |
| Groups | Difference | −0.067 | 1.470 | 1.315 |

The standard error of a score becomes much larger, because 0 is far from the other scores. That of a difference can also
become smaller, if the mean difference is near 0.

### Check sampling separately

The ordinary C# and F# tests read the CSV offline. Seeds 4101 and 9203 are replay checks. Their absolute smoke-test
limits are 0.10 for means, 0.03 for probabilities and 0.20 for endpoints. An unknown or reused parent stream
prevents sampling. The Wald result must agree exactly. The allocation test reports median managed bytes for one
original Wald fit and one serial NUTS fit with 10 warm-up steps and 16 draws. Compare the same Release build, runtime
and architecture before and after changing metadata.

Run the full acceptance test explicitly from the repository root.

```shell
dotnet test --project bayesian/test/Axiotypic.Statistics.Bayesian.Tests/Axiotypic.Statistics.Bayesian.Tests.csproj -c Release --explicit on \
  --filter-method Axiotypic.Statistics.Bayesian.ReplicationSimulationTests.FixedCohortsAgainstContinuousReferences
```

Keep the `replication-release.json` file in the test output directory with the release records. It includes all
32 pairs, their seeds, diagnostics, failures, the 12 scalar series and the aggregate decision. For pair r starting
at zero use 10000 + 2r and 10001 + 2r. Each fit starts four fresh chains with 1000 warm-up steps and 2000 retained
draws each. Use all 8000 × 8000 differences. Keep ties in the denominator and count only strictly positive values.
Interpolate adjacent order statistics at (N − 1)p. The continuous CDF correction does not apply to empirical draws.

Freeze these checks before sampling.

- Require distinct streams, finite estimates, no divergences or depth hits, energy BFMI of at least 0.3 per chain,
  rank-normalized R-hat at most 1.02 and bulk and tail effective sizes of at least 400 for all seven quantities.
  Require at least five draws on each side of the event in each fit. A failure leaves the comparison unresolved.
- Compute sample spread s over all 32 pairs and use s/√32 for the error of the mean. Require a positive error at
  most 0.012 for means, 0.006 for probabilities and 0.035 for endpoints. Retain failed runs in the report.
- Use a 5% family budget. Investigate an absolute discrepancy above the grid sensitivity plus a finite-draw allowance
  (0.01 for endpoints, zero otherwise) plus the 1 − 0.05/24 Student quantile with 31 degrees of freedom times the
  error of the mean. The independent calibration uses seeds 80000 through 80031, normal cohorts with (mean, SD)
  of (0.9, 0.8) and (1.02, 0.375), their analytic difference and a shifted lognormal tail check. These checks
  exercise a rare event and skewed quantiles. They cannot establish absence of bias in the fitted sampler.

Run the same pairs through the two methods of an [analysis plan](../../../Analysis-plans.md).

```shell
dotnet test --project bayesian/test/Axiotypic.Statistics.Bayesian.Tests/Axiotypic.Statistics.Bayesian.Tests.csproj -c Release --explicit on \
  --filter-method Axiotypic.Statistics.Bayesian.ReplicationSimulationTests.TheMethodsOfAnAnalysisPlanAgainstContinuousReferences
```

It saves and reloads each record and each set of draws before it compares the two studies. The plan has the limits of the
sampler above, so the methods and the checks accept the same fits. Each change must also agree with the calculation above
within 1e-12, and the Wald change with R within 1e-7.

The decision in `replication-plan-release.json` covers all of this. It is `Unresolved` if a pair has no change, and
`Investigate` if one differs. The report gives the reason with the seeds, also for a record that does not load. With the
same seed, both tests get the same draws. The second test says that the methods, the files and the comparison keep the
result. It is no further evidence about the sampler.

### Measured baseline

On Windows x64, R and stats 4.6.2 reproduced all 48 values within 1.04e-13. The main grid gave 0.879621553 for the
original probability above zero and 0.278744512 for the replication lower limit. The largest shifts across the two
refinements were 7.026e-6 for probabilities and 5.316e-5 for interval limits.

The Release run at [61315a85][replication-baseline] used .NET 11.0.1 on Windows x64. All 32 pairs completed and all
12 comparisons passed. Across the 64 fits there were no divergences or depth hits. The largest rank-normalized R-hat
was 1.0023. The smallest bulk and tail effective sample sizes were 2706 and 3384, and the lowest energy BFMI was
0.903. Each entry below gives the average over pairs with its Monte Carlo standard error in parentheses.

| Quantity | Mean | Probability above zero | Lower limit | Upper limit |
| --- | ---: | ---: | ---: | ---: |
| Original | 0.916721 (0.002103) | 0.879605 (0.000796) | −0.598795 (0.004654) | 2.491198 (0.005022) |
| Replication | 1.018548 (0.000813) | 0.996465 (0.000131) | 0.277383 (0.002447) | 1.787923 (0.002282) |
| Change | 0.101827 (0.002209) | 0.549670 (0.001072) | −1.639210 (0.003527) | 1.799691 (0.003723) |

The allocation test measured medians of 11,976 bytes for Wald and 90,528 bytes for serial NUTS. These measurements
describe one build. Keep the independent CSV and the prespecified limits above as the acceptance criteria.

[replication-baseline]: https://github.com/axiotypic/axiotypic-dotnet/commit/61315a85ab340f0defc0888b9deaf60cf240a6ad174dbcc0c3c8acabfd948c04
