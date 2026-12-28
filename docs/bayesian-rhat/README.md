# Should the R-hat warning limit change?

**Keep 1.01.** Of 256 fresh NUTS controls, 164 were accurate and 16 of those warned. At 1.02, six of the 16 warnings
would disappear. Five inaccurate controls would also newly pass, among 101 newly missed errors across the fresh
comparison. All six alternatives reduced warnings. None met the requirement of **zero additional missed errors**.

This [confirmation](Confirmation.md) uses the stricter tolerances. A fit misses if any quantity's mean differs by more
than **0.05 target SD**, its 95th percentile by more than **0.15 target SD**, or its probability above the target 97.5th
percentile by more than **1 percentage point**. Equality passes. A pass cannot establish that all chains visited the
right regions.

[Reproduce the results](Reproduce.md) or inspect the [fresh records](../../notes/performance/rhat-warnings/confirmation).
All 22,272 fresh fits completed with full references and applicable checks. The [first evaluation](Initial.md)
used wider tolerances and other fault sizes. We also [rescored those same 29,232 fits](tables/rescored) to
isolate the effect of the tighter cutoffs. Only the fresh cases enter the decision for
[#700](https://github.com/axiotypic/axiotypic-dotnet/issues/700). The [maintainer decision](https://github.com/axiotypic/axiotypic-dotnet/issues/949)
is separate. No sampler or API defaults change.

## Which options qualify?

We required fewer blocking warnings on accurate NUTS controls at 1,000 draws per chain and no additional inaccurate fit
passing anywhere in the fresh comparison. A new catch cannot cancel a loss. The baseline warned on 16 of 164 accurate
controls. No alternative added warnings on these controls. The three loss columns count material errors that 1.01
blocked and the alternative would let through.

| Option | Warnings left | Removed | Injected losses | 10-step losses | Control losses | Total losses |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 1.02 | 10 | 6 | 12 | 49 | 40 | 101 |
| 1.05 | 10 | 6 | 19 | 51 | 40 | 110 |
| 1.10 | 10 | 6 | 19 | 51 | 40 | 110 |
| Calibrated lookup | 11 | 5 | 1 | 45 | 36 | 82 |
| Advisory through 1.05 | 10 | 6 | 19 | 51 | 40 | 110 |
| Mean precision and 1.05 | 10 | 6 | 17 | 50 | 40 | 107 |

The paired decrease for 1.02 was 3.66 percentage points with a standard error of 1.47 points. For the lookup it was 3.05
points with a standard error of 1.35 points. Control losses include unchanged simulated chains, matched 500-step runs
and all control prefixes. At 1.02 the 40 losses comprised five primary controls, one later checkpoint and 34 matched
runs. Prefixes are dependent, so these totals count decisions and do not estimate population risk.

The [decision table](tables/confirmation/decision.csv) also records gains. Precision caught three previously missed
errors. Advisory would give only a note to 110 inaccurate fits, including 51 short runs. Under the [first
rule](Protocol.md) every option would also fail. For example, the lookup newly missed 45 of 742 errors in the short arm,
with an adjusted one-sided upper bound of 9.19% against the 1% requirement. See the [family
bounds](tables/confirmation/safety.csv) and [paired changes](tables/confirmation/policies.csv).

## 1. How does R-hat relate to ESS and error?

In the stationary normal grid, with 1,000 draws per chain and serial correlation 9/11, the theoretical mean ESS
increased from 201 to 1,608 as the chain count increased from 2 to 16. Median R-hat stayed near 1.008. The ESS
thresholds increase with chain count. R-hat cannot tell us the precision of a reported quantity on its own. The [scalar
and panel table](tables/rescored/cells.csv) separates theoretical mean ESS, measured mean ESS, bulk ESS and tail ESS.
The [original table](Initial.md#1-how-does-r-hat-relate-to-ess-and-error) explains the finite-length comparison.

## 2. How often does an accurate fit warn?

The fresh benefit comparison has 64 independent seeds per model, four chains, 500 warm-up steps and 1,000 retained draws
per chain. Every sampled coordinate and both rotated axes count. Actual `CheckSampling()` findings include both ESS
checks, divergences, depth and E-BFMI in addition to R-hat.

| Target | Accurate | Warned and accurate | R-hat alone and accurate | Material errors | Errors passing at 1.01 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Independent normals | 63 | 0 | 0 | 1 | 1 |
| Rotated normals | 33 | 11 | 6 | 31 | 17 |
| Centered funnel | 5 | 5 | 0 | 59 | 0 |
| Noncentered funnel | 63 | 0 | 0 | 1 | 1 |
| Total | 164 | 16 | 6 | 92 | 19 |

Every removable warning came from the rotated target. Across its 192 checkpoints, the narrow axis warned zero times and
missed once. The wide axis warned 24 times and missed 42 times. See the [coordinate
table](tables/confirmation/coordinates.csv). In the centered funnel 62 of 64 primary controls failed at least one of
N45a's separate lower-tail checks. None did in the noncentered funnel.

At 1,000 draws, 128 of 996 accurate stationary scalar controls warned, including 52 only on R-hat. Two of 153 accurate
stationary panels warned. Across all 12 normal panels of 1,000 independent quantities every fit warned, compared with
one of 12 at correlation 0.9. Twelve panels leave substantial uncertainty. The [original panel
comparison](Initial.md#2-how-often-does-an-accurate-fit-warn) includes the skewed, heavy-tailed and discrete cases,
independence projections and intervals. The tighter cutoffs change which fits count as accurate.

## 3. Which faults does only R-hat catch?

Each row uses 1,536 independently assigned cases. The simulated cases affect one chain or all four on the same
underlying random numbers as the unchanged controls. They have only the three quantity diagnostics. R-hat alone requires
all other applicable checks to pass across the whole fit. The last row uses the full NUTS check.

| Fault | Any warning | R-hat alone | Material errors | Errors caught only by R-hat | Errors passing at 1.01 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Shift by +0.5 SD | 768 | 18 | 1,536 | 18 | 768 |
| Stuck at +1 SD | 1,536 | 0 | 1,536 | 0 | 0 |
| Double spread | 752 | 0 | 1,536 | 0 | 784 |
| Drift from zero to +1 SD | 1,536 | 0 | 1,536 | 0 | 0 |
| Omit the upper peak | 782 | 0 | 1,536 | 0 | 754 |
| Omit the upper 10% | 3 | 3 | 1,243 | 1 | 1,242 |
| 10 warm-up steps | 707 | 155 | 742 | 51 | 240 |

A common shift, wrong spread or omitted peak escaped every time. Split chains could detect the common drift. At 1.02, 11
shift errors and one missed-tail error newly passed. None of the 9,216 unchanged simulated fits warned, although ten
missed tolerance. For NUTS, 10 steps gave 742 errors versus 556 on the same seeds with 500 steps. Their respective
counts of errors passing were 240 and 98. The [cell table](tables/confirmation/cells.csv) gives individual findings and
overlaps. These fault frequencies are experimental choices.

## 4. How wrong are fits near the limit?

The [rescored scalar bands](tables/rescored/bands.csv) pool all chain counts and retained lengths. The [short NUTS
bands](tables/confirmation/bands.csv) use the fit maximum at 1,000 draws. The entries count fits outside at least one
tolerance, using unrounded R-hat. The tables also give absolute errors by measure and per-quantity counts.

| R-hat | Stationary scalar | NUTS with 10 warm-up steps |
| --- | ---: | ---: |
| Below 1 | 45 / 386 | No fits |
| 1 through 1.01 | 461 / 4,140 | 268 / 901 |
| Above 1.01 through 1.05 | 464 / 1,165 | 211 / 354 |
| Above 1.05 | 45 / 69 | 263 / 281 |

There were 807 undefined R-hats when all four chains were stuck at +1 SD. Every such fit warned and missed. No check was
unavailable in the fresh sample. A low R-hat can coexist with substantial error if all chains miss the same region.

## 5. What does a warning cost?

Among the 16 accurate NUTS controls that warned at 1,000, 11 first passed at 2,000, including all six with only an R-hat
warning. Five centered funnels were still unresolved at 4,000. None reversed after passing, but two of the six isolated
warnings **first passed with a material error**. Among 128 accurate scalar controls that warned, 126 first passed at
2,000 and two at 4,000. Five missed tolerance at first pass. For R-hat alone, 50 of 52 passed at 2,000 and two at 4,000.
This cost 1,000 or 3,000 extra draws per chain. See [NUTS costs](tables/confirmation/cost.csv) and [scalar
costs](tables/rescored/cost.csv).

Run longer first for an isolated warning and compare estimates across chains and budgets. Investigate persistent
disagreement or poor energy exploration. These checkpoints do not justify an automatic stopping rule.

## Did ArviZ change the decisions?

No. With the [same 43,652 fresh arrays](tables/confirmation/arviz.csv), 5,039 finite R-hats and 22 finite tail ESS
estimates differed beyond tolerance. Finite bulk ESS estimates agreed. The 807 fits with every chain stuck at +1 SD had
undefined R-hat in both implementations. On these constant arrays .NET also returned undefined bulk and tail ESS. ArviZ
returned finite ESS, changing both individual findings on each array. All 807 still warned on R-hat. See the [comparison
conventions](Reproduce.md#arviz-comparison).

## What changed with the stricter tolerances?

On the **same** 256 original controls, accurate fits fell from 193 to 163. Warnings on those accurate fits fell from 27
to 15, while errors passing at 1.01 rose from two to 20. At 1.02 a further six errors passed. With the original fault
sizes and 0 or 50 warm-up steps, 1.02 newly missed 212 of 1,441 drift errors and 24 of 986 short-run errors under the
stricter cutoffs. The [rescored safety table](tables/rescored/safety.csv) shows why the recommendation holds under both
fault designs. The fresh comparison changed the seeds and faults as well, so its differences cannot be attributed solely
to the cutoffs.
