# Which batches explain the change in score?

The [C#](BatchPlots.cs) and [F#](BatchPlots.fsx) programs repeat two fits from the
[batch comparison](../Workflow/README.md) with the same priors, seeds and [20 batches](../Workflow/Batches.csv).
They compare a varying rate across batches with separate rates for processes A and B.

## Run the sample

Run either command from the repository root with the SDK in `global.json`. Both build the local libraries as needed.

```shell
dotnet run --file bayesian/samples/BatchPlots/BatchPlots.cs -c Release --
dotnet fsi --exec bayesian/samples/BatchPlots/BatchPlots.fsx
```

Each program writes two CSV tables and four SVG figures to `artifacts/batches`. To use another directory, pass
its path after `--` in the C# command or after the script name in the F# command.

## Read the table first

Open `original.csv` and `balanced.csv` in the output directory. Each row gives the batch key, process, count,
two leave-one-out log scores, their difference and each model's Pareto k. The programs write these tables before
drawing the figures. Join on the batch key. Four batches have five successes, and their points overlap.

The difference in expected log predictive density (ELPD) is **separate minus varying**, in nats per batch.
Positive values favor separate rates. The table shows selected rows from one run on Linux x64, rounded to three
decimals. Your last digits may differ, for the reasons given below the table.

| Batch | Successes | Original process | Difference | Balanced process | Difference |
| --- | ---: | --- | ---: | --- | ---: |
| 01 | 1 | A | +0.712 | A | −2.172 |
| 09 | 5 | A | −0.481 | A | +0.648 |
| 10 | 5 | A | −0.481 | B | +0.648 |
| 11 | 5 | B | −0.474 | B | +0.648 |
| 12 | 5 | B | −0.474 | A | +0.648 |
| 20 | 9 | B | +0.704 | A | −2.192 |

Sum the 20 differences **within** each assignment. The original labels give +10.98 nats in the same run. Sixteen
batches favor separate rates. All four exceptions have five successes. Balancing the labels reverses the
total to −10.87 nats. The four batches with one or nine successes now cost separate rates 8.72 nats
between them. Changing labels changes what we know about a new batch, so keep the comparisons separate.

The last digits depend on the system. A rounding difference in the last bit of one calculation can change every
later draw of a chain. On Windows x64 the totals were +10.97 and −11.00. On Linux x64 with
`DOTNET_EnableHWIntrinsic=0`, batch 01 gives +0.706 and batch 20 gives +0.710 under the original labels, and both
totals stay the same to two decimals. The Arm64 runtime, run on Linux under emulation, gives the numbers in the table
and the same totals. The [reference totals](../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/WorkflowReferenceTests.cs),
calculated without sampling, are +10.976 and −10.934. Changing the seeds moves the totals by about 0.05 and 0.09 nats,
the [standard deviations between runs](../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/ReferenceValues/README.md#simulation-allowances).

## Inspect the figures

The `-process.svg` files use the process known before prediction. Under the original labels, separate rates
help predict most batches in both A and B. With balanced labels, the same process can produce both extremes.

![Under the original labels, both processes have most batches above zero.](images/original-process.png)

![With balanced labels, each process includes batches that lose more than two nats.](images/balanced-process.png)

The `-count.svg` files use the observed number of successes to explain the result after prediction. This
count would be unknown for a new batch. The plots keep all 20 points at their original coordinates.

![With the original labels, only the batches with five successes fall below zero.](images/original-count.png)

![With balanced labels, the largest losses occur at one and nine successes.](images/balanced-count.png)

Check each model's diagnostics before interpreting a point. These fits need no replacements. For data with
warnings, see [how the plot marks refits](../../src/Axiotypic.Statistics.Bayesian.Plot/README.md#which-units-favor-the-candidate).
