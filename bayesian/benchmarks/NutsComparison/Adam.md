# Discounted Adam for NUTS step sizes

**Keep dual averaging.** Discounted Adam tracked the acceptance target more closely but settled at least 20%
earlier at both budgets only on the rotated normal. There it lost two fits that passed the posterior checks.
This trial used the comparison target of 0.8. It does not establish the effect at the library default of 0.9.

Run the paired trial from the repository root with the Release JIT and default runtime settings.

```shell
dotnet run --file bayesian/benchmarks/NutsComparison/Run.cs -c Release -- --adam
```

Append `--paths` for each transition’s step size, mean acceptance and smoothed estimate in warm-up order. The
comparison collects these during the counted warm-up replay, outside the three timed fits. The replay must match
the observed tuning and diagnostics. A null estimate marks a change of metric.

## Update rule

[Carpenter](https://statmodeling.stat.columbia.edu/2025/12/11/a-slew-of-improvements-to-nuts/) proposes discounting
Adam updates. This trial uses [Kingma and Ba, algorithm 1](https://arxiv.org/abs/1412.6980) with the following
learning rate and final averaging rule chosen for this comparison.

Start each segment at the log of the step from the usual search. Set the average to that value and set the two
moments and update count to zero. For update t starting at one, let e be trajectory mean acceptance minus target.
Excess acceptance increases the step.

```text
m = 0.9 m + 0.1 e
v = 0.999 v + 0.001 e²
u = m / (1 − 0.9^t)
w = v / (1 − 0.999^t)
logStep = logStep + (log(2) / sqrt(t)) × u / (sqrt(w) + 1e-8)
average = average + t^(−0.75) × (logStep − average)
```

The first update can move at most one doubling or halving. The inverse square root discounts later updates.
Use the current step for the next warm-up transition and freeze exp(average) for sampling. The smoothing weights
match dual averaging. A transition that changes the metric ends its segment without an optimizer update. The new
search resets both moments, the discount and the average. Invalid inputs or unrepresentable steps fail the trial.

## Comparison rules

Use the [five targets and accuracy checks](../../../docs/bayesian-nuts/Comparison.md), four chains, one worker,
target acceptance 0.8, position variance in expanding windows and 1,000 retained draws per chain. Compare 200 and
500 warm-up transitions. Both end with 50 step-only updates. Warm each optimizer on seed 26000, then alternate
which runs first on seeds 26001 through 26003. Use identical starts within each pair. Keep failures and report
total gradient calls including initialization, searches and warm-up.

Measure settling separately after every search. The settling time is the first one-based update whose smoothed
step and all later estimates in that segment stay between 0.8 and 1.25 times the segment’s final estimate. Require
at least ten such updates. Report null if the segment never qualifies. This measures stability relative to the
optimizer’s own endpoint. A stable estimate can still give poor acceptance.

The primary comparison uses the final segment. Score an unsettled chain as 51 and report its status separately.
Compare the median across four chains and three seeds for each target and budget. Check the range of seed means for
retained acceptance. For each seed, average the trajectory means over all retained draws and require a distance of
at most 0.05 from the target. This is an extra tuning check alongside the original posterior checks.

Recommend another trial only if Adam loses no passing fit on the combined checks and reduces the median settling
time by at least 20% at both budgets on at least two targets passing in both arms on every seed. Compare costs on
passing pairs. Keep the centered funnel’s tail results separate.

## Results

All [60 fits](adam.jsonl) completed on Windows x64 with 32 logical processors, SDK 11.0.101 and .NET 11.0.1.
Each pair in the tables gives **dual averaging / discounted Adam**. The settling column gives the median update
in the last segment across 12 chains. The next column gives the range of the three within-seed medians. The last
column gives the range of mean acceptance on retained draws across seeds.

| Target | Warm-up | Settling | Seed medians | Retained acceptance |
| --- | ---: | ---: | ---: | ---: |
| Centered | 200 | 30 / 35 | 15.5–35 / 24.5–37 | 0.726–0.848 / 0.677–0.765 |
| Centered | 500 | 30 / 37 | 30–37 / 28–38 | 0.774–0.895 / 0.668–0.852 |
| Noncentered | 200 | 19 / 20 | 12.5–23.5 / 19–28.5 | 0.885–0.886 / 0.788–0.823 |
| Noncentered | 500 | 9.5 / 21.5 | 8.5–12 / 18.5–25.5 | 0.875–0.899 / 0.782–0.821 |
| Independent | 200 | 20 / 20 | 15–24.5 / 14–24.5 | 0.914–0.922 / 0.811–0.825 |
| Independent | 500 | 19 / 20 | 16–29 / 19–21 | 0.915–0.918 / 0.817–0.850 |
| Rotated | 200 | 21 / 16 | 14–29.5 / 7.5–21.5 | 0.925–0.938 / 0.773–0.851 |
| Rotated | 500 | 25 / 19 | 19–32 / 15.5–24.5 | 0.928–0.943 / 0.826–0.842 |
| Radon | 200 | 22 / 18 | 14–22 / 14–23.5 | 0.907–0.924 / 0.827–0.832 |
| Radon | 500 | 17 / 16 | 11–24.5 / 10–23.5 | 0.913–0.924 / 0.796–0.815 |

Only the centered funnel had unsettled chains. For each optimizer one of twelve missed the criterion after 200
warm-up transitions and three of twelve after 500. On the noncentered funnel, longer warm-up left Adam taking
more than twice as many updates to settle as dual averaging.

### Accuracy and work

The original posterior checks (`Fit.Passed`) passed in 21 of 30 dual averaging fits and 20 of 30 Adam fits.
The additional acceptance check passed in 4 and 23 fits respectively. Every dual averaging fit that passed the
posterior checks overshot the acceptance band. The combined check (top-level `Passed`) therefore passed in
0 and 19 fits respectively. The independent normal with Adam, seed 26003 and 500 warm-up transitions, reached
0.850244 and missed the band before rounding. Acceptance alone cannot certify posterior accuracy.

The first two result columns count passes out of three seeds. The remaining columns give medians over all three
seeds, including failures. Calls count joint log density and gradient evaluations. Times include warm-up.

| Target | Warm-up | Posterior | Combined | Warm-up calls | Total calls | Milliseconds |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Centered | 200 | 0 / 0 | 0 / 0 | 22205 / 12043 | 169916 / 133801 | 249.3 / 197.5 |
| Centered | 500 | 0 / 0 | 0 / 0 | 61614 / 59561 | 184426 / 164836 | 270.2 / 249.3 |
| Noncentered | 200 | 3 / 3 | 0 / 3 | 5755 / 4434 | 32085 / 24083 | 49.7 / 38.2 |
| Noncentered | 500 | 3 / 3 | 0 / 3 | 13139 / 10622 | 39447 / 29864 | 61.7 / 48.5 |
| Independent | 200 | 3 / 3 | 0 / 3 | 8134 / 5464 | 22894 / 16197 | 28.1 / 19.4 |
| Independent | 500 | 3 / 3 | 0 / 2 | 12665 / 8816 | 27291 / 19312 | 33.7 / 24.0 |
| Rotated | 200 | 2 / 1 | 0 / 1 | 14534 / 8649 | 72824 / 46639 | 62.5 / 40.6 |
| Rotated | 500 | 1 / 1 | 0 / 1 | 33850 / 20604 | 90508 / 63102 | 77.8 / 54.6 |
| Radon | 200 | 3 / 3 | 0 / 3 | 5048 / 3205 | 24000 / 16825 | 441.3 / 296.7 |
| Radon | 500 | 3 / 3 | 0 / 3 | 10795 / 7193 | 30961 / 19857 | 542.5 / 351.6 |

No pair passed the combined checks in both arms, so the planned comparison cannot establish a speedup. As a
descriptive check, Adam used fewer calls in all 19 pairs that passed the original posterior checks in both arms.
The median reduction was 29%. Tail ESS per call rose in all 19 pairs, while bulk ESS per call fell in five of the
six noncentered pairs. On the rotated normal, Adam failed R-hat on seed 26002 at both budgets where dual averaging
passed. Adam gained one pass on seed 26003 at 500.

### Centered funnel

At 200 warm-up transitions, 13 of 12,000 dual averaging draws and 66 of 12,000 Adam draws reached ω < −6. All came
from seed 26001. At 500 neither optimizer reached that tail. The exact probability is 2.28%. Across both budgets
dual averaging had 59 retained divergences and 50 depth hits, while Adam had 117 divergences and five depth hits.
Neither recovered the deep tail reliably.
