# Random-walk Metropolis for a deterministic simulator

The trial uses a function from a vector of coordinates to one log density. The function must give the same answer
on every evaluation of the same vector. Only the caller knows the units, support and any change of variables.
The comparison uses a serial Release JIT run and the library's existing rank diagnostics.

## Reproduce the measurements

From the repository root, give each command a new output path.

```sh
dotnet run --file notes/performance/random-walk-metropolis/Compare.cs -c Release -- check check.csv
dotnet run --file notes/performance/random-walk-metropolis/Compare.cs -c Release -- run repeated.csv
```

`check` runs the cases once for correctness. `run` first exercises each case with seed 82400 in the same process,
then measures seeds 82401 through 82405, reversing the order after each seed. Each case uses four serial chains
on Philox streams 0 through 3. Discard 5,000 steps and keep the next 50,000 states of each chain, including repeats.
The CSV gives the position in the run and a row per coordinate. The two coordinates of the correlated case share
one elapsed time and allocation count.

## Transition and failure rules

[Walk.cs](Walk.cs) adds independent Gaussian increments of fixed scale to each coordinate. Symmetry cancels the
proposal ratio. Draw `u` uniformly in (0, 1) at each step. Accept the vector when
`log(u) < proposed log density − current log density`. A rejection retains the old vector and its cached log density.
Removing repeats would give too much weight to states that are easy to leave.

Start at finite coordinates with finite log density. A proposed log density of negative infinity indicates zero
mass. Count it as an outside proposal and repeat the previous state. NaN, positive infinity and nonfinite proposed
coordinates stop the run. Cancellation is checked between transitions and after evaluation. A simulator that needs
to stop during a long evaluation can capture the same cancellation token. A canceled call returns no chain.
Replay uses the seed, chain index, starting coordinates, target, proposal scale and transition counts.

## Independent checks

[Targets.cs](Targets.cs) defines the targets. [Trial.cs](Trial.cs) gives the dispersed starts and scales. The
[transition tests](../../../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/RandomWalkTests.cs) replay transitions
with a Gaussian probability ratio. The
[four-chain tests](../../../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/MetropolisTrialTests.cs) check the
following references.

- A standard normal prior and one observation of 1 with variance 1/3 give posterior precision 4, mean 0.75 and
  variance 0.25. Require both moments within 0.02. Compare step sizes 0.01, 1.2 and 12. NUTS uses the same log
  density with derivative `3 − 4x` and the production adaptive warm-up, with settings frozen for sampling.
- A bivariate normal has standard normal marginals and correlation 0.9. Check correlation within 0.02 and
  the marginal means and variances within 0.06. Propose both coordinates together with scale 0.7.
- For a Beta(2, 5) probability `p`, sample log odds with scale 1.8. The target includes the Jacobian `p(1 − p)`.
  Transform each retained draw back to probability. Check mean 2/7 within 0.005 and variance 5/196 within 0.002.
- For two equally weighted normals centered at −8 and 8 with unit variance, start two chains near each center.
  A symmetric pooled mean can hide failure to travel between modes. Use scale 1.2 and inspect the separate chains.
- In the depletion simulator, start at 1 and subtract `k × remaining²` three times. The rate `k` has a uniform prior
  from 0 to 2. Reject negative amounts, so the first step rules out rates above 1. Observe 0.65, 0.52 and 0.42
  with independent normal errors of standard deviation 0.1. Use scale 0.25. Direct polynomial evaluation and midpoint
  integration over feasible rates give mean 0.34975645 and variance 0.00365307. Check these within 0.002 and 0.00025.

For the reference fits require rank-normalized split R-hat below 1.01 and both bulk and tail effective sample sizes
above 400. Inspect the deliberately poor step sizes and separated modes separately.

For the normal target there is also an exact check on acceptance. At stationarity, symmetry and detailed balance
give equal numbers of accepted moves toward and away from the mean. Every inward proposal is accepted. If the
standardized position is `x` and the independent standard normal increment is `z`, moving inward requires
`x/z < −scale` because the posterior standard deviation is 0.5. The ratio is standard Cauchy, so the acceptance
probability is `2 atan(1/scale) / π`. Check the fraction accepted within 0.007 for each scale.

