# The sampler on Stan's own densities

These tests run our sampler on log densities and gradients that Stan calculates, and compare the draws with published
ones. Stan's compiler reads Stan's own program for each posterior, so no model here is a translation into C#. The
[development guide](../../../docs/development.md#tests-that-need-bridgestan) says how to run the tests. The [plan for
validation](../../../docs/numerical-validation.md#what-the-check-on-stans-densities-does) gives the rules and says what
the tests show and miss.

This page has a result or a reason for each of the 58 posteriors in posteriordb that have reference draws:

- 9 are in [PublishedPosteriorTests](../Axiotypic.Statistics.Bayesian.Tests/PublishedPosteriorTests.cs), which uses our
  own models. One of them, Eight Schools, is here too.
- 36 more were in the first comparison here. 35 passed and [one failed](#the-posterior-that-failed).
- 13 were [left out](#posteriors-left-out-before-the-comparison) before it.

## The first comparison

The list, the seed, the chain lengths, the depth limits and the rules were committed before this run. A trial with other
seeds had recorded only time and mixing, and did not read the reference draws.

- **Setting.** Seed 20270101, BridgeStan 2.9.0, Linux x64, four processors.
- **Size.** 37 posteriors with 178 parameters. Each parameter has a mean and a mean square, which makes 356 comparisons.
- **Limit.** Each difference may be at most 4.68 combined standard errors.
- **Mixing.** No fit had a divergence or reached its depth limit. The largest R-hat was 1.0005.
- **Time.** 53 minutes for all of them. 10 of those went on the posterior that failed.

The table has the 36 that passed. The largest difference is in combined standard errors. A fit needs at least 8,000
effective draws for every mean and mean square.

| Posterior | Comparisons | Largest difference | Least effective draws | Seconds |
| --- | ---: | ---: | ---: | ---: |
| `arK-arK` | 14 | 1.55 | 34,965 | 38.2 |
| `bball_drive_event_0-hmm_drive_0` | 16 | 1.85 | 54,856 | 241.7 |
| `bball_drive_event_1-hmm_drive_1` | 16 | 1.43 | 43,071 | 166.5 |
| `dogs-dogs` | 6 | 1.07 | 26,616 | 77.2 |
| `dogs-dogs_hierarchical` | 4 | 1.11 | 28,920 | 17.0 |
| `earnings-earn_height` | 6 | 0.57 | 18,552 | 39.7 |
| `earnings-log10earn_height` | 6 | 0.79 | 18,594 | 72.5 |
| `earnings-logearn_height` | 6 | 0.15 | 20,677 | 56.3 |
| `earnings-logearn_height_male` | 8 | 0.72 | 18,869 | 141.6 |
| `earnings-logearn_interaction` | 10 | 0.63 | 18,642 | 383.7 |
| `earnings-logearn_interaction_z` | 10 | 1.52 | 33,400 | 15.6 |
| `earnings-logearn_logheight_male` | 8 | 0.46 | 19,425 | 750.1 |
| `eight_schools-eight_schools_noncentered` | 20 | 1.43 | 57,653 | 0.7 |
| `garch-garch11` | 8 | 2.01 | 33,434 | 9.3 |
| `hmm_example-hmm_example` | 12 | 0.87 | 32,885 | 19.9 |
| `hudson_lynx_hare-lotka_volterra` | 16 | 1.96 | 18,179 | 182.6 |
| `kidiq-kidscore_interaction` | 10 | 1.41 | 14,785 | 68.8 |
| `kidiq-kidscore_momhs` | 6 | 1.35 | 26,909 | 3.3 |
| `kidiq-kidscore_momhsiq` | 8 | 2.23 | 26,783 | 20.4 |
| `kidiq_with_mom_work-kidscore_interaction_c` | 10 | 1.30 | 53,704 | 4.2 |
| `kidiq_with_mom_work-kidscore_interaction_c2` | 10 | 1.20 | 30,566 | 6.4 |
| `kidiq_with_mom_work-kidscore_interaction_z` | 10 | 1.49 | 51,701 | 8.2 |
| `kidiq_with_mom_work-kidscore_mom_work` | 10 | 0.65 | 23,569 | 6.5 |
| `kilpisjarvi_mod-kilpisjarvi` | 6 | 1.09 | 16,913 | 58.0 |
| `mesquite-logmesquite` | 16 | 1.93 | 25,660 | 4.2 |
| `mesquite-logmesquite_logva` | 10 | 1.32 | 25,428 | 4.1 |
| `mesquite-logmesquite_logvas` | 16 | 1.38 | 25,656 | 10.3 |
| `mesquite-logmesquite_logvash` | 14 | 2.30 | 26,885 | 5.6 |
| `mesquite-logmesquite_logvolume` | 6 | 1.28 | 34,825 | 0.4 |
| `mesquite-mesquite` | 16 | 2.21 | 38,112 | 8.8 |
| `nes2000-nes` | 20 | 1.50 | 34,616 | 85.3 |
| `Rate_1_data-Rate_1_model` | 2 | 0.78 | 19,437 | 0.1 |
| `Rate_2_data-Rate_2_model` | 4 | 1.38 | 42,565 | 0.1 |
| `Rate_3_data-Rate_3_model` | 2 | 0.11 | 20,336 | 0.1 |
| `Rate_5_data-Rate_5_model` | 2 | 0.76 | 18,713 | 0.1 |
| `wells_data-wells_dist` | 4 | 1.95 | 12,596 | 44.9 |

Across all 356 comparisons, 33% of the differences were above 1 and 3% were above 2. Independent normal errors would give
32% and 5%. Standard errors that were much too large would have hidden a fault, and would have made both shares smaller.

## The posterior that failed

`one_comp_mm_elim_abs-one_comp_mm_elim_abs` describes how a drug is absorbed and removed. It failed the rule for mixing,
because the mean square of `V_m` had 7,502 effective draws and the rule asks for 8,000. All eight of its averages agreed
with the reference, and the largest difference was 2.43.

The likely cause is a long tail. In the 10,000 reference draws, the median of `K_m` is 0.98 and the largest value is 296.
`V_m` rises with it, with a correlation of 0.95. The sampler moves slowly along such a tail, and a mean square depends most
on the largest draws.

The routine run leaves this posterior out. Longer chains or another seed might pass, but we would have chosen them after
we saw the result. Without it there are 36 posteriors, 174 parameters and 348 comparisons. The limit is still 4.68 to two
decimals.

## Posteriors left out before the comparison

Nine use a Stan program that another posterior here or in PublishedPosteriorTests already uses, with other data:

| Posterior | Same program as |
| --- | --- |
| `nes1972-nes`, `nes1976-nes`, `nes1980-nes`, `nes1984-nes`, `nes1988-nes`, `nes1992-nes`, `nes1996-nes` | `nes2000-nes`, which has the least data |
| `sblri-blr` | `sblrc-blr` |
| `radon_all-radon_pooled` | `radon_mn-radon_pooled` |

Four did not mix well enough in the trial, or would take too long. The trial used the default depth limit of 10 and 8,000
draws, and did not read their reference draws.

| Posterior | Reason |
| --- | --- |
| `eight_schools-eight_schools_centered` | With three seeds, 27, 6 and 21 of the 8,000 draws diverged. This form of the model is known for it. The tests use the other form |
| `arma-arma11` | Some chains start where `theta` is above 1 in size and stay there, far from the posterior. With a target acceptance of 0.99 this happened to 17 of our 40 chains, and to 73 of 200 chains of Stan's own sampler. At 0.8 it was 4 of 40 and 20 of 200 |
| `diamonds-diamonds` | 96% of draws reached the depth limit. At a limit of 12, 4 of 1,200 still did. A full fit would take about 50 minutes |
| `mcycle_gp-accel_gp` | 92% of draws reached the depth limit. At a limit of 12, 1 of 1,200 still did. A full fit would take about 50 minutes |

So the list favors posteriors that the sampler explores well. It says nothing about the four above.
