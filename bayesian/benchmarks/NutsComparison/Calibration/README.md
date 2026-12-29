# Divergent transitions in hierarchical calibration

Keep the calibration settings for now. Both changes reduced the number of affected fits, but each produced
a worse individual fit than the worst on `main`. Both also cost more gradient evaluations and reached maximum
depth more often. A passing rank test across datasets can hide a seriously wrong posterior for one dataset.

## What changed in the comparison

[Issue #874](https://github.com/axiotypic/axiotypic-dotnet/issues/874) tracks the investigation.
The three runs use the same [calibration fixture](../../../test/Axiotypic.Statistics.Bayesian.Tests/CalibrationFixture.cs).
Each dataset fixes the observations, random start and sampler seed for all three runs. Later random choices
can differ as soon as trajectory lengths differ.

- **Main** uses the sampler at `811bc2c1`, with target acceptance 0.90 and diagonal mass adaptation.
- **Step80** multiplies the final smoothed step by 0.8. Warm-up, including the adapted mass, is identical.
- **Target95** sets target acceptance to 0.95. This can change the warm-up path, the mass and the final step.

Each long fit uses one chain, 500 warm-up transitions and 570 retained transitions. Count every retained
transition before taking every 30th draw for the 19 calibration draws. Keep the energy threshold of 1,000
and every fit. These are experiments in the comparison program. The library and test settings are unchanged.

## Primary comparison

Seed 20261222 gives 4,000 datasets and 2,280,000 retained transitions per family. The unmodified tests on
`main` and the Main arm agreed on the divergence counts and every rank histogram. The worst column gives
the zero-based dataset index and its divergence count. New fits diverged only under that candidate in the
pair with Main. A tie uses the first dataset.

| Family | Run | Divergences | Fits | New fits | Worst | Depth hits | Acceptance | Min. rank p |
| --- | --- | ---: | ---: | ---: | --- | ---: | ---: | ---: |
| Poisson | Main | 832 | 343 | — | 1027 / 88 | 3,723 | 0.941 | 0.0689 |
| Poisson | Step80 | 350 | 134 | 84 | 2512 / 118 | 5,256 | 0.967 | 0.0344 |
| Poisson | Target95 | 300 | 189 | 145 | 1994 / 19 | 4,490 | 0.959 | 0.1791 |
| Gaussian | Main | 294 | 183 | — | 1229 / 21 | 5,178 | 0.938 | 0.0213 |
| Gaussian | Step80 | 103 | 61 | 37 | 3240 / 14 | 6,497 | 0.966 | 0.2576 |
| Gaussian | Target95 | 380 | 81 | 70 | 3055 / 212 | 6,159 | 0.960 | 0.0180 |
| Binomial | Main | 5 | 5 | — | 431 / 1 | 0 | 0.944 | 0.0360 |
| Binomial | Step80 | 0 | 0 | 0 | — | 0 | 0.969 | 0.0353 |
| Binomial | Target95 | 1 | 1 | 1 | 3554 / 1 | 0 | 0.962 | 0.0263 |

Step80 reduced divergences from 1,131 to 453 and affected fits from 531 to 195, including 121 newly
affected fits. Target95 gave 681 divergences in 271 fits, including 216 newly affected fits. Its 212
divergences on Gaussian 3055 alone outweighed improvements elsewhere in that family.

### Work and efficiency

The first two counts cover warm-up alone. Calls include initialization, step searches, warm-up and sampling. For each
fit, take the smaller bulk effective sample size (ESS) of the population intercept and log group intercept scale. Repeat
for tail ESS. Divide each sum by total gradient calls in thousands. These are single-chain estimates from all 570 draws.
They measure efficiency for two quantities and cannot establish convergence.

| Family | Run | Warm divergences | Warm depth hits | Mean step | Calls (millions) | Bulk ESS | Tail ESS | Seconds |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Poisson | Main | 21,974 | 4,385 | 0.1321 | 233.9 | 3.07 | 3.50 | 1,609 |
| Poisson | Step80 | 21,974 | 4,385 | 0.1057 | 261.0 | 2.78 | 3.25 | 1,788 |
| Poisson | Target95 | 18,139 | 5,085 | 0.1141 | 270.5 | 2.71 | 3.13 | 1,849 |
| Gaussian | Main | 23,540 | 5,411 | 0.1996 | 156.0 | 5.86 | 5.44 | 1,539 |
| Gaussian | Step80 | 23,540 | 5,411 | 0.1596 | 173.7 | 5.10 | 4.93 | 1,708 |
| Gaussian | Target95 | 19,715 | 6,577 | 0.1688 | 185.0 | 4.94 | 4.67 | 1,817 |
| Binomial | Main | 18,987 | 1 | 0.2460 | 74.1 | 12.90 | 12.41 | 578 |
| Binomial | Step80 | 18,987 | 1 | 0.1968 | 83.5 | 10.72 | 10.73 | 650 |
| Binomial | Target95 | 17,708 | 0 | 0.2124 | 85.4 | 10.84 | 10.60 | 664 |

Step80 used 11.7% more gradient calls and Target95 used 16.5% more. Retained depth hits rose from 8,901 to
11,753 and 10,649 respectively. Seconds sum elapsed time inside the instrumented sampler across concurrent
fits, excluding model construction and scoring. All three runs together took 224, 222 and 120 seconds of
wall time for Poisson, Gaussian and binomial respectively. Order rotated by dataset. Other jobs shared the
machine, so use gradient counts for the cost comparison.

### Additional seeds

Seeds 20261223 and 20261224 were chosen before running the comparison. Each uses the first 500 datasets per
family with the same long chain settings, or 285,000 retained transitions per row and run. Each cell gives
divergences, affected fits and the largest count in one fit. These smaller batches check the direction of
the change. The rare binomial events give little information.

| Seed | Family | Main | Step80 | Target95 |
| --- | --- | ---: | ---: | ---: |
| 20261223 | Poisson | 99 / 39 / 37 | 11 / 10 / 2 | 44 / 25 / 5 |
| 20261223 | Gaussian | 25 / 17 / 4 | 9 / 7 / 3 | 8 / 6 / 2 |
| 20261223 | Binomial | 0 / 0 / 0 | 0 / 0 / 0 | 1 / 1 / 1 |
| 20261224 | Poisson | 66 / 35 / 13 | 27 / 14 / 6 | 33 / 25 / 3 |
| 20261224 | Gaussian | 54 / 26 / 14 | 7 / 6 / 2 | 11 / 7 / 5 |
| 20261224 | Binomial | 3 / 3 / 1 | 0 / 0 / 0 | 0 / 0 / 0 |

In these 3,000 fits, Main had 247 divergences in 120 fits, Step80 had 54 in 37 and Target95 had 97 in 64.
Both candidates again used more gradients and hit the depth limit more often.

## Why a trajectory failed

The model uses noncentered correlated intercepts and slopes. A log group scale enters the predictor through
the product of its exponential and a latent effect. The Poisson likelihood adds another exponential.
For Gaussian data, a smaller residual scale increases the likelihood curvature as the inverse variance.
A diagonal estimate of marginal position variances can give a reasonable step for much of the posterior
and still allow a large step across a narrow combination of coordinates.

To measure this, let W be the adapted inverse mass, H the Hessian of the negative log density in
unconstrained coordinates and h the frozen step. At the start of each retained transition, estimate H by
central differences of gradients with spacing ±0.00001. The table gives the median largest eigenvalue of
`h² sqrt(W) H sqrt(W)` and the number of starts where it exceeds 4. For a quadratic mode with scaled
curvature c, leapfrog has determinant 1 and trace 2 − c. Above 4 one eigenvalue has magnitude greater
than 1. This is a local warning for the nonlinear model. It cannot predict every divergence.

Dataset 0 is a control in each family. For the two new worst cases, compare the same data on Main.
W here gives the diagonal entry for the log group intercept scale. The last 50 warm-up transitions follow
the final mass update. Their mean acceptance can look ordinary even when retained acceptance collapses.

| Family and index | Run | h | W | Warm divergences | Last 50 | Retained acceptance | Median c | Above 4 | Divergences |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Poisson 0 | Main | 0.2295 | 1.659 | 6 | 0.869 | 0.922 | 0.33 | 2 | 0 |
| Poisson 1027 | Main | 0.2061 | 1.487 | 8 | 0.871 | 0.366 | 5.92 | 368 | 88 |
| Gaussian 0 | Main | 0.2044 | 0.286 | 3 | 0.880 | 0.969 | 0.25 | 0 | 0 |
| Gaussian 1229 | Main | 0.1930 | 0.756 | 8 | 0.891 | 0.697 | 0.91 | 106 | 21 |
| Binomial 0 | Main | 0.2724 | 1.312 | 5 | 0.885 | 0.925 | 0.39 | 2 | 0 |
| Binomial 431 | Main | 0.3395 | 1.626 | 4 | 0.868 | 0.843 | 0.62 | 6 | 1 |
| Poisson 2512 | Main | 0.1419 | 1.996 | 6 | 0.882 | 0.942 | 0.27 | 1 | 0 |
| Poisson 2512 | Step80 | 0.1135 | 1.996 | 6 | 0.882 | 0.437 | 5.99 | 335 | 118 |
| Gaussian 3055 | Main | 0.1274 | 0.165 | 6 | 0.881 | 0.900 | 0.57 | 10 | 0 |
| Gaussian 3055 | Target95 | 0.1185 | 0.378 | 4 | 0.927 | 0.151 | 9.07 | 515 | 212 |

For Poisson 1027, all 88 divergent transitions started above 4. Both candidates had zero divergences there.
For Gaussian 1229, 20 of 21 started above 4. Step80 had zero divergences there and Target95 had one.
On Poisson 2512 the same warm-up gave zero divergences on Main and 118 with a smaller step. The two
chains visited different regions. A fixed margin on the step cannot guarantee stability along the new path.

### Replay of the final leapfrog step

Replay signed steps from the refreshed state to match both the last evaluated position and the maximum energy
increase exactly. Opposite steps can have the same energy. Divide only the last step into equal substeps over the
same time interval, leaving the chain untouched. Each column gives the median absolute Hamiltonian error relative
to the state immediately before that step. Earlier errors can persist.

| Family and index | Run | Events | One step | Two | Four | Eight |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Poisson 1027 | Main | 88 | 1,921 | 19.26 | 1.72 | 0.41 |
| Gaussian 1229 | Main | 21 | 2,454 | 302.29 | 4.37 | 0.67 |
| Binomial 431 | Main | 1 | 1,147 | 430.50 | 149.69 | 32.99 |
| Poisson 2512 | Step80 | 118 | 1,689 | 17.19 | 1.61 | 0.38 |
| Gaussian 3055 | Target95 | 212 | 4,061 | 103.04 | 1.97 | 0.45 |

Eight substeps reduced local error in all 440 replays. Kinetic energy grew more than potential energy
relative to the trajectory start in 430. At the endpoint the largest absolute momentum update in
standardized units, `h sqrt(Wᵢ) |gradientᵢ| / 2`, came from the log group intercept scale in 300 cases
and the log residual scale in 61. Across both ends of these steps, all gradient components agreed with
central differences of the independent log density to within 0.000008 times the larger of 1 and their
magnitude. The evidence points to integration error in regions of high curvature. It does not establish
why a particular warm-up missed those regions or explain every divergence in the full study.

## Posterior tails and calibration sensitivity

For each selected dataset, a separate coordinate slice sampler evaluates the model directly without
gradients or the model graph. It uses four independently initialized chains, 5,000 discarded sweeps and
40,000 retained sweeps per chain. A test compares log density differences with the compiled model for all
three families. For the group intercept scale, split rank-normalized R-hat was at most 1.001 and tail ESS
at least 2,947. This is a numerical reference for one quantity in selected fits.

The interval gives the reference 5th and 95th percentiles. Each pair counts original draws below and above those cutoffs
out of 570. The expected count is 28.5 per tail for exact draws. Autocorrelation can increase variation.

| Dataset | Reference interval | Main | Step80 | Target95 |
| --- | --- | ---: | ---: | ---: |
| Poisson 1027 | 0.0152 to 0.6480 | 6 / 375 | 24 / 34 | 22 / 44 |
| Gaussian 1229 | 0.0500 to 1.4179 | 13 / 4 | 32 / 10 | 35 / 14 |
| Binomial 431 | 0.0304 to 1.0958 | 28 / 27 | 24 / 24 | 38 / 28 |
| Poisson 2512 | 0.0128 to 0.5718 | 22 / 31 | 11 / 345 | 29 / 31 |
| Gaussian 3055 | 0.2187 to 1.1990 | 42 / 32 | 33 / 26 | 5 / 384 |

With the data held fixed, another 32 paired sampler seeds per dataset gave mean tail proportions from
4.1% to 6.6%. The program prints the standard error across fits for each mean. For example, the upper tail
on Poisson 1027 averaged 4.96% (standard error 0.32 percentage points) on Main. The extreme original counts
show how badly one chain can fail even when the average across starts looks reasonable.

All correct-model batches passed the fixture's rank checks. Each family divides 0.001 equally among its quantities. The
smallest p-value across the long batches was 0.0152. The short test (500 datasets, 150 warm-up and 190 retained
transitions) gave 27, 6 and 7 Poisson divergences for Main, Step80 and Target95, respectively. Gaussian gave 10, 8
and 1. Binomial gave none.

All three runs detected the omitted correlation and residual scale Jacobians and wrong trials or exposures on the
quantities required by the tests. Ignoring data failed only the log likelihood check. Omitting either group scale
Jacobian made all three runs stop on an invalid scale in dataset 0.

## Recommendation

Keep reporting every divergence and the number of affected datasets. Inspect the worst chains and their tail
probabilities alongside rank histograms. Neither fixed change consistently protects an individual fit. Next, test
whether a longer final warm-up with the mass fixed improves the step estimate in narrow regions. Pair the starts again,
budget the extra gradient calls and check new worst cases before changing calibration. Leave the general target
acceptance question to [issue #703](https://github.com/axiotypic/axiotypic-dotnet/issues/703).

## Reproduce

From the repository root with the SDK in `global.json`, run these commands in PowerShell. For a separate
baseline, run the test command on `main` at `811bc2c1` as well. The measurements above used Windows x64,
SDK 11.0.101 and the Release JIT at its defaults. Exact trajectories can change across platforms.

```powershell
$env:CALIBRATION_SEED = '20261222'
$env:DOTNET_PROCESSOR_COUNT = '12'
dotnet test --project bayesian/test/Axiotypic.Statistics.Bayesian.Tests -c Release `
  --explicit on --filter-class Axiotypic.Statistics.Bayesian.CalibrationTests --output Detailed --show-stdout All
$study = 'bayesian/benchmarks/NutsComparison/Calibration/Run.cs'
dotnet run --file $study -c Release --
dotnet run --file $study -c Release -- --trace
dotnet run --file $study -c Release -- --tails
dotnet run --file $study -c Release -- --checks
```

The first program run prints all three seeds, with an `events` line for each affected fit giving the run, dataset index,
step size, mean acceptance and every divergent transition index, all indices zero-based. `--trace` prints the adapted
diagonal, curvature, gradients and energy errors for the selected fits. `--tails` uses the original seed and then
increments the high 32 bits of the sampler seed by 1 through 32. `--checks` repeats the short calibration and deliberate
errors. Both rank comparisons report every batch and exit with code 1 if a rank check gives an unexpected result.
Parallelism is across datasets or reference chains. Every NUTS fit uses one worker.