## Measurements

[Raw runs](results.csv) used .NET SDK 11.0.101 and runtime 11.0.1 on Windows x64, Intel family 6 model 183.
The table gives the median of each column over five seeds. Time covers chain setup, warm-up and sampling in a
single process. The allocation counter measures managed bytes on that thread, including the retained arrays.
Each fit retains 200,000 states. Both measures exclude rank diagnostics, back-transformation and file output.
Throughput divides each run's effective sample size by its own elapsed time before taking the median.

| Case | Time (ms) | Bytes per fit | Bulk ESS | Tail ESS | Bulk ESS/s | Tail ESS/s |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Normal, scale 1.2 | 9.90 | 1,601,384 | 44,790 | 50,469 | 4,470,538 | 5,095,659 |
| Normal, NUTS | 91.69 | 152,392,800 | 70,460 | 74,475 | 798,560 | 857,570 |
| Normal, scale 0.01 | 8.16 | 1,601,384 | 14 | 94 | 1,690 | 10,752 |
| Normal, scale 12 | 8.44 | 1,601,384 | 6,682 | 6,800 | 791,910 | 799,218 |
| Correlated, first coordinate | 16.66 | 3,201,632 | 5,302 | 9,959 | 318,312 | 596,388 |
| Correlated, second coordinate | 16.66 | 3,201,632 | 5,324 | 10,036 | 319,590 | 602,721 |
| Beta probability | 14.77 | 1,601,384 | 41,049 | 42,769 | 2,774,169 | 2,891,681 |
| Separated modes | 13.89 | 1,601,384 | 6 | 86 | 435 | 6,170 |
| Depletion rate | 12.38 | 1,601,384 | 36,961 | 38,223 | 2,814,391 | 2,988,226 |

`acceptance` counts accepted proposals per retained transition for the walk. For NUTS it averages the trajectory
acceptance statistic. `outside` counts zero-mass proposals after warm-up, including rates outside the prior and
invalid trajectories. The NUTS divergence and depth counts also cover retained transitions only.

## What the checks show

- At scale 1.2 the normal mean ranged from 0.7475 to 0.7533 and the variance from 0.2486 to 0.2515. NUTS gave
  means from 0.7485 to 0.7522 and variances from 0.2488 to 0.2511, with no divergences or depth hits.
- The correlation estimates ranged from 0.8974 to 0.9011. Beta means ranged from 0.2846 to 0.2870 and variances
  from 0.02529 to 0.02582. The largest R-hat among these cases and the depletion fits was below 1.003.
- For example, a rate of 1.1 makes the first amount −0.1. Rejecting such paths and retaining repeats gave means
  from 0.34919 to 0.35016 and variances from 0.003609 to 0.003723. Each fit rejected 18,261 to 18,749 proposals
  for zero mass.
- The normal walk accepted 99.34%, 44.15% and 5.29% of proposals at the three increasing scales. At the smallest
  scale the mean varied from 0.54 to 0.96. At the largest scale almost every proposal repeated the previous state.
- In the separated mixture the pooled mean was within 0.012 of zero every time. R-hat exceeded 1.73 on every run.
  The chains stayed in their starting modes. The effective sample sizes here signal failure and cannot justify
  uncertainty estimates.

## Decision

Stop at the experiment. Keep NUTS as the default for differentiable models. The scalar normal favors a well-chosen
fixed step in effective draws per second. NUTS gives more effective draws per retained state. The comparison uses
a cheap analytic density and gradient, so the timing gives little guidance for an expensive simulator.

The deterministic simulator demonstrates that a log-density callback can handle invalid trajectories. A public API
would need a concrete application with no usable derivatives, a defensible way to choose proposal scales for its
coordinates and independent evidence that dispersed chains explore its important regions. The scale and mode
failures here make that evidence essential.
