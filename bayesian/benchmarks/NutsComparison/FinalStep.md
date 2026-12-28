# Freezing the last Adam step after NUTS warm-up

Run the [comparison](../../../docs/bayesian-nuts/Comparison.md) from the repository root in one Release JIT process.

```shell
dotnet run --file bayesian/benchmarks/NutsComparison/Run.cs -c Release -- --steps paths.jsonl
```

Standard output contains one JSON object per fit. Omit the optional new file name to skip saving the detailed
paths. Running without arguments runs the original comparison. Only the benchmark and tests can select Adam.
The separate [smoothed Adam trial](Adam.md) uses `--adam`. The trials differ in learning rate, final step,
seeds, short warm-up budget and settling rule. Compare each with its own dual averaging control.

## Update

Use the [Adam recurrence](https://arxiv.org/abs/1412.6980) with a decreasing learning rate for the log step as in
[Walnuts](https://github.com/flatironinstitute/walnuts/blob/main/include/walnuts/adam.hpp). At each search set
x to the natural log of the returned step and set m, v and t to zero. A supplied first step replaces the initial
search. Fix the following parameters for this trial. For each transition use its mean acceptance a over the
whole tree, including discarded subtrees.

1. Increment t. Set g = target − a. A persistent shortfall should decrease the step.
2. Set m = 0.9 m + 0.1 g and v = 0.999 v + 0.001 g².
3. Correct the initial bias with M = m / (1 − 0.9ᵗ) and V = v / (1 − 0.999ᵗ).
4. Subtract `(0.5 / sqrt(t)) × M / (sqrt(V) + 1e-8)` from x. Use exp(x) for the next step and freeze the last
   value for sampling. Dual averaging keeps its usual smoothed final step.

Both arms use position variance in the same expanding windows. The transition that changes the metric triggers
a new search instead of an optimizer update. Discard the old optimizer state, including the discount counter.
The trial leaves the public settings and update moves unchanged.

## Protocol and decision rule

Fix these choices before running the comparison.

- Use all five reference models, four chains, one worker and 1,000 retained draws per chain. Keep the comparison's
  explicit acceptance target of 0.8 in both arms. The library default remains 0.9. Prime each model and optimizer
  with seed 27000. Pair seeds 27001 through 27004 at 100 and 500 warm-up transitions, running Adam first on even
  seeds. Keep initialization, step search and all [accuracy checks](../../../docs/bayesian-nuts/Comparison.md#acceptance-rule).
- In the independent warm-up replay, log each step used, trajectory mean acceptance, next step and the estimate
  that would be frozen at that point. A missing estimate marks a restart. Count calls in a separate complete fit.
  Time three uninstrumented complete fits and verify their draws and diagnostics against the counted fit.
- Within each segment between searches, find the first update whose freeze estimate and **all** later estimates
  stay within a factor of 1.2 of the segment's final estimate. Require at least five such updates. Record a miss
  otherwise. This retrospective measure compares the steps available for sampling. It can reward a stable but
  poorly calibrated step, so also check retained acceptance and posterior accuracy.
- Focus on the last restart, leaving 10 or 50 updates. Report the number settling out of 16 chains and the median
  update, counting a miss as one beyond the budget. The per-chain results also retain the earlier segments.
  Measure between-seed variation by the sample standard deviation of the four seed means of log frozen step,
  each averaged over four chains. Report mean warm-up and retained acceptance and median total gradient calls
  across seeds, including completed fits that fail statistical checks. Keep failures visible by seed.
- Recommend further work only if Adam improves the median settling update on at least three models at **each**
  budget, loses no passing fit, stays within 0.05 of the target in mean retained acceptance on the noncentered
  funnel, normals and radon, and raises median calls by no more than 10% on any of those models. Four seeds
  are a screen. Timing on a shared host is supporting evidence only.

## Results and recommendation

**Keep dual averaging.** With 100 warm-up transitions, Adam settled earlier on all five models. After the
last restart, 56 of 80 chains settled with Adam and 18 with dual averaging. Both passed 15 of 20 fits.
With 500 transitions, 80 and 79 chains settled respectively, but Adam settled earlier only on the two normal
models. It passed 13 fits against 15 for dual averaging. The trial missed the decision rule.

All [80 fits](FinalStep/results.jsonl) completed. The rows include the 22 fits that failed at least one accuracy
check. The settled count is out of 16 chains. Update is the median after the last restart, with 11 or 51
assigned to a miss. SD measures variation in log step across seeds. Warm and retained are mean acceptance
probabilities. Pass seeds show the last digit of each passing seed. Calls are gradient evaluations, with
initialization included in the total. The file also gives the three elapsed times per fit, diagnostics,
individual accuracy failures and per-chain summaries for every segment.

| Model | Warm-up | Method | Settled | Update | SD | Warm | Retained | Pass seeds | Warm calls | All calls |
| --- | ---: | --- | ---: | ---: | ---: | ---: | ---: | --- | ---: | ---: |
| centered | 100 | Dual | 3 | 11 | 0.524 | 0.777 | 0.752 | — | 14282.5 | 110889.5 |
| centered | 100 | Adam | 10 | 5 | 0.368 | 0.780 | 0.778 | — | 7410 | 155527.5 |
| centered | 500 | Dual | 16 | 32 | 0.220 | 0.785 | 0.800 | — | 62101 | 177280 |
| centered | 500 | Adam | 16 | 39.5 | 0.217 | 0.794 | 0.626 | — | 40119.5 | 104274 |
| noncentered | 100 | Dual | 6 | 11 | 0.111 | 0.775 | 0.879 | 1, 2, 3, 4 | 2756 | 27910 |
| noncentered | 100 | Adam | 13 | 4 | 0.109 | 0.796 | 0.900 | 1, 2, 3, 4 | 2206 | 30009 |
| noncentered | 500 | Dual | 16 | 24 | 0.067 | 0.784 | 0.884 | 1, 2, 3, 4 | 13045.5 | 39340 |
| noncentered | 500 | Adam | 16 | 30 | 0.079 | 0.800 | 0.807 | 1, 2, 3, 4 | 10337 | 29844 |
| independent | 100 | Dual | 4 | 11 | 0.035 | 0.777 | 0.917 | 1, 2, 3, 4 | 6244.5 | 22075 |
| independent | 100 | Adam | 10 | 6 | 0.303 | 0.793 | 0.857 | 1, 2, 3, 4 | 3851 | 18011.5 |
| independent | 500 | Dual | 16 | 29 | 0.032 | 0.784 | 0.922 | 1, 2, 3, 4 | 13050 | 28497.5 |
| independent | 500 | Adam | 16 | 28 | 0.032 | 0.800 | 0.797 | 1, 2, 3, 4 | 8532 | 19213.5 |
| rotated | 100 | Dual | 3 | 11 | 0.143 | 0.777 | 0.930 | 1, 2, 3 | 6057 | 67586.5 |
| rotated | 100 | Adam | 9 | 5.5 | 0.093 | 0.798 | 0.823 | 1, 2, 3 | 4203 | 47538.5 |
| rotated | 500 | Dual | 16 | 30.5 | 0.036 | 0.786 | 0.932 | 2, 3, 4 | 31823.5 | 88081 |
| rotated | 500 | Adam | 16 | 30 | 0.057 | 0.797 | 0.777 | 2 | 19844.5 | 57076.5 |
| radon_mn-radon_pooled | 100 | Dual | 2 | 11 | 0.419 | 0.778 | 0.930 | 1, 2, 3, 4 | 2557.5 | 24882.5 |
| radon_mn-radon_pooled | 100 | Adam | 14 | 3.5 | 0.082 | 0.793 | 0.893 | 1, 2, 3, 4 | 1616.5 | 19696.5 |
| radon_mn-radon_pooled | 500 | Dual | 15 | 21 | 0.049 | 0.785 | 0.919 | 1, 2, 3, 4 | 10585.5 | 30075 |
| radon_mn-radon_pooled | 500 | Adam | 16 | 32 | 0.049 | 0.799 | 0.808 | 1, 2, 3, 4 | 7088.5 | 20065.5 |

- Adam reduced median warm-up calls by 20% to 48% across the ten comparisons. Total work also depends on
  the frozen step. With short warm-up the median total rose by 7.5% on the noncentered funnel and 40.3%
  on the centered funnel. With long warm-up the noncentered funnel, independent normals and radon all passed
  for both methods. Adam used 24% to 33% fewer total calls on those three.
- Short warm-up left Adam above the 0.85 acceptance limit on the noncentered funnel, independent normals
  and radon. Between-seed variation went in both directions. On independent normals the short-run SD rose
  from 0.035 to 0.303, while on radon it fell from 0.419 to 0.082.
- On the rotated normal, both methods failed seed 27004 with short warm-up and seed 27001 with long warm-up.
  With long warm-up Adam also lost seeds 27003 and 27004. Their largest R-hat values were 1.01019 and 1.01020,
  just over the 1.01 cutoff. The apparent savings on this model include those failures.
- Every centered funnel fit had retained divergences. Adam missed ω < −6 in every fit, and with long warm-up
  its mean retained acceptance was only 0.626. All 16 of those chains met the settling criterion.

To reproduce the table, run the following command. Pass a different results file after the final `--` to
summarize a new run.

```shell
dotnet run --file bayesian/benchmarks/NutsComparison/FinalStep/Summarize.cs -c Release --
```
