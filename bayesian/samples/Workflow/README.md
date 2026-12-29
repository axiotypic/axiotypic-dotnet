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

## Compare the two assignments

Read `original` and `balanced` separately. Each fit has a table of sampling diagnostics. Compare the `Prior`
and `Posterior` rows in the next table to see how the predictions change after the fit.

For the common rate, set a tolerance of 0.002 in probability units for the Monte Carlo standard error of the
mean. The sampling check passes and the mean meets that tolerance. With the original labels, fewer than 1% of
posterior replications reach the observed spread or the observed gap in each separate check. Estimating a mean
precisely cannot fix a missing difference between processes.

1. **Check the fit.** The separate-rate pilot limits each trajectory to one step. See how often it reaches
   that limit. The program keeps the failed attempt visible and withholds its predictions and score. The next
   fit uses a fresh model, a larger depth limit and a different seed.
2. **Check the predictions.** `Spread` counts the share of simulations with at least the observed spread.
   `Gap high` and `Gap low` give the shares with an absolute gap at least as large and at most as large as the
   observed gap. Both include ties. With the original labels, the varying and separate rates both reproduce the
   spread. Only separate rates routinely reproduce the gap of 4.4. With balanced labels every gap reaches zero,
   but only about 3% of posterior simulations from the varying model tie at zero. The lower tail counts those ties.
   For batch 01, compare its one success with each model's 90% predictive interval. The probability integral
   transform (PIT) places it between the shares of replications with zero and with at most one success. The
   program uses the model seed plus four to pick a point in this step. These are checks on the training data.
3. **Estimate the difference.** `Expected B-A` gives the posterior mean of the signed difference
   in expected successes, B minus A. The two models that ignore the labels give zero by construction. The
   separate rates give about 4.23 with the original labels and about zero with the balanced labels.
4. **Compare predictions of held-out batches.** A positive change in expected log predictive density (ELPD)
   favors the first model named in the subtraction. Separate minus varying changes from about +11 to −11.
   The paired standard error measures variation across the 20 batches within one assignment. Never pair the
   two assignments. The final line lists eligible candidates without choosing weights.

The batch tables keep the fixture order. Each row joins the process and count by batch key and shows both
log scores, their difference and the two Pareto k values. For example, compare the four rows with five successes
under the original labels. Equal counts can hide a swap of batch keys. The comparison checks both.

The optional [paired score plots](../BatchPlots/README.md) show which batches drive the reversal. Inspect the same
differences by known process and by observed count. The programs above work without the plotting library.

[Independent checks](../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/ReferenceValues/README.md#workflow)
give the exact beta calculations, numerical integration and allowances for sampling error.

## How much does one batch change the answer?

Read the `Omit` column in the influence table for the separate model. Batches 09 and 11 each have five successes. The programs
remove one batch at a time and estimate the same quantity in each fit, the expected number of successes in ten
trials of B minus that for A. The table reports **omitted minus full**. A positive change means the omitted
batch pulled the full estimate down.

With the original labels, batch 09 belongs to A. Removing it lowers A's posterior mean probability from
30/104 to 25/94 and leaves B at 74/104. Removing batch 11 from B raises B's probability to 69/94 and leaves
A at 30/104. Both deletions increase the difference by about 0.225. With balanced labels each process starts
at 52/104. Dropping either batch leaves the affected process at 47/94, so the exact change is zero.

These estimates come from Linux x64. The Arm64 runtime under emulation on Linux gives the same digits. On another
system the [last digits can differ](../BatchPlots/README.md#read-the-table-first).

| Labels | Batch | Original Pareto k | Full mean | Omitted mean | Change |
| --- | --- | ---: | ---: | ---: | ---: |
| Original | 09 | 0.1667 | 4.22801 | 4.45762 | +0.22961 |
| Original | 11 | 0.2455 | 4.22801 | 4.45366 | +0.22565 |
| Balanced | 09 | 0.1341 | 0.00896 | −0.01013 | −0.01909 |
| Balanced | 11 | −0.0191 | 0.00896 | 0.00047 | −0.00849 |

Both programs add the original row position to 7150, giving seeds 7158 and 7160. They reuse those seeds
across assignments to isolate the label change. No selected row has a warning. Pareto k assesses the accuracy
of the approximate score. It cannot tell you how much the batch changes the process contrast.

`InfluenceTarget` names the calculation and its units. Batch keys select rows for deletion. The two laws use
`split.Training` and `split.HeldOut` to select process labels. Both processes must remain represented in training.
The groups used to display predictive checks do not determine which rows to remove.

Read `Attempt.Check` and `Attempt.Failure` for an unsuccessful refit. A missing estimate stays unavailable.
The report retains the original score and its warning even when a refit succeeds.

## Trace an expected response

The [ChainPredictions sample](../ChainPredictions/README.md) uses a fixed record from two chains. Follow one
divergent transition from the table to its point in the plot.
