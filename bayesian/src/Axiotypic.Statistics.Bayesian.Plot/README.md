# Axiotypic.Statistics.Bayesian.Plot

Draw results from [Axiotypic.Statistics.Bayesian][bayesian] and `Axiotypic.Statistics`. This package brings in the
inference library and [Axiotypic.Plot][plot]. The inference library has no dependency on plotting, so a program that needs
no figures does not restore Plot. Version 0.25.0 and earlier do not include this package.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error `AXNU0001`,
because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide][browser] shows how. The package checks do not run these figures in a browser.

Each method on `BayesPlots` returns an ordinary `Axiotypic.Plot.Figure` with a title and text description. Call
`figure.WriteSvg(stream)` to write SVG. The labels are outlines from a font in the packages, so the program and the reader
need no installed font. See the [C# and F# gallery][gallery] for five of these figures.

## Choose what to draw

| Method | Input | What the figure shows |
| --- | --- | --- |
| `Rank` | Selected quantities in chain order | Each chain's fraction of draws at or below each pooled rank and the limits from `RankBand` |
| `Forest` | Selected quantities and optional `SummaryOptions` | A mean and a credible interval per row from `Summary` |
| `Compare` | A `ModelRanking` | Each model's predictive score relative to the best, with one paired standard error each way |
| `ScoreDifferences` | Paired scores and a numeric predictor from `ByUnit` | Candidate minus reference ELPD for each held-out unit |
| `ScoreDifferencesByCategory` | Paired scores and a string predictor from `ByUnit` | The same differences grouped by category |
| `Trace` | A `SamplingTrace` from the original fit | [One panel per chain][trace], with points at divergent transitions |
| `Densities` | A `PredictiveCheck` with simulations | A kernel density estimate for the observations and one per simulated data set |
| `Pit` | A `PredictiveCheck` or leave-one-out PIT values | The empirical distribution against the uniform diagonal, with points from `CheckCalibration` |

For example, use the same selection to check the chains and then report the estimates. Here `fit` is a `Posterior` from
`Model.Sample`. The page is 864 units wide and 1,350 high, with labels of size 14.

```csharp
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Plot;

var effects = fit.Quantities.Where(q => q.Variable.Name == "effect").ToArray();
var ranks = BayesPlots.Rank(effects);
var intervals = BayesPlots.Forest(effects, new SummaryOptions(0.95));

using var file = File.Create("effects.svg");
intervals.Layout(new SizeD(864, 1350), Figure.DefaultTextStyle(14)).WriteSvg(file);
```

```fsharp
open System.IO
open Axiotypic.Drawing
open Axiotypic.Plot
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.Plot

let effects = fit.Quantities |> Seq.filter (fun q -> q.Variable.Name = "effect") |> Seq.toArray
let ranks = BayesPlots.Rank(effects)
let intervals = BayesPlots.Forest(effects, SummaryOptions(0.95))

use file = File.Create "effects.svg"
intervals.Layout(SizeD(864., 1350.), Figure.DefaultTextStyle 14.).WriteSvg(file)
```

`Rank` simulates its band again on each call. For 4 chains on one computer, that took about 0.1 seconds with 250 draws
per chain and 1.8 seconds with 4,000. If you draw many figures from fits of one size, create the band once and pass it.
`RankBand.Create` also takes a cancellation token, which `Rank` does not.

```csharp
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;

var band = RankBand.Create(fit.Chains, fit.Draws, new Philox(0), cancellationToken: token);
var others = BayesPlots.Rank(effects, band);
```

```fsharp
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics

let band = RankBand.Create(fit.Chains, fit.Draws, Philox 0UL, cancellationToken = token)
let others = BayesPlots.Rank(effects, band)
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
[batch examples][batches] use the same table for two views.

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

[bayesian]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian/README.md
[plot]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md
[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app
[gallery]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Gallery/README.md
[trace]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/ChainPredictions/README.md
[batches]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/BatchPlots/README.md
