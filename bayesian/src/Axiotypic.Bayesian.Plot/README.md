# Bayesian figures

`Axiotypic.Bayesian.Plot` draws results from `Axiotypic.Bayesian` and `Axiotypic.Numerics.Statistics`.
Reference the [project](Axiotypic.Bayesian.Plot.csproj) when you need a figure. The inference library has no
dependency on plotting. This project does not yet ship as a package.

Each method on `BayesPlots` returns an ordinary `Axiotypic.Plot.Figure` with a title and text description.
See the [C# and F# gallery](../../samples/Gallery/README.md) for the five figures and how to write them as SVG.

## Choose what to draw

| Method | Input | What the figure shows |
| --- | --- | --- |
| `Rank` | Selected quantities in chain order | Each chain's fraction of draws at or below each pooled rank and the limits from `RankBand` |
| `Forest` | Selected quantities and optional `SummaryOptions` | A mean and a credible interval per row from `Summary` |
| `Compare` | A `ModelRanking` | Each model's predictive score relative to the best, with one paired standard error each way |
| `Trace` | A `SamplingTrace` from the original fit | [One panel per chain](../../samples/Workflow/README.md#trace-an-expected-response), with points at divergent transitions |
| `Densities` | A `PredictiveCheck` with simulations | A kernel density estimate for the observations and one per simulated data set |
| `Pit` | A `PredictiveCheck` or leave-one-out PIT values | The empirical distribution against the uniform diagonal, with points from `CheckCalibration` |

For example, use the same selection to check the chains and then report the estimates.

```csharp
var effects = fit.Quantities.Where(q => q.Variable.Name == "effect").ToArray();
var ranks = BayesPlots.Rank(effects);
var intervals = BayesPlots.Forest(effects, new SummaryOptions(0.95));
```

```fsharp
let effects = fit.Quantities |> Seq.filter (fun q -> q.Variable.Name = "effect") |> Seq.toArray
let ranks = BayesPlots.Rank(effects)
let intervals = BayesPlots.Forest(effects, SummaryOptions(0.95))
```

## Read the checks

- Use original chains of the same shape for ranks. Importance selection loses time order. The simulated band
  applies to one quantity at a time. Staying inside it does not establish convergence.
- The forest respects each quantity's weights and keeps the selection order. Give long selections enough height
  for a label per row. The gallery uses 1,350 units for 50 rows.
- The comparison uses the signed difference from the best model. If there is only one observation, the paired
  error is unavailable. Read the score warnings in the ranking before interpreting the differences.
- For densities, each curve uses a whole simulated data set. The default takes up to 50 draws, cycling through
  chains. Resample weighted draws before generating simulations for this comparison.
- The probability integral transform (PIT) points mark the original values for observations that contribute most
  to the calibration test after its finite simulation correction. A posterior check can reuse the training data.
  For held-out predictions, pass leave-one-out values and the number of predictions per observation. For counts,
  reuse the uniforms passed to `LooPit`. Read any Pareto warnings in the calibration report.
