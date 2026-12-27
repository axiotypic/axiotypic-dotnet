# Diagonal Fisher mass adaptation

Run the paired experiment in one Release JIT process from the repository root.

```shell
dotnet run --file bayesian/benchmarks/NutsComparison/Run.cs -c Release -- --fisher
```

Without the flag the command runs the original [position-variance comparison](../../../docs/bayesian-nuts/Comparison.md).
The trial uses the same target graphs, posterior references, checks, counters and timing protocol. The estimator is
internal. There is no public setting for it.

## Decision rule

Fix the following design before collecting the paired results.

- Keep four chains, one worker, 500 warm-up transitions and the original starts and stopping rules. Both arms use the
  comparison's explicit acceptance target of 0.8. The library default of 0.9 remains unchanged.
  Warm the process with seed 26900 for each model and estimator. Use fresh seeds 26901 through 26904 for both methods.
  Alternate which method runs first. Each method gets a separate fit at each budget with identical starting streams.
- At the common budget of 1,000 draws per chain, report all failures. Compare minimum bulk and tail ESS per gradient
  and per second only where both fits pass. Each minimum is over the quantities for that model.
- To compare costs at a common accuracy threshold, use 250, 500, 1,000 and 2,000 retained draws per chain. Choose the
  smallest tested budget that passes the [accuracy checks](../../../docs/bayesian-nuts/Comparison.md#acceptance-rule)
  and passes at every larger tested budget for that seed, model and estimator. This guards against an isolated pass.
  Record a miss if no such budget exists. Compare calls and elapsed time for the chosen complete fits including
  initialization and warm-up. Keep misses in the counts. The budgets share prefixes and are not independent trials.
  This is a retrospective comparison at a common standard. The sampler always runs the specified budget.
- Consider a public option only if Fisher loses no previously passing case at either comparison, and reduces the
  median paired gradient cost at the common accuracy threshold by at least 10% on both the independent and rotated
  normals. Treat timing as supporting evidence. Four seeds per model can screen for a promising result but cannot
  establish an advantage across models.

## Estimator

For each selected unconstrained position, use its cached log-density gradient. The inverse mass in the kinetic
energy `pᵀ W p / 2` is the ratio of the sample standard deviations of position and gradient, coordinate by coordinate
([Fisher divergence, equation 6](https://arxiv.org/pdf/2603.18845)). For a scalar normal with variance v the
gradient is −(q − μ)/v, so any nonconstant sample yields v before regularization.

Both statistics use the same expanding windows. Reset both moments at each boundary. With n pairs use the usual
shrinkage toward 0.001 with weight 5/(n + 5) on that reference. If the gradient is constant, use the position
variance for that coordinate. A constant position gives zero before shrinkage. Use powers of two to scale the
running moments and restore the difference of exponents after taking square roots. Fail explicitly if a nonzero
estimate cannot be represented as a finite positive double. The step-size search, dual averaging, terminal buffer
and sampling transitions are shared with the position-variance driver.

## Results and recommendation

Keep the position-variance estimator as the default. This trial does **not** justify a public Fisher option.
Both methods passed 15 of 20 fits at the common budget. Fisher lost one previously passing rotated-normal seed
and gained another. Its median reductions in calls at the common accuracy threshold were 2.3% on independent
normals and 2.8% on the rotated normal. Both fall short of 10%.

The [per-fit results](Fisher/results.jsonl) include all 160 fits. All completed, and 50 failed at least one
statistical check. The two pass columns show position variance / Fisher out of four seeds each. All other measures
except pair counts are medians of **Fisher divided by position variance** on seeds where both passed.

- At 1,000 draws per chain, larger ESS rates are better. Bulk and tail rates use the lowest ESS across the checked
  quantities, divided by all gradient calls or by the median duration of three complete fits.
- At the common accuracy threshold, fewer gradient calls and less time are better. Compare the selected budgets,
  which can differ between estimators. A dash means there were no comparable fits.

| Model | Passes | Pairs | Bulk/call | Tail/call | Bulk/s | Tail/s | At threshold | Cost pairs | Calls | Time |
| --- | --- | ---: | ---: | ---: | ---: | ---: | --- | ---: | ---: | ---: |
| centered | 0 / 0 | 0 | — | — | — | — | 0 / 0 | 0 | — | — |
| noncentered | 4 / 4 | 4 | 1.057 | 1.094 | 1.016 | 0.961 | 4 / 4 | 4 | 0.966 | 0.609 |
| independent | 4 / 4 | 4 | 1.077 | 1.030 | 1.032 | 1.059 | 4 / 4 | 4 | 0.977 | 0.934 |
| rotated | 3 / 3 | 2 | 1.325 | 1.286 | 1.962 | 2.033 | 4 / 4 | 4 | 0.972 | 1.318 |
| radon_mn-radon_pooled | 4 / 4 | 4 | 1.059 | 1.097 | 1.114 | 1.171 | 4 / 4 | 4 | 0.966 | 1.109 |

At 1,000 draws per chain, each estimator missed ω < −6 in all 16,000 centered draws against a reference probability
of 2.28%. The Fisher fit with seed 26901 had no retained divergences or depth hits. The noncentered model passed
every check at every budget with both estimators.

For the rotated normal the two comparable fits at 1,000 draws suggest a gain. The two excluded seeds explain why
that comparison alone is misleading.

| Seed | Position variance | Fisher | Reason for the larger budget |
| ---: | ---: | ---: | --- |
| 26901 | 1,000 | 2,000 | Fisher tail ESS fell to 366 on the wide axis at 1,000 draws. |
| 26902 | 1,000 | 1,000 | Both passed from 1,000 draws. |
| 26903 | 2,000 | 1,000 | Position variance had R-hat about 1.013 on both coordinates and the wide axis at 1,000 draws. |
| 26904 | 1,000 | 1,000 | Both passed from 1,000 draws. |

The noncentered funnel, independent normals and pooled radon regression all passed at the smallest budget with both
methods. Smaller differences in the draws needed for comparable accuracy are unresolved. Times varied with machine
load and the small number of pairs. Use the evaluation counts for the decision.

Rebuild the table from the saved results with the following command. To summarize another run, redirect the
experiment's standard output to a new file and pass its path after the final `--`.

```shell
dotnet run --file bayesian/benchmarks/NutsComparison/Fisher/Summarize.cs -c Release --
```
