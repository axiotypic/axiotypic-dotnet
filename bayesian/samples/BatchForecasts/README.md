# Replay forecasts at recorded batch cutoffs

Run the [C# file-based app](BatchForecasts.cs) or the [F# script](BatchForecasts.fsx) from the repository root.

```sh
dotnet run --file bayesian/samples/BatchForecasts/BatchForecasts.cs -c Release --
dotnet fsi --warnaserror+ --exec bayesian/samples/BatchForecasts/BatchForecasts.fsx
```

The planned batch sizes are known in advance. The pass counts become available one batch at a time.
After batches 4, 5 and 8, predict how many items will pass in each of the next two batches. Use the
recorded cutoffs to replay those decisions even after batch 11 arrives.

| Origin | Training batches | Forecast batches | Expected passes | Joint log probability |
| --- | --- | --- | --- | ---: |
| Batch 4 | 1–4 | 5 and 6 | 5 and 6 | -3.59673 |
| Batch 5 | 1–5 | 6 and 7 | 6 and 5 | -4.74162 |
| Batch 8 | 1–8 | 9 and 10 | 5.42045 and 8.43182 | -3.03605 |

These are analytic values. The three runs, `original`, `full` and `changed`, each print a table. A row gives the
origin, the method, the first and second forecast batches with their sampled means, and the joint log score. The score
is the log probability of both counts.

Batch 6 belongs to two forecast windows. Only two windows can be chosen without sharing a batch, and their training
histories still overlap. The report leaves the standard error unavailable.

## Compare updates with full refits

The first run starts with a full fit at batch 4. The forecast at batch 5 reuses those draws with updated weights.
By batch 8, the update from batch 4 includes all four intervening batches. It fails the reliability requirement
and a full refit supplies the score. Inspect `Weights`, `RefitReason`, `Check` and `IsReplacement` together.
The second run fits every history from scratch.

Each fit uses four chains, 500 warm-up steps and 2,000 retained draws per chain. Seeds 72220 through 72222
follow the three scheduled origins. This example requires the Pareto check to pass and a weight effective
sample size of at least 6,400 out of 8,000. The threshold illustrates when to refit.

The third run changes the pass count in batch 7 from 8 to 6. The entire forecast at batch 4 stays fixed.
At batch 5 the predicted counts stay fixed but the score changes. Only the fit at batch 8 can learn from
the revised count. See [ForecastOrigins](../ForecastOrigins/README.md) for consecutive origins and a
transformation fitted separately at each origin.

## Calculate the reference by hand

Use a Beta(2, 2) prior for the common pass probability. Add 2 to the training passes for `a` and 2 to the failures
for `b`. The posterior mean number of passes in a batch of size `n` is `n × a / (a + b)`.

For the next two batches let `s` be total passes and `f` total failures. Multiply the two binomial coefficients
by the following factor, where `R(x, k)` is the product of `k` consecutive numbers starting at `x`.

```text
R(a, s) × R(b, f) / R(a + b, s + f)
```

Take the log of the result. Integrating each batch separately would give −5.01560 at batch 5 because it
would discard the shared uncertainty in the pass probability. The
[sample test](../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/BatchForecastTests.cs) checks both languages against
the joint calculation and full refits. It allows 0.075 passes for each mean and 0.08 log units for each score.
