# Should NUTS keep a target acceptance of 0.9?

**Recommendation for [#703][issue] — keep 0.9.** At the default warm-up budget, raising the target from 0.8 to
0.9 eliminated retained divergences in 28 of 36 fits of the noncentered hierarchy. The regression and Gaussian
process already passed at 0.8. Moving from 0.9 to 0.95 cost another 17% and 34% respectively on those two models,
with no additional passes on diagnostics or accuracy. Use 0.8 for a tested model if it improves precision per
second. Try 0.95 for divergences, then check the whole fit again.

This is a proposal for maintainer review. It leaves sampling, diagnostic limits and saved settings unchanged.
The [original comparison](README.md) favored 0.9 on the grouped binomial and GrowthCurve examples. Here we vary
the data as well as the sampler seeds. We give more weight to avoiding unreliable fits than to saving gradients
on well-behaved models. We do not know how common each type of model is in practice.

## Results across datasets

Entries give **0.8 / 0.9 / 0.95**. Each row has 36 four-chain fits per target, six datasets times six matched seeds.
The two hierarchy rows use the same observations. Analyze warm-up budgets separately because they share seeds.

| Model | Warm-up | Fits with divergences | Diagnostic passes | Fits outside reference tolerance |
| --- | ---: | ---: | ---: | ---: |
| Regression | 500 | 0 / 0 / 0 | 36 / 36 / 36 | 0 / 0 / 0 |
| Centered hierarchy | 500 | 31 / 23 / 19 | 0 / 0 / 0 | 36 / 34 / 34 |
| Noncentered hierarchy | 500 | 28 / 0 / 1 | 8 / 36 / 35 | 0 / 0 / 0 |
| Saturation curve | 500 | 0 / 0 / 0 | 29 / 24 / 27 | 1 / 0 / 1 |
| Gaussian process | 500 | 0 / 0 / 0 | 36 / 36 / 36 | 0 / 0 / 0 |
| Regression | 1,000 | 0 / 0 / 0 | 36 / 36 / 36 | 0 / 0 / 0 |
| Centered hierarchy | 1,000 | 28 / 22 / 13 | 0 / 0 / 0 | 35 / 35 / 34 |
| Noncentered hierarchy | 1,000 | 27 / 3 / 0 | 9 / 33 / 36 | 0 / 0 / 0 |
| Saturation curve | 1,000 | 0 / 0 / 0 | 32 / 30 / 31 | 3 / 0 / 0 |
| Gaussian process | 1,000 | 0 / 0 / 0 | 36 / 36 / 36 | 0 / 0 / 0 |

**Parameterization mattered more than the target.** Every centered fit had a chain with low energy Bayesian fraction of
missing information (E-BFMI). Of 216 fits, 208 missed a tail tolerance, including 75 without a divergence. At 500
warm-up transitions, raising the target from 0.8 to 0.95 reduced mean absolute error in log spread from 0.192 to 0.131
posterior standard deviations. Noncentering at 0.9 reduced it to 0.017. All 216 noncentered fits met the reference
tolerances, even those with divergences. A check on one marginal cannot clear the rest of a fit.

**Higher acceptance can cost more with little benefit.** At 500 warm-up transitions the regression's mean
absolute slope error was 0.0163 / 0.0150 / 0.0156 posterior standard deviations. Its mean absolute tail errors
were 0.25 / 0.22 / 0.25 percentage points. Mean retained acceptance was 0.916 / 0.939 / 0.957. The setting
controls step-size adaptation. It does not specify the acceptance a run will achieve.

For regression at 500 warm-up transitions, 0.8 gave 42% more bulk ESS and 26% more tail ESS per gradient than
0.9 on the 36 passing pairs. The corresponding gains on the Gaussian process were 50% and 21%. Mean elapsed
times in milliseconds were 66 / 72 / 75 for regression and 576 / 652 / 874 for the process. Use the gradient
counts for comparisons because the machine was shared. Only eight noncentered pairs passed at both 0.8 and
0.9, so their efficiency alone would hide most of the failures at 0.8.

### Paired changes and uncertainty

At 500 warm-up transitions, each entry below gives the mean percentage change in total gradient evaluations
relative to **0.9**, the sample standard deviation (SD) of the six dataset means and the pooled SD across seeds
within a dataset. Both SDs are in percentage points. Failed fits count toward cost.

| Model | 0.8 change | Dataset SD | Seed SD | 0.95 change | Dataset SD | Seed SD |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Regression | −15.4% | 2.5 | 4.6 | +16.6% | 2.9 | 4.5 |
| Centered hierarchy | −25.9% | 9.3 | 18.6 | +34.4% | 15.4 | 44.7 |
| Noncentered hierarchy | −28.6% | 5.1 | 6.7 | +23.3% | 8.0 | 11.9 |
| Saturation curve | −18.6% | 2.1 | 4.9 | +7.9% | 2.4 | 7.9 |
| Gaussian process | −12.0% | 1.5 | 3.4 | +33.6% | 3.4 | 6.7 |

Take differences of pass indicators and ratios of costs within each matched seed. Average within datasets first.
For the noncentered hierarchy, going from 0.8 to 0.9 gained 77.8 percentage points in diagnostic passes. The
dataset SD was 22.8 points and the seed SD was 39.4. The standard error across independent dataset means is
22.8 / √6 = 9.3 points. Conditional on these datasets, the estimated standard error from sampler seeds alone is
39.4 / √36 = 6.6 points. The first estimate already includes finite-seed variation. Do not add the two.
Six datasets give limited evidence about rare failures. A zero observed SD does not rule them out.

### GrowthCurve

We repeated the original 33-coordinate GrowthCurve model on its single synthetic dataset with twelve new seeds
(7 through 18). Each row shows **0.8 / 0.9 / 0.95**. Only seed variation is available.

| Warm-up | Fits with divergences | Divergent transitions | Diagnostic passes | Mean gradients per fit |
| --- | ---: | ---: | ---: | ---: |
| 500 | 7 / 2 / 0 | 44 / 3 / 0 | 5 / 10 / 12 | 420,541 / 505,715 / 593,724 |
| 1,000 | 9 / 1 / 0 | 30 / 11 / 0 | 3 / 11 / 12 | 537,111 / 662,049 / 752,700 |

At 500 transitions, switching from 0.8 to 0.9 gained seven passes and lost two. Seeds 17 and 18 diverged
only at 0.9. Going from 0.9 to 0.95 added two passes at a mean paired cost increase of 18.2% (seed SD 15.7
percentage points). At 1,000 it added one pass for 14.2% more work (SD 11.1 points). This makes 0.95 worth
trying on this model. The absence of warnings on twelve seeds cannot establish posterior accuracy.

### What R-hat added

We applied the [default checks][checks] to retained unconstrained coordinates. A pass requires no divergence
or depth hit, E-BFMI of at least 0.3 in every chain, maximum rank-normalized split R-hat at most 1.01 and
minimum pooled bulk and tail effective sample sizes (ESS) of at least 400. No fit in the 1,080 reached the
depth limit. These checks exclude warm-up.

For [#700][rhat], hold the other checks fixed. R-hat alone flagged 34 of the 1,080 fits, all curves. All 34
met the reference tolerances. A limit of 1.02 would still flag one of these fits and 1.05 would flag none.
Four of the five curve fits outside a tail tolerance passed every diagnostic, with tail errors just beyond
1.5 percentage points. The fifth also had low ESS. Every centered fit already had an energy warning.
These results show the cost of extra warnings on these examples. They do not establish that the warnings were
false or that a looser limit is safe. Keep 1.01 pending the broader tests in #700.

## Independent accuracy checks

[Datasets.cs](Datasets.cs) generates synthetic observations with Philox seeds `703000 + 100 × family + dataset`.
Families run from 1 to 4 in the order below. Dataset IDs run from 1 through 6. Each reference concerns the
first unconstrained coordinate, specified before sampling.

| Family | Data and prior | Quantity and reference |
| --- | --- | --- |
| Regression | 25 centered predictors, unit observation noise, independent standard normal coefficients | Slope from normal conjugacy |
| Hierarchy | Eight groups with one noisy observation each, log spread normal with mean −1 and SD 1.5 | Log spread after integrating out the group effects, using observation variance 1 + spread² |
| Curve | 20 doses, response proportional to dose divided by dose plus half-saturation, noise SD 0.2 | Log half-saturation after integrating out a normal amplitude with mean 2 and SD 1 |
| Gaussian process | 12 sites, covariance 0.9 raised to the distance, noise SD 0.5 | First latent value from a scalar Kalman filter run backward through the data |

For the hierarchy and curve, integrate the resulting one-dimensional log-parameter density with 40,000 midpoint
cells on [−20, 20]. Interpolate within each quantile cell. Tests repeat with 96,000 cells on [−24, 24] and
check the same method against a normal distribution. The other two families have analytic Gaussian marginals.
GrowthCurve has a different likelihood and no comparable reference here.

Following the [earlier comparison][comparison], require the mean and second moment to lie within five estimated
Monte Carlo standard errors of their references. For each function, divide its sample SD by the square root
of its own raw split-chain ESS. Separately require the fraction below the reference 2.5th percentile and the
fraction above the 97.5th percentile each to lie between 1% and 4%, inclusive. These are fixed tolerances for
this experiment. Sampling noise can cause a miss. Check accuracy even for fits with warnings.

## Evidence from use

[The calibration report][calibration] records 88 divergences in 570 retained transitions on a Poisson fit at
0.9 despite passing aggregate rank checks. In the [follow-up experiment][replay], 0.95 reduced the number of
affected fits but increased depth hits and left a large tail error on a different fit. [The beta-binomial
timing report][timing] gives an example of expensive gradients. It did not vary the acceptance target.
These are project reports. No independent user comparisons were posted on [#703][issue] at the time of review.

**To share a case, comment on [#703][issue].** Reports of successful changes, persistent divergences, depth
limits and slow fits all help. Include the following details where possible.

- Library and .NET versions, model family and parameterization, plus a small public or synthetic reproducer.
- Seeds, starts, chain count, warm-up, retained draws, target, depth limit and any other tuning settings.
- Before and after the change, give divergences and depth hits separately for warm-up and sampling, R-hat,
  E-BFMI, bulk and tail ESS, elapsed time and any material change in estimates or tail probabilities.
- Say which adjustment helped or failed. Omit private data, identifiers and links to private systems.

## Reproduce the results

We ran the [sampler at 5f818a38][revision] on Windows x64 with .NET SDK 11.0.101 and default Release JIT settings.
Use [global.json](../../../global.json) and fresh output paths. Start in the repository root.

```shell
cd notes/performance/nuts-target-acceptance
dotnet run --file Compare.cs -c Release -- review datasets.csv growth.csv regenerated.csv
git diff --no-index --ignore-space-at-eol review.csv regenerated.csv
dotnet run --file Compare.cs -c Release -- trial trial.csv
dotnet run --file Compare.cs -c Release -- datasets repeat.csv
dotnet run --file Compare.cs -c Release -- growth repeat-growth.csv
dotnet run --file Compare.cs -c Release -- review repeat.csv repeat-growth.csv repeat-review.csv
```

The first command after changing directory regenerates [review.csv](review.csv) without sampling. The trial
runs the first dataset and seed for all five configurations. The full runs write [datasets.csv](datasets.csv)
and [growth.csv](growth.csv). The review requires every matched triple. Keep the original files separate.

[Replication.cs](Replication.cs) uses [the original sampling loop](Experiment.cs) at all three targets. For each
dataset ID i, the six sampling seeds begin at 7032001 + 6(i − 1). Each seed uses the same four Philox streams and
starting positions across targets and budgets. Each target order occurs once per six seeds. Each chain adapts for 500
or 1,000 transitions and retains 1,000. The final 50 warm-up transitions adjust only the step size. Depth is limited to
10 and the energy increase to 1,000. The driver primes each model before timing its four parallel chains. Total
gradients include initialization, step searches and warm-up. Elapsed time excludes model construction and diagnostic
calculations. Shared machine load makes timings noisy. Floating-point or sampler changes can alter the trajectories.

- The raw files use the [original columns](README.md#reproduce-the-comparison). Dataset rows add the dataset ID,
  reference moments and quantiles, moment standard errors and both observed tail fractions.
- [Review.cs](Review.cs) compares all fits with 0.9 using arithmetic means of paired changes. The cost and pass
  changes and their SDs are fractions. `meanAbsErrorSd` uses posterior SD units. `meanAbsTailError` averages
  absolute probability errors across both tails. `missedByChecks` counts reference misses with a diagnostic
  pass. `onlyRhatCaught` counts misses flagged only by R-hat.
- `passingPairs` requires both fits to pass diagnostics and any available accuracy checks. Bulk and tail
  efficiency are mean paired ratios of minimum ESS per total gradient for these pairs only. Blank cells
  indicate an unavailable reference, no eligible pair or no replication across datasets.

[issue]: https://github.com/axiotypic/axiotypic-dotnet/issues/703
[checks]: ../../../bayesian/src/Axiotypic.Bayesian/README.md#check-convergence-and-sampling-precision
[rhat]: https://github.com/axiotypic/axiotypic-dotnet/issues/700
[comparison]: ../../../docs/bayesian-nuts/Comparison.md
[calibration]: https://github.com/axiotypic/axiotypic-dotnet/issues/874
[replay]: https://github.com/axiotypic/axiotypic-dotnet/pull/883
[timing]: https://github.com/axiotypic/axiotypic-dotnet/issues/439
[revision]: https://github.com/axiotypic/axiotypic-dotnet/tree/5f818a38b9495b6319b4e9cdb29d84bdff36ee65cc44faac908e54c87c324793
