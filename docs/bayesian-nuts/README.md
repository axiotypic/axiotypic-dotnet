# Adapting NUTS in Axiotypic

**Check the parameterization first.** In the funnel example below, changing coordinates recovered both tail
probabilities more accurately than raising the target acceptance. Later [Fisher][fisher-trial] and
[WALNUTS][orbit-trial] trials supported keeping position-variance adaptation and a fixed step size after warm-up.

[Bob Carpenter][post] describes several ways to improve Hamiltonian Monte Carlo (HMC). This review compares them
with [Axiotypic’s No-U-Turn Sampler (NUTS)][sampler] and checks one failure mode against an exact answer. The original
experiment used the public sampler alone. The follow-up trials used internal prototypes.

## Where the sampler missed the tail

In [Neal’s funnel][walnuts] (equation 29), the log variance ω has a normal distribution with mean zero and standard
deviation 3. Conditional on ω, nine independent normal coordinates have mean zero and variance exp(ω). At ω = −6 their
standard deviation is about 0.05. At ω = 6 it is about 20. A step that crosses the wide end efficiently can overshoot
in the neck.

In the centered model we sample ω and the nine coordinates directly. In the noncentered model we sample ω and nine
independent standard normals, then recover each coordinate as `x = z × exp(ω / 2)`. Both give the same marginal law for
ω. The exact probabilities below −3 and −6 are the standard normal probabilities below −1 and −2.

| Coordinates | Target acceptance | Draws with ω < −3 | Draws with ω < −6 | Divergences | Depth limit hits | Median R-hat for ω | Gradient evaluations |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Exact probability | | 15.87% | 2.28% | | | | |
| Centered | 0.80 | 2.02% | 0.00% | 146 | 6 | 1.101 | 1,896,062 |
| Centered | 0.99 | 9.06% | 0.24% | 17 | 508 | 1.054 | 6,130,808 |
| Noncentered | 0.80 | 15.90% | 2.26% | 0 | 0 | 1.001 | 393,303 |

**No centered draw at 0.8 reached ω < −6.** Raising the target to 0.99 reduced divergences but used 3.23 times as
many gradient evaluations. Only 96 of 40,000 draws then reached that tail. One fit at 0.99 (seed 414) recorded no
divergences or depth limit hits and still missed the entire tail below −6. Its R-hat for ω was 1.169.

Every centered fit had a rank-normalized split R-hat above 1.01 for ω. Here that diagnostic warned us about poor mixing.
The exact probabilities tell us which part of the distribution we missed. A good R-hat alone cannot establish that a
sampler visited every region.

The noncentered fits recovered both probabilities closely. Without observations the transformation makes this example a
product of independent normals. Data can couple the coordinates again in a hierarchical model. Axiotypic already uses
[noncentered Gaussian group effects][groups]. Check whether the parameterization suits the model before paying for
longer trajectories.

### Reproduce the comparison

Run the [example](Compare.cs) from the repository root with the SDK in [global.json](../../global.json).
It sets the targets explicitly. The [current default of 0.9](../../notes/performance/nuts-target-acceptance/README.md)
was not part of this experiment.

```shell
dotnet run --file docs/bayesian-nuts/Compare.cs -c Release --
```

The [log densities](Funnel.cs) check their gradients against central differences and agree after adding the log
Jacobian of the transformation at ω = −6, 0 and 6. These checks use separate instances. The [recorded CSV](funnel.csv)
comes from the [reviewed sampler][revision] on Windows x64 with .NET SDK 11.0.101 and the Release JIT. Different runtime
or hardware choices can change individual trajectories.

- Each row is one fit. For each setting, seeds 412 through 421 each start four chains at random points in that
  parameterization. Each chain discards 500 transitions and keeps 1,000. The maximum depth is 10 and the energy
  increase limit is 1,000. All fits adapt the diagonal inverse mass.
- Sum each tail count across the ten rows and divide by 40,000. These draws are correlated. The percentages describe
  these runs and are unsuitable as pass thresholds for another implementation.
- Count divergences and depth limits on retained transitions only. Count every call to the log density and gradient,
  including initialization, step searches, warm-up and discarded subtrees. We did not time the fits.
