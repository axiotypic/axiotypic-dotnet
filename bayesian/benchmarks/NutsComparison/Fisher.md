# Diagonal Fisher warm-up trial

**Keep the position estimator as the default and defer a public Fisher option.** Fisher consistently saved
evaluations at the same accuracy threshold on just one of five targets, the noncentered funnel. It still missed
most of the centered funnel’s deep tail.

Run both estimators from the repository root with the Release JIT and the default runtime settings.

```shell
dotnet run --file bayesian/benchmarks/NutsComparison/Run.cs -c Release -- --fisher
```

## What changes

Only the estimate inside each expanding window changes. For each coordinate, pair the selected unconstrained
position with its cached log-density gradient, including repeated states. Accumulate the two centered sums of
squares separately with Welford’s recurrence. Divide the square root of the position sum by the square root of the
gradient sum. The sample variance divisors cancel. Taking the roots first avoids overflow or underflow in a squared
ratio. This estimates the diagonal **inverse** mass for kinetic energy `pᵀ W p / 2`, following
[Seyboldt, Carlson and Carpenter, equation 6](https://arxiv.org/abs/2603.18845).

If either sum is zero, including underflow to zero, use the position sample variance for that coordinate. For n draws,
both arms use `(n × estimate + 0.005) / (n + 5)`. A negative or nonfinite sum or a nonpositive or nonfinite entry fails
the Fisher fit and identifies the coordinate. Fisher adds two doubles per coordinate. Its tuning records stay in memory.
Public replay and saved formats describe the position estimator.

## Comparison rules

Keep the [reference values, tolerances, diagnostics and timing protocol](../../../docs/bayesian-nuts/Comparison.md).
Keep four chains on one worker, 500 warm-up transitions, target acceptance 0.8, depth 10 and the same random starts
and streams within each pair. Warm both estimators with seed 25000. Alternate which runs first on seeds 25001 through
25003. Each output line holds one estimator on one target and seed. Retain failed fits and all warnings.

- **Fixed draws.** Compare the 1,000-draw checkpoint with the same transition count in each arm.
- **Equal accuracy.** Check 500, 1,000 and 2,000 retained draws per chain. Use the first checkpoint that passes and
  stays passing through 2,000. If none qualifies, report a failure. Compare total calls and median fit time at the
  qualifying checkpoint. Each run starts from scratch with the same seed. Assess the checkpoints only after all
  three runs finish.
- **Equal gradient budget.** Fix caps from the earlier control runs at 200,000 calls for the centered funnel, 40,000
  for the noncentered funnel, 28,000 for independent normals, 90,000 for the rotated normal and 30,000 for radon.
  Subtract starts and warm-up, then charge one evaluation per attempted sampling step. This conservatively charges
  even an overflow before evaluation. Rerun the longest affordable prefix of up to 2,000 draws per chain, keeping
  chains equal in length. Verify the actual evaluation count against the cap.

Compare efficiency only when both fits pass. Recommend a public option only if Fisher loses no passing control at
the fixed budgets and consistently lowers cost at equal accuracy on more than one target. Assess the centered
funnel separately using both tail probabilities, even if rates or warnings improve.

## Results

The [per-seed measurements](fisher.jsonl) cover 15 pairs of experiments and 120 fits on Windows x64 with
32 logical processors, SDK 11.0.101 and .NET 11.0.1. All fits completed. At both 1,000 draws and the gradient caps,
the position estimator passed 11 of 15 fits and Fisher passed 12. The extra pass was the rotated normal with
seed 25002. The position estimator missed both effective sample size (ESS) thresholds on x, y and the wide axis.

At the first sustained pass Fisher used fewer evaluations in eight of twelve pairs and less time in five. On the
noncentered funnel it saved 1.1%, 3.2% and 6.5% of evaluations. On the rotated normal, the one earlier pass saved
43% while the other two seeds cost 3.6% and 4.8% more. These three seeds and the variation in the warmed timings
give little evidence of a general speedup. In particular, the checkpoint grid only bounds the work needed to pass.

Each pair below gives **position / Fisher**. Warm-up calls include searches. The cap column gives the affordable
draws per chain. The last three columns give draws per chain, total gradient evaluations and median milliseconds
at the first sustained pass. A dash means neither estimator qualified. The centered control on seed 25002 reached
the 2,000-draw ceiling at 193,026 evaluations.

| Target | Seed | Warm-up calls | Draws at cap | Passing draws | Total calls | Median ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Centered | 25001 | 68712 / 95081 | 1154 / 164 | – | – | – |
| Centered | 25002 | 63245 / 92363 | 2000 / 1239 | – | – | – |
| Centered | 25003 | 64672 / 62650 | 1372 / 834 | – | – | – |
| Noncentered | 25001 | 13120 / 12563 | 1070 / 1059 | 500 / 500 | 25748 / 25467 | 131.6 / 128.7 |
| Noncentered | 25002 | 13202 / 12610 | 1055 / 1103 | 500 / 500 | 25790 / 24974 | 166.2 / 120.9 |
| Noncentered | 25003 | 13352 / 12424 | 1012 / 1107 | 500 / 500 | 26552 / 24820 | 58.4 / 82.2 |
| Independent | 25001 | 13039 / 13064 | 943 / 1038 | 500 / 500 | 20907 / 20238 | 45.1 / 46.5 |
| Independent | 25002 | 11963 / 11941 | 1094 / 1104 | 500 / 500 | 19297 / 19267 | 31.7 / 40.1 |
| Independent | 25003 | 12837 / 12712 | 1042 / 1036 | 500 / 500 | 20095 / 20132 | 27.1 / 31.0 |
| Rotated | 25001 | 30021 / 32170 | 995 / 947 | 1000 / 1000 | 90303 / 93524 | 93.0 / 100.5 |
| Rotated | 25002 | 30885 / 30943 | 946 / 1018 | 2000 / 1000 | 156229 / 88979 | 174.7 / 90.1 |
| Rotated | 25003 | 29190 / 33249 | 1027 / 962 | 1000 / 1000 | 88108 / 92371 | 88.0 / 107.5 |
| Radon | 25001 | 10415 / 10564 | 963 / 972 | 500 / 500 | 20573 / 20594 | 472.7 / 452.5 |
| Radon | 25002 | 10427 / 10329 | 996 / 1111 | 500 / 500 | 20279 / 19387 | 388.8 / 355.5 |
| Radon | 25003 | 10179 / 10233 | 1009 / 1029 | 500 / 500 | 19853 / 19807 | 415.6 / 444.2 |

### Tail coverage

Each row pools 12,000 retained draws at the 1,000-draw checkpoint. The exact probabilities are 15.87% below −3
and 2.28% below −6. All 24 deep-tail draws for centered Fisher came from seed 25001. Every centered fit had R-hat
above 1.01 for ω. The reduction in divergences came with 76 depth hits and poor tail coverage.

| Funnel | Estimator | ω < −3 | ω < −6 | Divergences | Depth hits |
| --- | --- | ---: | ---: | ---: | ---: |
| Centered | Position | 274 (2.28%) | 0 (0%) | 26 | 0 |
| Centered | Fisher | 522 (4.35%) | 24 (0.20%) | 9 | 76 |
| Noncentered | Position | 1876 (15.63%) | 265 (2.21%) | 0 | 0 |
| Noncentered | Fisher | 1968 (16.40%) | 274 (2.28%) | 0 | 0 |
