# Which process will produce more successes?

From the repository root, run either version with the SDK in `global.json`.

```shell
dotnet run --file bayesian/samples/Workflow/Workflow.cs -c Release --
dotnet fsi --exec bayesian/samples/Workflow/Workflow.fsx
```

Both programs read [the same 20 invented batches](Batches.csv). Each batch has ten trials. The programs fit
three explanations for the counts, first with the original process labels and then with balanced labels. Only
the label column changes. If you publish the C# program separately, put `Batches.csv` beside the executable.

The prior check needs only spread and the two group totals. Both programs use `CheckStatistics` to keep those
values and calculate the gap afterward. The posterior check uses `CheckPredictions` because the interval and
PIT for batch 01 need its simulated counts. See the [memory measurements](../../benchmarks/PredictiveMemory/README.md)
for the same calculation with more batches.

## Read the two tables

For the common rate, set a tolerance of 0.002 in probability units for the Monte Carlo standard error of the
mean. The sampling check passes and the mean meets that tolerance. With the original labels, fewer than 1% of
posterior replications reach the observed spread or the observed gap in each separate check. Estimating a mean
precisely cannot fix a missing difference between processes.

1. **Check the fit.** The separate-rate pilot limits each trajectory to one step. See how often it reaches
   that limit. The program keeps the failed attempt visible and withholds its predictions and score. The next
   fit uses a fresh model, a larger depth limit and a different seed.
2. **Check the predictions.** The first share counts simulated datasets with at least the observed spread.
   The next two count absolute gaps at least as large and at most as large as the observed gap. Both include
   ties. With the original labels, the varying and separate rates both reproduce the spread. Only separate rates
   routinely reproduce the gap of 4.4. With balanced labels every gap reaches zero, but only about 3% of posterior
   simulations from the varying model tie at zero. The lower tail counts those ties.
   For batch 01, compare its one success with each model's 90% predictive interval. The probability integral
   transform (PIT) places it between the shares of replications with zero and with at most one success. The
   program uses the model seed plus four to pick a point in this step. These are checks on the training data.
3. **Estimate the difference.** The last prediction column gives the posterior mean of the signed difference
   in expected successes, B minus A. The two models that ignore the labels give zero by construction. The
   separate rates give about 4.23 with the original labels and about zero with the balanced labels.
4. **Compare predictions of held-out batches.** A positive change in expected log predictive density (ELPD)
   favors the first model named in the subtraction. Separate minus varying changes from about +11 to −11.
   The paired standard error measures variation across the 20 batches within one assignment. Never pair the
   two assignments. The final line lists eligible candidates without choosing weights.

The batch tables keep the fixture order. Each row joins the process and count by batch key and shows both
log scores, their difference and the two Pareto k values. For example, compare the four rows with five successes
under the original labels. Equal counts can hide a swap of batch keys. The comparison checks both.

[Independent checks](../../test/Axiotypic.Bayesian.Samples.Tests/ReferenceValues/README.md#workflow)
give the exact beta calculations, numerical integration and allowances for sampling error.
