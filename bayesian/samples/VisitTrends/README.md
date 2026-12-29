# Predict a new participant's visits on different days

Run either the [C# file-based app](VisitTrends.cs) or the [F# script](VisitTrends.fsx) from the repository root.

```sh
dotnet run --file bayesian/samples/VisitTrends/VisitTrends.cs -c Release --
dotnet fsi --warnaserror+ --exec bayesian/samples/VisitTrends/VisitTrends.fsx
```

Each of six participants gives two readings, two days apart. The first six rows contain the initial visits and
the next six contain the return visits. Each fold excludes both visits of two participants. The three training
fits give six joint scores, one per participant. Each table row identifies the participant and the fold that held
them out. The joint log score measures how well the fit predicted both readings together.

## Fit the trend using the training rows

The population level and the daily slope have independent standard normal priors. Participant effects have
standard deviation 0.6 and visit noise has standard deviation 1. In each fold, center the days on the mean day
of the eight training visits. The centers for folds 10, 20 and 30 are 5.5, 4.5 and 3.5. Using the full study's
center of 4.5 in every fold would also change where the prior on the level applies.

At each posterior draw, use the two original indices in `unit.Rows` to look up the visit days. Subtract the training
center and evaluate the trend at each day. Pass the means in that order to `unit.NormalLogDensity`, which integrates
one fresh intercept shared by both visits. Each participant gets a separate intercept, even within the same fold.
See [GroupFolds](../GroupFolds/README.md) for the case with a common mean.

## Check the scores without sampling

For a training pair, let `t` be the midpoint of its days minus the training center, `m` its average reading and
`d` half the second reading minus half the first. Conditional on the level and slope, `m` has variance
`s = 0.6² + 1/2` and `d` estimates the slope with variance 1/2. The shared intercept cancels from `d`.

The four training midpoints sum to zero after centering, so the posterior level and slope are independent.
Each sum below runs over the four training participants.

| Parameter | Posterior variance | Posterior mean |
| --- | --- | --- |
| Level | A = 1 / (1 + 4/s) | A × sum(m) / s |
| Slope | B = 1 / (1 + sum(t²)/s + 8) | B × (sum(t × m)/s + 2 × sum(d)) |

For the two held-out days, subtract the training center to get `a` and `b`. Evaluate the posterior mean trend
at each. The joint predictive covariance has diagonal entries `1.36 + A + B × a²` and `1.36 + A + B × b²`.
The off-diagonal entry is `0.36 + A + B × a × b`. Giving each visit its own fresh intercept loses the 0.36.

The [sample test](../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/VisitTrendTests.cs) evaluates the bivariate normal
density directly. For participant 0 the exact log density is −2.93449. Using independent intercepts gives −3.02277.
The test allows 0.06 log units for Monte Carlo error in each of the six scores. Seeds 72110 through 72112 give
four chains per fold with 500 warm-up steps and 2,000 retained draws per chain.
