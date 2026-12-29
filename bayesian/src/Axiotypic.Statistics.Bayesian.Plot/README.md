# Bayesian figures

`Axiotypic.Statistics.Bayesian.Plot` draws results from `Axiotypic.Statistics.Bayesian` and `Axiotypic.Statistics`.
Reference the [project](Axiotypic.Statistics.Bayesian.Plot.csproj) when you need a figure. The inference library has no
dependency on plotting. This project does not yet ship as a package.

Each method on `BayesPlots` returns an ordinary `Axiotypic.Plot.Figure` with a title and text description.
See the [C# and F# gallery](../../samples/Gallery/README.md) for five of these figures and how to write them as SVG.

## Choose what to draw

| Method | Input | What the figure shows |
| --- | --- | --- |
| `Rank` | Selected quantities in chain order | Each chain's fraction of draws at or below each pooled rank and the limits from `RankBand` |
| `Forest` | Selected quantities and optional `SummaryOptions` | A mean and a credible interval per row from `Summary` |
| `Compare` | A `ModelRanking` | Each model's predictive score relative to the best, with one paired standard error each way |
| `ScoreDifferences` | Paired scores and a numeric predictor from `ByUnit` | Candidate minus reference ELPD for each held-out unit |
| `ScoreDifferencesByCategory` | Paired scores and a string predictor from `ByUnit` | The same differences grouped by category |
| `Trace` | A `SamplingTrace` from the original fit | [One panel per chain](../../samples/ChainPredictions/README.md), with points at divergent transitions |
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

## Which units favor the candidate?

Compare the reference model first and the candidate second. Join the predictor by observation key with
`ModelComparison.ByUnit`. If you held out several visits together, supply a rule for combining their predictor
values and name it on the figure. For example, use the mean age across a participant's visits.

```csharp
var comparison = ModelComparison.Compare(baseline, candidate);
var rows = comparison.ByUnit(ages, values => values.Average());
var figure = BayesPlots.ScoreDifferences(rows, "Age (years)", "participant", "baseline", "candidate", "mean over visits");
```

```fsharp
let comparison = ModelComparison.Compare(baseline, candidate)
let rows = comparison.ByUnit<float>(ages, fun values -> Seq.average values)
let figure = BayesPlots.ScoreDifferences(rows, "Age (years)", "participant", "baseline", "candidate", "mean over visits")
```

Positive differences in expected log predictive density (ELPD) favor the candidate. Equal coordinates overlap.
Keep the table with the figure so readers can look up each key, both scores and both diagnostics. The
[batch examples](../../samples/BatchPlots/README.md) use the same table for two views.

The legend flags an unresolved warning or an exact replacement on either model. A pair can have both. A failed
refit keeps the warned score. Check the refit report to tell failure from a warning where no one tried a refit.
Read `IsExactRefit` to identify a replacement. A missing Pareto k alone cannot tell you that a refit succeeded.

## Read the checks

- Use two or more original chains of the same length for ranks. Importance selection loses time order. The simulated
  band applies to one quantity at a time and assumes nearly independent draws within each chain. Chains with
  autocorrelation leave it more often than its level says, even when they agree. Staying inside it does not establish
  convergence. Check R-hat and the effective sample size as well.
- The forest respects each quantity's weights and keeps the selection order. Give long selections enough height
  for a label per row. The gallery uses 1,350 units for 50 rows.
- The comparison uses the signed difference from the best model. If there is only one observation, the paired
  error is unavailable. Read the score warnings in the ranking before interpreting the differences.
- For densities, each curve uses a whole simulated data set. The default takes up to 50 draws, cycling through
  chains. Resample weighted draws before generating simulations for this comparison. A data set of equal values has no
  curve unless you set `KernelDensityOptions.Bandwidth`. The figure's description counts these data sets.
- The probability integral transform (PIT) points mark the original values for observations that contribute most
  to the calibration test after its finite simulation correction. A posterior check can reuse the training data.
  For held-out predictions, pass leave-one-out values and the number of predictions per observation. For counts,
  reuse the uniforms passed to `LooPit`. Read any Pareto warnings in the calibration report.
