# Smooth and windowed Fisher mass updates

Run the [NUTS comparison](../../../docs/bayesian-nuts/Comparison.md) in one Release JIT process.

```shell
dotnet run --file bayesian/benchmarks/NutsComparison/Run.cs -c Release -- --schedules
```

The trial changes only the weighting of observations and when the sampler installs the resulting metric. All three arms
use [diagonal Fisher adaptation](Fisher.md), the same initial search and dual averaging. The public sampler still
estimates position variance in expanding windows. The original comparison and `--fisher` retain their previous modes.

Use `--schedules` for this six-seed trial. The [three-seed trial](Schedule.md) uses `--schedule`, a slower discount
of exp(−2/t) and a first refresh at the end of the first window. Compare each trial with its own windowed control.

## Weighting

Start with zero weight after the initial step-only buffer. Number eligible transitions t from one. Pair each selected
position with its cached log-density gradient, including repeats. The two discounted arms multiply all previous weights
by d = exp(−3/t) and give the new pair weight one. Thus older observations lose influence quickly at first and more
slowly later. This is one trial schedule, with the coefficient fixed before the comparison.

Track the total weight S and sum of squared weights Q. For each coordinate, keep separate means and centered
sums of squares for position and gradient. For either observation x the update is

```text
S = d × S + 1
Q = d² × Q + 1
delta = x − mean
mean = mean + delta / S
M2 = d × M2 + delta² × (S − 1) / S
```

The normalized weight of the newest observation is 1/S. The first observation sets the means and leaves
both sums of squares zero. Divide M2 by S − Q/S for the weighted sample variance. That divisor cancels in
the raw inverse mass, the ratio of position to gradient standard deviation. A constant gradient falls back
to the position variance. A constant position leaves only shrinkage. As in the windowed control, scale each
moment by a power of two. Carry the rounding error in the discounted mean to the next update.

Use n = S²/Q in the existing regularization `(n × estimate + 0.005) / (n + 5)`. This effective weight counts
the influence of the weights alone and makes no adjustment for autocorrelation. When all weights are one,
the divisor and the effective weight reduce to the usual sample divisor and count. The running state uses
constant storage per coordinate. Each refresh constructs a new diagonal and reuses the cached log density and
gradient at the current position. The sampler discards superseded metrics.

## Schedules and costs

With 500 warm-up transitions the first 75 tune only the step. Observe positions 76 through 450.

- **Windowed** installs at transitions 100, 150, 250 and 450. It discards both histories at each boundary.
- **Discounted** installs at the same boundaries but keeps the discounted histories throughout. This isolates
  the weighting change with the same number of metric refreshes.
- **Smooth** uses those same discounted histories and installs after the tenth eligible observation and on
  every eligible transition thereafter, from 85 through 450. This isolates the additional refreshes.

Every arm repeats the step search and resets dual averaging only at the four original boundaries. Between
boundaries the previous trajectory's mean acceptance updates the same dual average, even on a refresh.
The last 50 transitions adapt only the step. Freeze both step and metric before retaining draws. The initial
search and four restarts per chain give 20 searches per fit. The independent replay records the transition
indices and actual gradient calls inside the searches. A refresh is separate from a search. Four chains
make 16 refreshes for either boundary schedule and 1,464 for smooth adaptation.

A refresh evaluates nothing. When these results were recorded, each refresh evaluated the target once. The call counts
below are historical and include those 16 or 1,464 evaluations per fit. To compare a new run with them, subtract one
call for each refresh.

For fewer than 20 warm-up transitions there is no mass adaptation. From 20 through 149 the original shorter
buffers and single restart apply. Smooth updates still begin with the tenth eligible pair.

## Comparison and decision rule

