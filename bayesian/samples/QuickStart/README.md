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
| Together in one new group | `oneGroupRate` | `oneGroupCount` ≈ 78 | 43 to 107 |

For the first row, integrate over possible new groups within each draw. For the second, all 100 trials share one
fresh group effect. The means are close, but uncertainty about that one group widens the interval. Both intervals
describe an expected count. Predicting the observed count would also require simulating the trials.

The [C#](ReferencePopulation.cs) and [F#](ReferencePopulation.fs) calculations first weight cells by trial count.
In the [two-draw example](../../src/Axiotypic.Bayesian/README.md#average-over-a-reference-population), the two
results are 0.65 and 0.35. Equal draw weights give 0.5. Posterior weights of 3 and 1 give 0.575.

The first table puts estimates from the fit and both updates together at four decimal places. The 5% and 95%
columns give the limits of a central 90% interval. ESS means effective sample size. The center, tails and mean of a
distribution can each have a different ESS. The R-hat column uses ranks to compare chains. An update has no rank
diagnostics, so its R-hat and bulk and tail ESS appear as `NaN`. It still has an ESS for the mean.

To see the fit alone, use `page.Write(fit.Summary())` in either language. The standard summary uses the Monte Carlo
error to choose how many digits to show.

The next table compares the probability of zero or ten successes in a new group of ten before and after fitting.
The last table shows the shortest interval covering at least 90% of the posterior weight for this probability,
`allOrNone`. A dash marks each rank diagnostic that is unavailable after the update.

## Run the sample

From the repository root, run [QuickStart.cs](QuickStart.cs) or [QuickStart.fsx](QuickStart.fsx) with the .NET SDK.
Both commands build the local libraries as needed.

```shell
dotnet run --file bayesian/samples/QuickStart/QuickStart.cs -c Release --
dotnet fsi --exec bayesian/samples/QuickStart/QuickStart.fsx
```

On macOS and Linux, you can also run `./bayesian/samples/QuickStart/QuickStart.cs` or
`./bayesian/samples/QuickStart/QuickStart.fsx` directly.
