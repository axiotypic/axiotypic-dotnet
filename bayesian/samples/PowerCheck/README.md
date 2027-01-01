# How often will the study find a real gain?

[StudyPlanning](../StudyPlanning/README.md) asks how many pupils a school needs to test a new lesson. This example
checks its rule for claiming a gain. Assume for this check that the school knows the standard deviation of the scores.
That one change lets us work out the chance of a claim, called **power** when the gain is real, before we simulate
any studies.

## Save the design and check the answer

Run these commands from the repository root. Choose a new private folder for each run. The files contain the assumed
truth, random seeds and any error messages. Neither program publishes them.

```shell
dotnet run --file bayesian/samples/PowerCheck/PowerCheck.cs -c Release -- run artifacts/power
dotnet fsi --exec bayesian/samples/PowerCheck/PowerCheck.fsx read artifacts/power
```

Either language can write or read. Each defines the analysis. The [F# script](PowerCheck.fsx) builds the
[C# app](PowerCheck.cs) to share the plan, simulation and file checks. Use `short` in place of `run` for six studies.
Only `run` tests the power claim.

The [plan](PowerPlan.cs) fixes the following choices before any fit.

| Choice | Value |
| --- | --- |
| Design | 63 pupils in each of two independent groups. Give the new lesson to one group and the usual lesson to the other |
| Truth | A gain of 5 points and a known score standard deviation of 10. Divide scores by 10 to work in units of one standard deviation |
| Generated data | A new difference of group averages, new lesson minus usual, from a normal distribution with mean 0.5 and variance 2/63 |
| Analysis | A normal model for the difference with the same known variance. The prior for the gain is normal with mean 0 and standard deviation 0.5 |
| Decision | Require the [sampling checks](../../Convergence.md) to pass. Claim a gain if the posterior probability of a positive gain exceeds 0.975 |
| Schedule | 4,000 studies, seed 726000, up to four studies at once. Each fit uses one worker for four chains with 500 warmup steps and 2,000 retained draws each |
| Uncertainty | A 95% Wilson interval for the share of studies that claim a gain. Count every scheduled study |
| Checks | Allow four standard errors around the exact power and at most 3% disagreement with the exact decisions on the same studies |

## Work out the answer independently

Call the observed difference *d*. Each group average has variance 1/63. The two averages are independent, so the
variance of their difference is *v* = 2/63. Under the normal model this difference tells us all the scores can tell us
about the gain.

The [normal posterior](../../../docs/power-analysis-plan.md#reference-values) has mean *kd* and variance *kv*, where
*k* = 0.5² / (0.5² + *v*). The prior pulls the estimate toward zero. A claim requires *d* above
1.959964 × √(*v* / *k*). The factor is the 97.5th percentile of a standard normal distribution. The cutoff is about
0.371, or 3.71 points on the original test. If the lesson really adds 5 points, the chance that the observed difference
exceeds that cutoff is **76.5944%**. The [reference tests][reference] also check zero gain and uncertain gains.

At power *p*, the standard error of the simulated share is √(*p*(1 − *p*) / 4000). Four standard errors allow 2.68
percentage points. An analysis that ignored the prior would give about 80.1%, outside this range. The second check
compares each decision with the cutoff above. Two mistakes in opposite directions could leave the overall rate unchanged.

In a run with seed 726000, all 4,000 fits passed. The analysis claimed a gain in 3,089 studies (77.225%, with a 95%
Wilson interval from 75.90% to 78.50%). The two decisions differed in 56 studies (1.4%). The interval describes random
error from simulating a finite number of studies. It says nothing about how well the assumptions fit a real school.

## What happens if a fit fails?

```shell
dotnet fsi --exec bayesian/samples/PowerCheck/PowerCheck.fsx interrupt artifacts/interrupted
dotnet run --file bayesian/samples/PowerCheck/PowerCheck.cs -c Release -- read artifacts/interrupted
```

The [experiment](Experiment.cs) numbers studies from zero. This demonstration runs one study at a time. It forces
study 1 to fail, cancels study 3 inside the sampler and leaves studies 4 and 5 unstarted. It then tries study 1 again
on the same data with seed 726001. This extra attempt has its own row. A real cancellation with Ctrl+C stops the run
without starting a retry.

Both completed studies claimed a gain. Among the six scheduled studies, the share could be as low as 2/6 or as high
as 6/6. The power estimate stays unresolved even if the retry succeeds. The interval runs from the lower Wilson limit
for two claims to the upper limit for six. Counting only completed fits could favor data that are easy to analyze.

## What the files verify

The program creates `plan.json` before fitting. It records the design, sampler settings and jobs in order. Each study
uses the [StudySimulation][simulation] stream for its seed, group size and index. The first number supplies the fit
seed. The rest generate the data. The sampler uses run zero and one stream per chain. Two and four chains with the
same fit seed would share the first two streams. Both execution and reload reject that overlap, including on a retry.

The [reader](PowerRecord.cs) checks each job against the plan and recounts the claims and missing answers from
`results.json`. It checks the saved bounds and interval, then regenerates the differences for the exact decisions. It
does not rerun the sampler or prove who wrote the files. Use the same version of the sample to read them. To repeat
the fits, run the experiment again in a fresh folder.

## Which parts apply to other studies?

The [batch tests][batches] compare two models on the same batches and check the simpler one by summing over possible
counts. The [tutoring tests][tutoring] compare each fit with the [Simulations sample](../Simulations/README.md) and
check that a failed fit for one model leaves the other model's results intact. Both use `StudySimulation` to assign
random numbers, limit workers and keep each study in the count. Neither needs this example's file format, decision rule
or choice of retries. Those stay in the sample.

Each new study here has new data. The [replication checks](../Replication/README.md) repeat fits on fixed data to
measure how much the computation alone varies. That variation cannot tell a school how often it will find a real gain.

[reference]: ../../test/Axiotypic.Statistics.Bayesian.Tests/StudyPlanningTests.cs
[simulation]: ../../../numerics/src/Axiotypic.Statistics/README.md#simulated-studies
[batches]: ../../test/Axiotypic.Statistics.Bayesian.Tests/BatchStudiesTests.cs
[tutoring]: ../../test/Axiotypic.Statistics.Bayesian.Tests/Samples/TutoringStudiesTests.cs
