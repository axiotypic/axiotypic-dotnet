# Which batches explain the change in score?

Start with the [batch comparison](../README.md). The optional [C#](Plots.cs) and [F#](Plots.fsx) programs
repeat the varying and separate fits with the same priors, seeds and data. Run either from the repository root.

```shell
dotnet run --file bayesian/samples/Workflow/Plots/Plots.cs -c Release -- artifacts/batches
dotnet fsi --exec bayesian/samples/Workflow/Plots/Plots.fsx artifacts/batches
```

## Read the table first

Open `original.csv` and `balanced.csv` in the output directory. Each row gives the batch key, process, count,
two leave-one-out log scores, their difference and each model's Pareto k. The programs write these tables before
drawing the figures. Join on the batch key. Four batches have five successes, and their points overlap.

The difference in expected log predictive density (ELPD) is **separate minus varying**, in nats per batch.
Positive values favor separate rates. Here are selected rows, rounded to three decimals.

| Batch | Successes | Original process | Difference | Balanced process | Difference |
| --- | ---: | --- | ---: | --- | ---: |
| 01 | 1 | A | +0.707 | A | −2.186 |
| 09 | 5 | A | −0.481 | A | +0.645 |
| 10 | 5 | A | −0.481 | B | +0.646 |
| 11 | 5 | B | −0.472 | B | +0.646 |
| 12 | 5 | B | −0.472 | A | +0.645 |
| 20 | 9 | B | +0.707 | A | −2.204 |

Sum the 20 differences **within** each assignment. The original labels give about +10.97 nats. Sixteen
batches favor separate rates. All four exceptions have five successes. Balancing the labels reverses the
total to about −11.00 nats. The four batches with one or nine successes now cost separate rates about
8.77 nats between them. Changing labels changes what we know about a new batch, so keep the comparisons separate.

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
warnings, see [how the plot marks refits](../../../src/Axiotypic.Bayesian.Plot/README.md#which-units-favor-the-candidate).