- Take the median of the ten R-hats, each computed on the four chains of one fit. The CSV also gives the mean,
  standard deviation and bulk and tail effective sample sizes (ESS) for ω.

## What changes in the algorithm

[The chain driver][driver] runs independent chains with separate random streams. Each [trajectory][trajectory] draws
fresh Gaussian momentum, doubles in a randomly chosen direction and checks for U-turns within and across subtrees.
It selects states by relative energy weights, favoring the newly added half at a complete doubling. This accounts for
integration error without a separate final accept or reject draw. Warm-up uses the same transition as sampling.

| Proposal in the review | What the public sampler does | What would change |
| --- | --- | --- |
| Fisher divergence | Estimates a diagonal inverse mass from positions. | Include variation in the gradient of the log density. A low-rank extension can also represent correlations. |
| [Smooth mass adaptation][schedule-trial] | Accumulates moments online and resets them at expanding window boundaries. | Reduce the influence of older draws gradually and update the metric more often. |
| [Discounted Adam][adam-trial] | Uses dual averaging of the log step size with a default target acceptance of 0.9. | Change how the optimizer responds to the acceptance error during warm-up. |
| Within-orbit adaptation | Changes the number of steps as the tree grows. Their magnitude stays fixed. | Subdivide parts of the trajectory as the required resolution changes. |
| [Unadjusted warm-up][laps-trial] | Uses energy-weighted selection even for discarded transitions. | Allow an approximate transition early and validate the switch back before retaining draws. |
| Concurrent monitoring | Runs chains in parallel for fixed counts. A caller can follow the progress of each chain. Diagnostics come afterward. | Observe agreement across chains while they run. |
| [Isokinetic dynamics][laps-trial] | Uses quadratic kinetic energy that varies along a trajectory. | Keep kinetic energy constant with different dynamics and a matching integrator. |
| Generalized HMC | Replaces momentum at every transition. | Retain part of the momentum and tune its refresh rate. |
| Local mass matrix | Freezes one global diagonal metric per chain after warm-up. | Vary the metric with position and account for that change in the dynamics. |

### Estimate the inverse mass from positions and gradients

With kinetic energy `pᵀ W p / 2`, the [diagonal entries of W][mass] are **inverse** masses. For a window of n selected
positions, the current estimate for coordinate j is `(n × Var(qⱼ) + 0.005) / (n + 5)`, using the sample variance.
[Warm-up][warmup] installs a new metric after transitions 100, 150, 250 and 450 in the default 500. Each change starts
a fresh step search and restarts dual averaging. The last 50 transitions tune only the step size.

[Seyboldt, Carlson and Carpenter][fisher] derive the unregularized diagonal estimate in equation 6. For each coordinate,
let g be the corresponding derivative of the unconstrained log density. Then `W = sqrt(Var(q) / Var(g))`. For a scalar
normal with variance v, `g = −(q − mean) / v`. The ratio recovers v after taking the square root, even on a short
nonconstant sample. This identity gives an exact check on the convention for W.

The [paired trial][fisher-trial] accumulated a second set of moments from the [cached gradient][integrator] at each
selected position. This adds linear storage in the dimension and needs no further gradient evaluations. Holding
windows, initialization and step tuning fixed, each estimator passed 15 of 20 fits at 1,000 draws per chain. Fisher
reduced median paired gradient cost at the common accuracy threshold by less than 3% on both normal models.

The [low-rank trial][rank-trial] improved sampling on both rotated Gaussian cases. Only one pair with standard
starts passed all checks, short of the three required to recommend a change.

In section 4 the authors report median improvements in ESS per second of about 1.3× for diagonal Nutpie and 4× for
low-rank plus diagonal Nutpie against Stan on 114 models after exclusions. The implementations also differ in
initialization and tuning. Those ratios do not isolate the estimator or predict an Axiotypic speedup. In a
[separate correction][correction], Carpenter reported that a diagnostic error inflated some Walnutpie comparisons.
Check known quantities independently of reported efficiency.

### Refine the integration within a trajectory

