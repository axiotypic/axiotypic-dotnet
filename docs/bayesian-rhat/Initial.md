# First evaluation of R-hat 1.01

This report uses the original tolerances. See the [stricter confirmation](README.md) for the current recommendation,
fresh decision and a comparison using both sets of tolerances.

**Keep 1.01.** At 1.02, 11 of 27 warnings on accurate NUTS controls would disappear. But 117 of 1,155 material drift
errors would newly pass. Even the calibrated lookup would let 58 of those errors through. Every alternative cleared the
benefit requirement and failed the safety requirement. The [maintainer
decision](https://github.com/axiotypic/axiotypic-dotnet/issues/949) is separate. No sampling behavior changes here.

The [frozen plan](Protocol.md) specifies the targets, errors, budgets and independent comparisons for
[#700](https://github.com/axiotypic/axiotypic-dotnet/issues/700). We scored 29,232 fits and 209,108 quantities. All
planned fits completed with full references and all applicable checks. See the [ArviZ
comparison](Reproduce.md#arviz-comparison) for differences in conventions. Reused paths, coordinates, prefixes and
matched controls are not independent replications. [Reproduce the results](Reproduce.md) or inspect the [per-fit
records](../../notes/performance/rhat-warnings).

A **material error** is an absolute error above 0.10 population SD for the mean, 0.20 SD for the 95th percentile or
0.015 for the probability above the population 97.5th percentile. A fit is accurate here only if all declared quantities
meet all three tolerances. These cutoffs describe this comparison. An application can need much tighter precision. A
simulated fault can leave all three estimates in tolerance.

**R-hat alone** means every other applicable check passes across the fit. For simulations those checks are bulk and tail
ESS at least 100 per chain. For NUTS the actual `CheckSampling()` also requires no retained divergence or depth hit and
E-BFMI at least 0.3 in each chain. Equality passes. Undefined values warn. The [cell counts](tables/cells.csv) include
overlaps, accurate controls, reference errors and all supplementary chain counts, severities and warm-up budgets.

## 1. How does R-hat relate to ESS and error?

With about 100 effective draws per chain for the mean, median rank R-hat stayed close to 1.008. Increasing chain count
improved the estimates even though the fraction above 1.01 stayed appreciable. Each row uses 48 stationary normal paths
at correlation 9/11 and 1,000 draws per chain. The ESS columns give the finite-length theoretical value and the averages
of the three distinct estimates. Counts are fits out of 48.

| Chains | Theory | Mean ESS | Bulk ESS | Tail ESS | Median R-hat | Above 1.01 | Any warning | R-hat alone | Errors |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 2 | 201 | 199 | 199 | 410 | 1.008 | 14 | 32 | 6 | 9 |
| 4 | 402 | 405 | 406 | 843 | 1.007 | 12 | 25 | 4 | 3 |
| 8 | 804 | 807 | 808 | 1,668 | 1.008 | 15 | 27 | 4 | 0 |
| 16 | 1,608 | 1,629 | 1,630 | 3,442 | 1.009 | 12 | 22 | 4 | 0 |

For four chains, reducing the correlation to 0.6 raised the theoretical mean ESS to 1,002 and lowered median R-hat to
about 1.002. None of 48 fits warned. The [original guide simulation][guide] gives a much more precise estimate of the
combined warning rate there, 184 in 20,000. At correlation 0.8 the original count was 7,610 in 20,000. Both counts
include ESS warnings. In the new 48 at 0.8, 21 warned, 18 exceeded 1.01 and 10 warned only on R-hat. The diagnostic
thresholds overlap without being interchangeable.

## 2. How often does an accurate fit warn?

Across the scalar designs at 1,000 draws, 159 of 1,123 accurate fits warned, including 61 only on R-hat. Across the
stationary panels, 17 of 293 accurate fits warned, all only on R-hat. Stationarity alone does not guarantee an accurate
estimate, especially when every quantity must meet every tolerance.

The following counts include **all** stationary panels, 12 per cell, with four chains, 1,000 draws and latent serial
correlation 0.6. Each cell counts fits with any warning. All were R-hat alone. The last column applies the independence
formula to the measured per-quantity warning rate at width 1,000.

| Shape | Latent correlation | 1 quantity | 100 | 1,000 | Warnings per 12,000 quantities at width 1,000 | Projection |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Normal | 0 | 0 | 5 | 12 | 98 | 99.97% |
| Normal | 0.5 | 0 | 0 | 1 | 12 | 63.23% |
| Normal | 0.9 | 0 | 0 | 1 | 3 | 22.12% |
| Lognormal | 0 | 0 | 5 | 12 | 98 | 99.97% |
| Student t, 5 degrees of freedom | 0 | 0 | 6 | 11 | 58 | 99.21% |
| Ordered discrete | 0 | 0 | 3 | 12 | 75 | 99.81% |

Only 12 independent panels support each estimate. The approximate 95% Wilson intervals for 0, 1, 5 and 12 warnings are
0–24%, 1–35%, 19–68% and 76–100%. Correlated quantities can warn together, leaving very few independent opportunities to
observe rare findings. Even identical warning counts can hide very different errors. In the independent 1,000-quantity
panels, 25 of 12,000 normal quantities missed tolerance, compared with 957 lognormal quantities. The transformation
preserves ranks but changes the cost of missing extreme draws.

### NUTS controls

The primary comparison balances 64 seeds per target, each with four chains, 500 warm-up steps and 1,000 retained draws
per chain. All sampled coordinates and both rotated axes count.

| Target | Accurate | Any warning on accurate fits | R-hat alone on accurate fits | Errors | Errors passing all checks |
| --- | ---: | ---: | ---: | ---: | ---: |
| Independent normals | 64 | 0 | 0 | 0 | 0 |
| Rotated normals | 59 | 21 | 13 | 5 | 2 |
| Centered funnel | 6 | 6 | 0 | 58 | 0 |
| Noncentered funnel | 64 | 0 | 0 | 0 | 0 |
| Total | 193 | 27 | 13 | 63 | 2 |

The 27/193 rate is 14.0%. Every removable warning on an accurate control came from the rotated normal. On its narrow
axis none of 64 warned or missed. On the wide axis 23 warned and two missed. The [coordinate
table](tables/coordinates.csv) also covers all three budgets together. In the centered funnel, 61 of 64 failed the
separate N45a check below −3, 63 failed below −6, and every fit failed at least one. Neither lower-tail check failed on
the noncentered funnel. The six centered fits classified as accurate show why the definition matters.

## 3. Which faulty fits does only R-hat catch?

Each row uses one independently assigned case per seed, 1,536 per family. The first six rows are simulations. The last
uses full NUTS checks. The diagnostic columns overlap. **Unique errors** are material errors caught by R-hat alone.
**Escaped** counts material errors that passed every applicable check at 1.01.

| Family | R-hat | Bulk | Tail | Any | R-hat alone | Errors | Unique errors | Escaped |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Shift | 410 | 389 | 388 | 410 | 21 | 1,174 | 0 | 785 |
| Stuck | 1,536 | 1,227 | 820 | 1,536 | 309 | 1,151 | 18 | 0 |
| Spread | 748 | 0 | 421 | 748 | 327 | 1,443 | 245 | 788 |
| Drift | 1,008 | 765 | 756 | 1,008 | 243 | 1,155 | 117 | 275 |
| Missed mode | 396 | 396 | 0 | 396 | 0 | 1,381 | 0 | 985 |
| Missed tail | 1 | 0 | 0 | 1 | 1 | 792 | 0 | 792 |
| Short warm-up | 1,042 | 992 | 980 | 1,073 | 62 | 753 | 6 | 6 |

All 9,216 unchanged simulated counterparts passed and met tolerance. When one chain had the wrong spread, R-hat alone
caught 245 of 655 errors. When all chains had the wrong spread, all 788 fits missed and passed. All 771 shared
missed-mode cases escaped. A shared drift can still separate early from late half chains, which explains 116 of the 117
unique drift errors. A constant shared bias has no such signal.

Of the short runs, 441 had a retained divergence, 186 reached the depth limit and 419 had low or undefined E-BFMI. All
six unique errors were rotated normals, five with 50 steps and one with zero. The matched 500-step runs had 564
warnings, 399 errors and 18 errors that passed. Changing warm-up also changes the subsequent random draws and
adaptation. Do not attribute each paired difference to warm-up length alone.

## 4. How wrong are fits near the limit?

For the stationary scalar controls, average absolute errors rose with R-hat. These summaries pool all lengths and chain
counts. Each shorter prefix shares its path with longer ones. The mean and quantile errors are in target SDs and
probability error is in percentage points. All bands use unrounded values.

| Rank R-hat | Fits | Mean | 95th percentile | Probability | Material errors |
| --- | ---: | ---: | ---: | ---: | ---: |
| Below 1 | 386 | 0.018 | 0.035 | 0.25 | 8 (2.1%) |
| 1 through 1.01 | 4,140 | 0.022 | 0.035 | 0.24 | 97 (2.3%) |
| Above 1.01 through 1.05 | 1,165 | 0.048 | 0.072 | 0.49 | 167 (14.3%) |
| Above 1.05 | 69 | 0.072 | 0.116 | 0.81 | 23 (33.3%) |

For short warm-up the fit maximum gave 13 errors in 494 fits from 1 through 1.01, 136 in 370 above 1.01 through 1.05 and
604 in 672 above 1.05. None fell below 1. The injected faults show why these rates cannot calibrate a probability of
accuracy. Shared faults produced 1,061 errors in 1,101 fits below 1. Among primary stuck cases, 381 fits had infinite
R-hat and all missed. The [band table](tables/bands.csv) separates quantity and fit counts, including the 20
supplementary infinities. No R-hat was undefined or unavailable in .NET.

## 5. What does a warning cost?

Start with accurate fits that warned at 1,000 and examine the same retained paths at two later checkpoints. Extra draws
are per chain, averaged only over fits that passed later. Unresolved fits each spent 3,000 additional draws per chain
without clearing the warning.

| Fits | Warned | First pass at 2,000 | First pass at 4,000 | Unresolved | Mean extra draws to pass |
| --- | ---: | ---: | ---: | ---: | ---: |
| Stationary scalar, any warning | 159 | 155 | 4 | 0 | 1,050 |
| Stationary scalar, R-hat alone | 61 | 58 | 3 | 0 | 1,098 |
| NUTS, any warning | 27 | 21 | 0 | 6 | 1,000 |
| NUTS, R-hat alone | 13 | 13 | 0 | 0 | 1,000 |

All 13 isolated NUTS warnings cleared at 2,000. The six unresolved fits were centered funnels. No first pass missed
tolerance or reversed at the next observed budget. These [checkpoints](tables/cost.csv) do not establish a stopping
rule. A persistent warning with poor energy exploration warrants investigating the model.

## Which options qualify?

The benefit rule requires at least 20% fewer blocking warnings among the 193 accurate NUTS controls. The baseline is 27.
Every alternative removed warnings without adding any on these fits. The paired standard error of the absolute decrease
was 1.67 percentage points for 11 removals and 1.81 points for 13.

Safety requires an upper bound of at most 1% on the share of **all material errors in each family** that 1.01 blocked
and the alternative lets through. New catches cannot cancel losses. The last three columns give new misses and the
one-sided exact upper bound, adjusted across 42 comparisons. The denominator is in the column heading.

| Option | Warnings left | Relative decrease | Spread / 1,443 | Drift / 1,155 | Short warm-up / 753 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1.02 | 16 | 40.7% | 23 (2.87%) | 117 (13.10%) | 6 (2.35%) |
| 1.05 | 14 | 48.1% | 245 (20.16%) | 117 (13.10%) | 6 (2.35%) |
| 1.10 | 14 | 48.1% | 245 (20.16%) | 117 (13.10%) | 6 (2.35%) |
| Calibrated lookup | 16 | 40.7% | 0 (0.47%) | 58 (7.28%) | 5 (2.14%) |
| Advisory through 1.05 | 14 | 48.1% | 245 (20.16%) | 117 (13.10%) | 6 (2.35%) |
| Mean precision and 1.05 | 14 | 48.1% | 245 (20.16%) | 116 (13.00%) | 6 (2.35%) |

All six options had zero losses for shift, stuck, missed mode and missed tail. Their respective upper bounds were 0.57%,
0.58%, 0.49% and 0.85%. Each family exceeded the minimum of 670 errors needed even with zero losses. The [complete
safety table](tables/safety.csv) includes gains, losses and bounds. The [policy table](tables/policies.csv) covers other
groups and budgets. All evaluation cells were supported. The lookup uses only 24 calibration fits for the widest panels,
so its estimated 95th percentile is imprecise.

Advisory issued a note on at least one quantity in 53 of 256 NUTS controls, 772 of 9,216 injected cases and 605 of 1,536
short runs. Respectively 1, 362 and 6 material errors received only a note. Precision required mean Monte Carlo standard
error at most 5% of sample SD. On accurate scalar controls at 1,000 draws it removed 41 warnings and added 71. A mean
precision requirement cannot protect all tail estimates.

**Recommendation.** Retain 1.01 and keep the other diagnostics visible. For an isolated warning, compare longer runs and
the estimates that matter to the application. For persistent poor exploration, inspect the chains, change the
parameterization where appropriate and check sensitivity to starting points. Agreement can hide missing probability
mass. These four targets and assigned fault frequencies do not estimate the prevalence of such problems in users'
models.

[guide]: ../../bayesian/src/Axiotypic.Bayesian/README.md#how-often-good-chains-raise-a-warning