Fix these choices before collecting results. Use all five models, four chains, one worker, 500 warm-up
transitions and 1,000 retained draws per chain. Keep the comparison's explicit target acceptance of 0.8,
the same initialization and the original [accuracy checks](../../../docs/bayesian-nuts/Comparison.md#acceptance-rule).
Prime each model and schedule with seed 27100. Pair fresh seeds 27101 through 27106, using each of the six
orders of the three schedules once per model. Time three complete fits, verify their draws and diagnostics
against a separate counted fit and include initialization and warm-up in the cost.

- Measure final metric variation by the sample standard deviation of log inverse mass across the 24 chains
  at each coordinate, then take the root mean square over coordinates. Include completed fits that fail
  statistical checks in this measure, work counts and warnings. Report failed fits by seed.
- Compare rates only on seeds where all three schedules pass. Use the minimum bulk and tail effective
  sample sizes across checked quantities per 1,000 gradient calls and per second. Take medians over those
  common seeds. Keep misses visible and show a dash if there are no common successes.
- Pursue smooth updates only if they preserve all windowed passes and improve both median effective sample sizes per
  evaluation by at least 10% with no higher metric variation on at least three models. Treat timing as supporting
  evidence on a shared machine. Six seeds can screen for a gain but cannot establish one across models.

## Results and recommendation

**Keep the windowed Fisher control for experiments and leave public sampling unchanged.** Smooth adaptation passed 24
of 30 fits, against 21 for Windowed and 22 for Discounted. Smooth preserved all windowed passes, but no model met the
10% gain in both effective sample sizes per gradient evaluation. All [90 fits](Schedules/results.jsonl) completed. The
file includes per-seed checks, warnings, times, frozen diagonals and search records.

### Work and final metrics

Failed seeds are the last digits of seeds 27101 through 27106. Spread measures variation in the log diagonal. Search,
warm and total are median gradient calls per fit. Warm includes searches and metric refreshes. Total also includes
initialization and retained sampling. Divergences and depth hits are counts over all six fits, shown as **warm-up /
retained**.

| Model | Schedule | Failed seeds | Spread | Search | Warm | Total | Divergences | Depth hits |
| --- | --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| centered | Windowed | 1, 2, 3, 4, 5, 6 | 1.317 | 47.5 | 62358 | 187704 | 336 / 34 | 24 / 27 |
| centered | Discounted | 1, 2, 3, 4, 5, 6 | 1.512 | 45.5 | 50818 | 174833 | 313 / 36 | 5 / 9 |
| centered | Smooth | 1, 2, 3, 4, 5, 6 | 1.479 | 45.5 | 37073 | 111680 | 273 / 30 | 0 / 1 |
| noncentered | Windowed | — | 0.000 | 40 | 12565.5 | 38405 | 119 / 0 | 0 / 0 |
| noncentered | Discounted | — | 0.000 | 40 | 12358 | 38091 | 118 / 0 | 0 / 0 |
| noncentered | Smooth | — | 0.000 | 40 | 14002.5 | 39856.5 | 113 / 0 | 0 / 0 |
| independent | Windowed | — | 0.000 | 47 | 13135 | 27493 | 101 / 0 | 0 / 0 |
| independent | Discounted | — | 0.000 | 50.5 | 12861.5 | 27046.5 | 111 / 0 | 0 / 0 |
| independent | Smooth | — | 0.000 | 48 | 14023.5 | 28886 | 109 / 0 | 0 / 0 |
| rotated | Windowed | 1, 2, 5 | 0.198 | 49.5 | 30615 | 89614.5 | 169 / 0 | 0 / 0 |
| rotated | Discounted | 3, 6 | 0.132 | 49.5 | 31707 | 87560 | 161 / 0 | 0 / 0 |
| rotated | Smooth | — | 0.173 | 49 | 32688 | 91912.5 | 164 / 0 | 0 / 0 |
| radon_mn-radon_pooled | Windowed | — | 0.032 | 60.5 | 10350.5 | 29758.5 | 119 / 0 | 0 / 0 |
| radon_mn-radon_pooled | Discounted | — | 0.033 | 61 | 10212 | 29309 | 115 / 0 | 0 / 0 |
| radon_mn-radon_pooled | Smooth | — | 0.032 | 60.5 | 13310 | 32617.5 | 122 / 0 | 0 / 0 |

- Each schedule made 600 searches across 30 fits, including 480 restarts. They cost 1,471, 1,476 and 1,456 evaluations
  for Windowed, Discounted and Smooth respectively. Smooth then required 1,448 additional metric evaluations per fit. Its
  warm-up cost also reflects changes in trajectory lengths.
- The rotated normal had the clearest difference. Discounting at boundaries reduced spread from 0.198 to 0.132 but lost
  two seeds that passed with windows. Smooth had intermediate spread and passed all six seeds. Across the other models
  there was little improvement in spread. The two near-zero rows per schedule reflect the diagonal normal geometry of
  the noncentered funnel and the independent normals.
- All 18 centered fits missed ω < −6 entirely. The fall in retained depth hits from 27 to one and the lower gradient
  cost with Smooth did not recover the missing tail.

### Effective samples

Only seed 27104 passed with all three schedules on the rotated normal. No centered fit passed. A dash marks an
unavailable comparison. Bulk and tail columns use the lowest effective sample size across the checked quantities, per
1,000 calls or per second.

| Model | Schedule | Seeds | Bulk/1k | Tail/1k | Bulk/s | Tail/s |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| centered | Windowed | 0 | — | — | — | — |
| centered | Discounted | 0 | — | — | — | — |
| centered | Smooth | 0 | — | — | — | — |
| noncentered | Windowed | 6 | 204.75 | 79.51 | 104830 | 39298 |
| noncentered | Discounted | 6 | 211.77 | 78.16 | 101137 | 38115 |
| noncentered | Smooth | 6 | 196.69 | 72.07 | 102924 | 37388 |
| independent | Windowed | 6 | 127.25 | 91.31 | 54790 | 37603 |
| independent | Discounted | 6 | 126.64 | 88.44 | 82064 | 62914 |
| independent | Smooth | 6 | 115.87 | 83.40 | 56809 | 37991 |
| rotated | Windowed | 1 | 6.12 | 5.24 | 3460 | 2963 |
| rotated | Discounted | 1 | 6.29 | 4.85 | 4741 | 3659 |
| rotated | Smooth | 1 | 5.56 | 5.62 | 3508 | 3547 |
| radon_mn-radon_pooled | Windowed | 6 | 90.42 | 87.38 | 1992 | 1923 |
| radon_mn-radon_pooled | Discounted | 6 | 87.94 | 90.60 | 1999 | 2118 |
| radon_mn-radon_pooled | Smooth | 6 | 84.13 | 81.56 | 1942 | 1892 |

On the noncentered funnel, independent normals and radon, every seed passed. Against Windowed, Smooth used 3.8%, 5.1%
and 9.6% more median total calls respectively. Both effective sample sizes per evaluation fell on all three. Discounted
avoided the extra refreshes and had slightly lower median total calls than Windowed on these models, but its effective
sample rates per evaluation were mixed. The time differences on the independent normals were much larger than the
differences per call. Treat them cautiously given the shared machine.

Rebuild both tables from the saved results. Pass another results file after the final `--` to summarize a new run.

```shell
dotnet run --file bayesian/benchmarks/NutsComparison/Schedules/Summarize.cs -c Release --
```