The [initial step search][warmup] can halve a trial step. Once a trajectory starts, a failed leapfrog step, nonfinite
energy change or excessive energy increase stops expansion and discards the proposed half. Lowering the divergence
threshold can bias selection because the test measures energy change from the trajectory’s starting point.

The [Within-Orbit Adaptive Leapfrog No-U-Turn Sampler (WALNUTS)][walnuts] divides a fixed interval of simulated time
into smaller steps as needed. A path traversed backward can select a different subdivision. The method accounts for
that choice in the weights used to select a state. Retrying a failed step at half size alone would omit this correction.
The [bounded WALNUTS trial][orbit-trial] counted retries and reverse checks against the same gradient budgets as
fixed-step NUTS. It reached the deep centered funnel tail on three of four seeds, but all four fits failed diagnostics.

### Judge changes independently

Use the [published posterior checks][validation] alongside targets with analytic answers. They include noncentered
Eight Schools with a target acceptance of 0.99. The centered funnel exercises a different risk. Set tolerances before
new runs. Check means, tail probabilities and diagnostics before comparing ESS per gradient evaluation and per second.
Include warm-up cost, failures and cases that slow down. Separate comparisons of the optimizer and the mass schedule
make it possible to tell which change helped.

Carpenter’s online monitor estimates the original R-hat from running means and variances. Retain the
[rank-normalized and folded split checks][ranks], bulk and tail ESS and [energy diagnostics][diagnostics] on completed
draws. The [monitoring trial][progress-trial] preserved every draw and diagnostic across 36 paired fits. Automatic stopping
would need its own evidence on premature convergence and reproducibility across worker schedules.

[post]: https://statmodeling.stat.columbia.edu/2025/12/11/a-slew-of-improvements-to-nuts/
[walnuts]: https://www.jmlr.org/papers/volume27/25-1452/25-1452.pdf
[fisher]: https://arxiv.org/pdf/2603.18845
[fisher-trial]: ../../bayesian/benchmarks/NutsComparison/Fisher.md
[rank-trial]: ../../bayesian/benchmarks/NutsComparison/Rank.md
[schedule-trial]: ../../bayesian/benchmarks/NutsComparison/Schedule.md
[adam-trial]: ../../bayesian/benchmarks/NutsComparison/Adam.md
[orbit-trial]: ../../bayesian/benchmarks/NutsComparison/Walnuts/README.md
[laps-trial]: ../../bayesian/benchmarks/NutsComparison/Laps/README.md
[progress-trial]: ../../bayesian/benchmarks/NutsComparison/Progress.md
[correction]: https://statmodeling.stat.columbia.edu/2026/09/02/confirmation-bias-in-software-testing-walnutpie-edition/
[revision]: https://github.com/axiotypic/axiotypic-dotnet/tree/c8899d223c86aa7e3d6a16d9781e36055eb31b3e4b1856b3c74e92b7a4322a18/bayesian
[sampler]: ../../bayesian/Sampling.md#adapt-the-diagonal-mass-and-run-independent-chains
[driver]: ../../bayesian/src/Axiotypic.Statistics.Bayesian/Sampling/NutsSampler.cs
[trajectory]: ../../bayesian/src/Axiotypic.Statistics.Bayesian/Sampling/NutsTrajectory.cs
[warmup]: ../../bayesian/src/Axiotypic.Statistics.Bayesian/Sampling/NutsWarmup.cs
[mass]: ../../bayesian/src/Axiotypic.Statistics.Bayesian/Sampling/MassAdaptation.cs
[integrator]: ../../bayesian/src/Axiotypic.Statistics.Bayesian/Sampling/LeapfrogIntegrator.cs
[groups]: ../../bayesian/src/Axiotypic.Statistics.Bayesian/Model.GroupEffects.cs
[ranks]: ../../bayesian/src/Axiotypic.Statistics.Bayesian/RankDiagnostics.cs
[diagnostics]: ../../bayesian/src/Axiotypic.Statistics.Bayesian/SamplerDiagnostics.cs
[validation]: ../numerical-validation.md#what-the-posterior-check-does
