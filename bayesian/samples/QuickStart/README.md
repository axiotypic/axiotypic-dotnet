# Estimate success rates for eight groups

One group has four successes in five trials. Another has 62 in 110 trials. The model uses all eight groups to estimate
how much their rates differ. Compare `rate[7]` with 4/5 and `rate[3]` with 62/110. The smaller group borrows more
information from the others.

The next three rows answer different questions. `zeroRate` describes a group with an average effect on the log odds.
`newRate` predicts the rate for one new group. `populationRate` averages over many possible groups. See
[GroupPrediction.cs](GroupPrediction.cs) for the C# calculation.

## Which trials are we averaging over?

`studyRate` weights the eight fitted rates by their shares of the 296 study trials. Now plan 200 trials, with
60 in group 2, 40 in group 4 and 100 in groups we have yet to observe. The last four rows compare two ways of
placing those 100 trials. Both use the same fitted draws and the same counts.

| Where the 100 trials go | Probability per trial | Expected successes out of 200 | Central 90% interval for expected successes |
| --- | --- | ---: | ---: |
| Spread over many new groups | `planRate` | `planCount` ≈ 78 | 57 to 97 |
| Together in one new group | `oneGroupRate` | `oneGroupCount` ≈ 78 | 44 to 106 |

For the first row, integrate over possible new groups within each draw. For the second, all 100 trials share one
fresh group effect. The means are close, but uncertainty about that one group widens the interval. Both intervals
describe an expected count. Predicting the observed count would also require simulating the trials.

The [C#](ReferencePopulation.cs) and [F#](ReferencePopulation.fs) calculations first weight cells by trial count.
In the [two-draw example](../../src/Axiotypic.Bayesian/README.md#average-over-a-reference-population), the two
results are 0.65 and 0.35. Equal draw weights give 0.5. Posterior weights of 3 and 1 give 0.575.

## Read the output

Each table shows a central 90% interval, except the last. The last digit of a mean has about the size of its Monte Carlo
error, `mcse`. For the rows of the first table, look for an `rhat` close to 1. This is the rank-normalized R-hat, which
can show that the chains differ in spread even when they have the same mean. `ess bulk` and `ess tail` are effective
sample sizes. They estimate how many independent draws would be as precise, for the center and for the ends of the
distribution. A dash marks each rank diagnostic that is unavailable after the update.

If a sampling check finds a problem, a warning appears above the first table.

The last table is for `allOrNone`, the probability of zero or ten successes in a new group of ten. It shows the shortest
interval that covers at least 90% of the posterior weight.

## Run the sample

From the repository root, run [QuickStart.cs](QuickStart.cs) or [QuickStart.fsx](QuickStart.fsx) with the .NET SDK.
Both commands build the local libraries as needed.

```shell
dotnet run --file bayesian/samples/QuickStart/QuickStart.cs -c Release --
dotnet fsi --exec bayesian/samples/QuickStart/QuickStart.fsx
```

On macOS and Linux, you can also run `./bayesian/samples/QuickStart/QuickStart.cs` or
`./bayesian/samples/QuickStart/QuickStart.fsx` directly.
