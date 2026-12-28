# Choosing the NUTS target acceptance

The [follow-up study](Replication.md) compares independent datasets, checks posterior accuracy and both tails,
and repeats GrowthCurve with twelve more seeds. The original experiment and its replication commands follow.

Use **0.9** as the starting point for a new model. Keep the last 50 warm-up transitions for step-size adaptation
alone. In this comparison 0.9 reduced divergences on the grouped binomial and GrowthCurve examples. The cost was
8.5–20.8% more gradient evaluations per fit across the five applications at 500 warm-up transitions. This choice
gives more weight to avoiding unreliable fits on unfamiliar models than to throughput on well-behaved ones.

For an established model with good diagnostics, 0.8 can save work. It gave the most bulk effective samples per
gradient on all five applications. A target of 0.95 reduced divergences further on the two difficult applications,
at a cost of 32.4–45.4% more evaluations than 0.8. See the [user guide][guide] for how to change the setting and
[issue #703][review] for the evidence needed to revisit it.

## Results

Each cell with three values gives the results for **0.8 / 0.9 / 0.95** in that order. A fit passes the diagnostic
checks if no retained transition diverges or hits the depth limit, the largest rank-normalized split R-hat is at
most 1.01 and the smallest chain energy Bayesian fraction of missing information (E-BFMI) is at least 0.3.
Passing these checks does not establish convergence.

| Model | Warm-up | Fits per target | Fits with divergences | Passing fits | Passing fits with both ESS ≥ 400 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Grouped binomial | 500 | 72 | 23 / 7 / 3 | 47 / 61 / 67 | 47 / 61 / 67 |
| GrowthCurve | 500 | 6 | 4 / 1 / 0 | 2 / 5 / 6 | 2 / 5 / 6 |
| Schools | 500 | 24 | 0 / 1 / 0 | 24 / 23 / 24 | 24 / 23 / 24 |
| Saturation | 500 | 24 | 0 / 0 / 0 | 24 / 24 / 24 | 24 / 24 / 24 |
| Sigmoid | 500 | 24 | 0 / 0 / 0 | 22 / 23 / 23 | 22 / 23 / 23 |
| Curved stress test | 500 | 24 | 23 / 10 / 3 | 0 / 3 / 5 | 0 / 1 / 0 |
| Grouped binomial | 1,000 | 72 | 21 / 8 / 0 | 50 / 63 / 72 | 50 / 63 / 72 |
| GrowthCurve | 1,000 | 6 | 4 / 3 / 0 | 2 / 3 / 6 | 2 / 3 / 6 |
| Schools | 1,000 | 24 | 0 / 0 / 0 | 24 / 22 / 24 | 24 / 22 / 24 |
| Saturation | 1,000 | 24 | 0 / 0 / 0 | 24 / 24 / 23 | 24 / 24 / 23 |
| Sigmoid | 1,000 | 24 | 0 / 0 / 0 | 21 / 24 / 24 | 21 / 24 / 24 |
| Curved stress test | 1,000 | 24 | 20 / 11 / 5 | 1 / 5 / 5 | 0 / 1 / 0 |

For the grouped binomial at 500 warm-up transitions, moving to 0.9 gained 19 passes and lost five. The net gain was
19.4 percentage points, with a paired 95% bootstrap interval of 6.9 to 31.9 points. Including failed fits, one pass cost
about 143,000, 133,200 and 142,200 evaluations respectively. The three targets gave similar mean log odds and spreads,
close to the [QuickStart reference][reference].

Across schools, saturation and sigmoid, 70 of 72 fits passed at both 0.8 and 0.9 in aggregate. On the curved
stress test the mean estimate of the second moment of y rose from 1.65 to 1.95 to 2.10 at the shorter budget.
The exact value is 2.25. Even at 0.95, 18 of 24 fits exceeded the R-hat limit. Fewer divergences alone were
insufficient to make this target reliable.

### Cost and precision at 500 warm-up transitions

Ratios compare each higher target with 0.8 on the same seeds. For example, 0.85 means 15% fewer effective samples
per gradient evaluation. ESS is the minimum effective sample size over unconstrained coordinates, calculated
separately for bulk and tails. Costs include initialization, step-size searches, warm-up and retained sampling.

| Model | Extra gradients at 0.9 | Extra gradients at 0.95 | Bulk ESS per gradient at 0.9 / 0.95 | Tail ESS per gradient at 0.9 / 0.95 |
| --- | ---: | ---: | ---: | ---: |
| Grouped binomial | 20.8% | 41.4% | 0.85 / 0.73 | 0.89 / 0.82 |
| GrowthCurve | 12.4% | 45.4% | 0.85 / 0.69 | 0.94 / 0.69 |
| Schools | 8.5% | 34.6% | 0.81 / 0.65 | 0.87 / 0.72 |
| Saturation | 18.7% | 32.4% | 0.87 / 0.75 | 0.89 / 0.78 |
| Sigmoid | 15.1% | 32.6% | 0.90 / 0.78 | 0.85 / 0.80 |
| Curved stress test | 27.8% | 53.5% | 0.79 / 0.74 | 1.00 / 1.06 |

## Design and limits

The [original run][revision] used .NET SDK 11.0.101, Release JIT and the default runtime settings. It comprised
348 matched triples, or **1,044 four-chain fits and 4,176,000 retained draws**. Each chain retained 1,000 draws.
Every target used the same starts and Philox streams for a given seed. The six possible target orders occurred
equally often. The two warm-up budgets share seeds, so analyze them separately.

[Experiment.cs](Experiment.cs) calls the production `NutsWarmup.RunAdaptive` and `NutsTrajectory.Transition`
with an explicit target for every fit. It counts all density and gradient evaluations, including discarded
subtrees. The depth limit is 10 and the energy limit is 1,000. The last diagonal mass update occurs at transition
450 or 950. The schedule is fixed for this study. `ChainDiagnostics.EvaluateRanks` supplies R-hat and both ESS
measures. Timing covers the four parallel chains, excluding model construction and diagnostics. The machine
was shared. One GrowthCurve fit at 0.9 and 1,000 warm-up transitions took 77.4 seconds despite an ordinary
gradient count. Timing is included in the files, but the comparison uses gradient counts.

[Models.cs](Models.cs) contains the data and generators. There is **one dataset per model**. The seeds vary
sampling randomness. They cannot tell us how often users encounter each geometry, and six GrowthCurve seeds
give little information about rare failures.

| Key | Coordinates | Seeds | Model |
| --- | ---: | --- | --- |
| `groups` | 10 | 1–72 | QuickStart with eight groups, shared log odds, half-normal spread and noncentered deviations |
| `growth` | 33 | 1–6 | GrowthCurve with a 28-wave Gaussian process and beta-binomial scores for 300 children |
| `schools` | 29 | 1–24 | Correlated intercepts and slopes with binomial counts at five ages in twelve schools |
| `saturation` | 3 | 1–24 | Michaelis–Menten curve with unknown maximum, half-saturation and noise scale |
| `sigmoid` | 5 | 1–24 | Four-parameter sigmoid with unknown noise scale |
| `banana` | 2 | 1–24 | Standard normal x with y conditional on x normal with mean x² − 1 and standard deviation 0.5 |

[Results.cs](Results.cs) takes geometric means of within-seed ratios. It calculates percentile intervals with
10,000 paired bootstrap samples of whole fits, using seed 2427. All fits contribute to the main ratios. ESS can
be misleading for fits with poor diagnostics. The summary also reports ratios restricted to pairs passing at both
targets. These intervals describe individual comparisons on the chosen data.

## Reproduce the comparison

Use the SDK in [global.json](../../../global.json). From the repository root, change to this directory.
The file-based app [Compare.cs](Compare.cs) references the library in the checkout. Choose new output paths
on each run to preserve existing results.

```shell
cd notes/performance/nuts-target-acceptance
dotnet run --file Compare.cs -c Release -- summarize fits.csv regenerated.csv
git diff --no-index --ignore-space-at-eol summary.csv regenerated.csv
```

That regenerates the 36 summary rows from [the archived fits](fits.csv) without sampling. For a short check,
run one seed per model at all three targets and both budgets.

```shell
dotnet run --file Compare.cs -c Release -- smoke trial.csv
dotnet run --file Compare.cs -c Release -- summarize trial.csv trial-summary.csv
```

To repeat the full experiment, use the following commands from the same directory.

```shell
dotnet run --file Compare.cs -c Release -- run repeat.csv
dotnet run --file Compare.cs -c Release -- summarize repeat.csv repeat-summary.csv
```

The driver runs the original 24-seed batch, 48 additional grouped seeds and six GrowthCurve seeds in one process.
Elapsed times will vary. Floating-point differences across platforms or changes to the sampler can change trajectories.
Compare diagnostics, estimates and cost ratios on matched seeds.

- [fits.csv](fits.csv) has one row per fit. `evalWarm` includes initialization. `evalSample` counts evaluations
  during retained sampling. `div` and `depth` count retained events. The first two means and second moments are
  on the unconstrained scale. The grouped `spread` is on the natural scale.
- [summary.csv](summary.csv) has one row per model, budget and target. `cleanFits` counts passing fits and
  `strictFits` adds the ESS check. `cleanGain` and `cleanLoss` count changes relative to 0.8. `evalRatio`,
  `bulkEff` and `tailEff` use total cost. Columns ending in `Retained` exclude warm-up and those ending in
  `Vs90` use 0.9 as the reference. `NaN` marks a comparison or cost per pass with no qualifying fits.

[guide]: ../../../bayesian/src/Axiotypic.Bayesian/README.md#choose-a-target-acceptance
[review]: https://github.com/axiotypic/axiotypic-dotnet/issues/703
[reference]: ../../../bayesian/test/Axiotypic.Bayesian.Samples.Tests/ReferenceValues/quickstart.json
[revision]: https://github.com/axiotypic/axiotypic-dotnet/tree/c8899d223c86aa7e3d6a16d9781e36055eb31b3e4b1856b3c74e92b7a4322a18
