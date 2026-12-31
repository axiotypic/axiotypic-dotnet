# Can the analysis recover a known answer?

Run either program from the repository root with the SDK in `global.json`.

```shell
dotnet run --file bayesian/samples/Simulations/Simulations.cs -c Release --
dotnet fsi --exec bayesian/samples/Simulations/Simulations.fsx
```

Append `--full` to either command for the larger experiment. Each language defines the candidates.
The [F# script](Simulations.fsx) builds the [C# app](Simulations.cs) to reuse its generator, schedule and
report. Both programs run fresh fits and print the same comparisons. Each heading names the scenario and
candidate. Read the job counts and sampling warnings before the table. The short run illustrates the output.
Its rank counts have little power to detect a faulty fit.

The sample has a scheduler of its own to show each step. For your own experiment, start with
[`StudySimulation`](../../../numerics/src/Axiotypic.Statistics/README.md#simulated-studies). It gives each study its random
numbers, keeps failures in the count and calculates bias, coverage and the rate of any goal.

| Experiment | Short run | Full run | What changes between datasets |
| --- | ---: | ---: | --- |
| Recovery | 16 | 256 | Responses at each fixed truth |
| Calibration | 20 | 1,000 | Truth and responses, shared by three candidates |
| Tutoring | 4 | 32 | Assignment and responses within each of four designs |

## How much can a small sample tell us?

Start with a Beta(2, 6) prior for a success probability. Generate 12 trials at a true probability of 0.30,
then try two trials at 0.60. Read the average signed error of the posterior mean, the average width of the
central 90% interval and the fraction of intervals containing the truth. Compare the `Simulation` row with
the `Exact` row, which sums over every possible success count `k`. Weight the results for each
Beta(2 + k, 6 + n − k) posterior by the probability of that count under the true binomial law.

With two trials only two successes put 0.60 in the interval. Exact coverage is therefore 0.36. The prior
pulls the estimate toward 0.25. A 90% posterior interval does not promise 90% coverage at each fixed truth.
The full test allows absolute differences from enumeration of 0.045 for bias, 0.04 for width and 0.13
for coverage. These limits allow for variation across datasets and simulation error in the endpoints.

## Would a fit that ignored the observations pass?

[Generate](Generator.cs) a new probability as the second smallest of seven independent uniforms. This has
the Beta(2, 6) law. Count successes in four independent trials conditional on that probability. Neither
step calls the fitted model. Compare three fits on the very same counts.

- `Rate` uses the matching prior and likelihood.
- `IgnoreData` samples the prior. Both truth and estimates then follow the same marginal law. Check the
  log likelihood of the observed count as well. The true probability helped generate the data.
- `OmitJacobian` evaluates the beta density on a logit scale but leaves out the change of variables.
  This changes the implied prior to Beta(1, 5) and distorts the probability ranks.

[Check](Experiments.cs) dependence on all draws and report the minimum bulk effective sample size (ESS).
Use only the last draw from each of four independent chains. Adjacent draws can be strongly correlated.
Rank truth among the four values, breaking ties uniformly on a separate stream for each quantity.
Do this for the probability and the log likelihood, dropping the constant common to all five values.

Each rank column counts how often that rank occurred across the datasets. The `Limits` column says whether all five
counts fall inside the simultaneous limits for that quantity. Under exact sampling each rank from 0 through 4 has
probability 0.2. The simultaneous limits use binomial quantiles with tail probability 0.001 divided by 60 (two tails,
five bins, two quantities, three candidates). This bounds the chance of any false alarm by 0.001 without requiring
independent histograms. An inside result does not establish convergence. Review the sampler findings too.

## How much does the tutoring effect move?

Extend the [tutoring example](../../../docs/causal-modeling.md#check-the-calculation-with-existing-libraries)
to 60 students at each of three levels of prior attainment. At the low and high levels, success probabilities
are 0.20 and 0.70 without tutoring and 0.40 and 0.80 with tutoring. Cross two changes independently.

- Assign tutoring with probability 0.5 throughout, or target it with probabilities 0.8, 0.5 and 0.2.
- Interpolate the middle log odds halfway between the endpoints for each arm, or raise them by 1.5.

Both fits let the slope change with tutoring. The flexible fit adds a common shift at the middle level.
Average the three probability differences to get the population gain. Movement is the mean estimated gain minus
the true gain. For prediction, average the root mean squared error (RMSE) of the six fitted probabilities against
their true values, weighting each cell equally. A small prediction error alone cannot establish an accurate effect.

## What happened to each fit?

[Plan](Schedule.cs) every job before fitting. The first seed is 718000. Each replicate gets one immutable
dataset. Each candidate, fold (zero for the whole dataset) and attempt gets a new fit seed and two seeds
for ties. NUTS uses run zero and four chain streams. Up to four jobs run together, one worker per fit.
Each chain has 200 warmup iterations and 1,000 retained draws with target acceptance 0.9.

Rows keep the job, options, diagnostics and any failure reason. The report lists fits with warnings or
unavailable checks. They still contribute if their estimates are defined. An empty tutoring cell blocks both fits.
A missing required result leaves the aggregate unresolved.

Cancel with Ctrl+C to see which jobs stopped and which never started. The program returns 1 if a job failed or did not
finish. A warning or incomplete row includes the arguments to replay that fit. Keep the original report alongside any
follow-up.

## Replay one fit or try a new stream

Use the experiment size and **fit seed** together. Both plans start at seed 718000, but the full plan has
more recovery datasets. Seed 718129 selects the first calibration dataset in the short plan and recovery
dataset 32 in the full plan. Use the same version of the example for a replay.

```shell
dotnet run --file bayesian/samples/Simulations/Simulations.cs -c Release -- --replay short 718129
dotnet fsi --exec bayesian/samples/Simulations/Simulations.fsx --replay short 718129
```

Each program rebuilds the schedule and fits only that candidate. The first table lists the seeds for the data,
fit and tie breaks. Check the truth and counts, then read the estimate and ranks in the remaining tables.
This case has two successes in four trials. One fit cannot establish coverage or calibration.

For a warning from the full experiment, try `--replay full 728942`. This selects dataset 889 in the
`IgnoreData` control. In the reference run, rank R-hat for the probability was about 1.011, just above
the 1.01 limit. Compare the diagnostic with the original report before trying a new stream.

Replace `--replay` with `--retry` to use the reserved second attempt on the **same data**. The example appends
retry streams after all original jobs, so reserving a retry leaves earlier datasets, streams and slots unchanged.

| Short plan | Data seed | Fit seed | Probability tie seed | Likelihood tie seed |
| --- | ---: | ---: | ---: | ---: |
| Original attempt | 718128 | 718129 | 718130 | 718131 |
| Reserved retry | 718128 | 718536 | 718537 | 718538 |

```shell
dotnet run --file bayesian/samples/Simulations/Simulations.cs -c Release -- --retry short 718129
dotnet fsi --exec bayesian/samples/Simulations/Simulations.fsx --replay short 718536
```

These two commands reproduce the same retry. The command line reserves one retry per original fit. Repeating
the command selects that same attempt. A failed original stays in its own denominator, even when the retry
succeeds. See the [schedule tests](../../test/Axiotypic.Statistics.Bayesian.Tests/Samples/SimulationScheduleTests.cs).
