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
| `Compare` | A `ModelRanking` | Difference from the best score, with one paired standard error each way when available |
| `ScoreDifferences` | Paired scores and a numeric predictor from `ByUnit` | Candidate score minus reference score for each held-out unit |
| `ScoreDifferencesByCategory` | Paired scores and a string predictor from `ByUnit` | The same differences at each category |
| `Trace` | A `SamplingTrace` from the original fit | [One panel per chain][trace], with points at divergent transitions |
| `Densities` | A `PredictiveCheck` with simulations | A kernel density estimate for the observations and one per simulated data set |
| `Pit` | A `PredictiveCheck` or leave-one-out PIT values | Predictive percentiles against the uniform diagonal, with points from `CheckCalibration` |

## From a model to an SVG file

The C# and F# examples below follow the same six readings. Add a reference to `Axiotypic.Statistics.Bayesian.Plot`
and run the blocks for your language in order. Both examples use the model types included with this package.

Suppose a sensor measures a constant level with independent normal errors of standard deviation 1. Use a normal
prior with mean 0 and standard deviation 2 for the unknown level `mu`. A draw is one possible value of `mu` sampled
from its distribution given the readings. A chain is an ordered sequence of these draws.

```csharp
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Axiotypic.Plot;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Plot;

double[] y = [0.8, 1.2, 0.5, 1.5, 0.6, 1.4];
string[] keys = ["a", "b", "c", "d", "e", "f"];
var target = new ObservationTarget("reading", keys, "sensor units", "new measurement");

Model Sensor(double sd)
{
    var m = new Model();
    var mu = m.Parameter("mu", new Normal(0, 2));
    m.Observe("reading", new Normal(mu, sd), y);
    m.IdentifyObservations(target);
    return m;
}

var model = Sensor(1);
var fit = model.Sample(new NutsOptions(42));
var trace = BayesPlots.Trace(fit.Trace(fit.Quantities[0]));
var ranks = BayesPlots.Rank(fit.Quantities);
var intervals = BayesPlots.Forest(fit.Quantities, new SummaryOptions(0.95));

void Save(string path, Figure figure)
{
    using var file = File.Create(path);
    figure.WriteSvg(file);
}

Save("trace.svg", trace);
Save("ranks.svg", ranks);
Save("intervals.svg", intervals);
```

```fsharp
open System
open System.IO
open Axiotypic.Plot
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.Plot

let y = [| 0.8; 1.2; 0.5; 1.5; 0.6; 1.4 |]
let keys = [| "a"; "b"; "c"; "d"; "e"; "f" |]
let target = ObservationTarget("reading", keys, "sensor units", "new measurement")

let sensor (sd: float) =
    let m = Model()
    let mu = m.Parameter("mu", Normal(0., 2.))
    m.Observe("reading", Normal(mu, sd), y)
    m.IdentifyObservations(target)
    m

let model = sensor 1.
let fit = model.Sample(NutsOptions(42UL))
let trace = BayesPlots.Trace(fit.Trace(fit.Quantities[0]))
let ranks = BayesPlots.Rank(fit.Quantities)
let intervals = BayesPlots.Forest(fit.Quantities, SummaryOptions(0.95))

let save (path: string) (figure: Figure) =
    use file = File.Create path
    figure.WriteSvg(file)

save "trace.svg" trace
save "ranks.svg" ranks
save "intervals.svg" intervals
```

The keys identify the readings so we can join scores to predictors later. Here `mu` is the only quantity. For a
vector, `Quantities` has one entry per element. Choose entries in the order you want to see them.

### Did the chains explore similar values?

- **Trace** shows the retained draws in time order with one panel per chain, starting at draw zero after warmup.
  Look for drift or chains that stay in different ranges. A divergence marker identifies a transition where the
  numerical calculation became unreliable. The description also reports the sampling checks for the fit.
- **Rank** pools the draws for one quantity at a time and orders them from smallest to largest. If a chain has
  70% of its draws in the lower half of the pooled values, its curve passes through (0.5, 0.7). That chain tends to
  visit lower values than the others.

Use at least two original chains of equal length. The default band aims to cover all chains and all evaluated ranks
together 95% of the time for one quantity. It assumes nearly independent draws. Correlation between successive draws
can make curves cross the limits more often. Staying inside cannot establish convergence. Check [R-hat and effective
sample sizes][convergence]. R-hat checks agreement across chains. Effective sample size estimates how many independent
draws would give similar precision.

By default, `Rank` simulates its band on every call. Reuse a band across fits with the same numbers of chains and
draws per chain. `RankBand.Create` also accepts a cancellation token.

```csharp
var band = Axiotypic.Statistics.RankBand.Create(
    fit.Chains, fit.Draws, new Axiotypic.Numerics.RandomNumbers.Philox(0UL));
var another = BayesPlots.Rank(fit.Quantities, band);
```

```fsharp
let band =
    Axiotypic.Statistics.RankBand.Create(fit.Chains, fit.Draws, Axiotypic.Numerics.RandomNumbers.Philox 0UL)
let another = BayesPlots.Rank(fit.Quantities, band)
```

### How uncertain is the estimate?

The forest plot shows a point at the mean and a line spanning the credible interval. The six readings average 1.
The prior pulls the mean slightly toward zero. Each reading has variance 1 and the prior has variance 4. Weighting
by the reciprocals of those variances gives the exact posterior mean, (6 × 1 + 0.25 × 0) / (6 + 0.25) = 0.96.
The point should be close to 0.96.

The central 95% interval in this example runs from the 2.5th to the 97.5th percentile of the draws. It describes
plausible values of the unknown level given the data and model. A new reading also includes measurement noise.

The default is a central 90% interval. You can request the shortest interval instead. The summary respects the draw
weights of each quantity. For many rows, increase the height as in the [gallery][gallery].

## Can the model reproduce the data?

A predictive check simulates a whole new set of six readings at each draw of `mu`. Use the same simulations for
both plots.

```csharp
var check = model.CheckPredictions(fit, "reading", seed: 43);
Save("densities.svg", BayesPlots.Densities(check, count: 20));
Save("pit.svg", BayesPlots.Pit(check, seed: 44));
var report = check.CheckCalibration(seed: 44);
```

```fsharp
let check = model.CheckPredictions(fit, "reading", 43UL)
save "densities.svg" (BayesPlots.Densities(check, count = 20))
save "pit.svg" (BayesPlots.Pit(check, 44UL))
let report = check.CheckCalibration(44UL)
```

### Compare the shapes

The thick line estimates the density of the observed readings. Each thin line does the same for one simulation.
The area under a curve between two values estimates the probability of a reading in that range. If the thick curve
is consistently narrower than the thin curves, the assumed measurement error may be too large.

The estimator smooths each value into a bell curve. Wider bells give a smoother estimate. With only six readings
the shape can depend heavily on this width, called the bandwidth. Set `KernelDensityOptions.Bandwidth` to compare all
the curves at one width. Without a fixed bandwidth, a constant sample gives no curve. The description counts these
omissions.

By default, `Densities` examines up to 50 simulated data sets, taking draws in turn from each chain. For weighted
draws, resample before generating simulations. Both plots need the simulated responses, so keep them when making
the predictive check.

### Read a probability integral transform (PIT) plot

For each reading, find the fraction of its simulated values at or below it. This fraction is its PIT value. A value
near zero means an unusually low reading. For a count, take the fraction strictly below and add a random fraction
of the ties. Both calculations respect the simulation weights.

The step curve shows how many PIT values are at or below each threshold, as a share of all readings. For example,
a height of 0.5 at 0.2 means that half the readings fell in the lowest fifth of their predictions. The diagonal
shows what to expect from uniformly distributed values. With six readings the steps are large, even for a good model.

The calibration test adjusts for the finite number of predictions. The points mark the original PIT values of up to
three observations contributing most to the test. Use `report.LeadingObservations` to identify them. A marked point
alone is no reason to discard a reading.

This check uses the same readings for fitting and checking. For a [leave-one-out check][loo-pit], each reading is
compared with a prediction that estimates what the model would have said without that reading. Pass the total
number of predictions per reading across chains to `Pit`. For counts, reuse the uniform random numbers given to
`LooPit`, in the same order. Investigate Pareto k warnings because the approximation can be unreliable for those rows.

## Which model predicts better?

Compare the original model with a second one that assumes a measurement standard deviation of 0.5. Leave-one-out
cross-validation (LOO) estimates how well each model predicts each reading when that reading is held out. Both
models use the same observation keys, measurement scale and prediction task.

```csharp
var other = Sensor(0.5);
var otherFit = other.Sample(new NutsOptions(45));
var baseline = model.LogLikelihood(fit, "reading").Loo();
var candidate = other.LogLikelihood(otherFit, "reading").Loo();
var ranking = ModelRanking.Create(new Dictionary<string, PredictiveScore>
{
    ["SD 1"] = baseline,
    ["SD 0.5"] = candidate
});
Save("ranking.svg", BayesPlots.Compare(ranking));
```

```fsharp
let other = sensor 0.5
let otherFit = other.Sample(NutsOptions(45UL))
let baseline = model.LogLikelihood(fit, "reading").Loo()
let candidate = other.LogLikelihood(otherFit, "reading").Loo()
let ranking = ModelRanking.Create(dict [ "SD 1", baseline; "SD 0.5", candidate ])
save "ranking.svg" (BayesPlots.Compare(ranking))
```

Expected log predictive density (ELPD) rewards models that give higher probability or density to held-out data.
The plot subtracts the highest estimated total ELPD from each model's total. Here SD 0.5 comes first, at zero.
SD 1 scores about 2.46 natural log units (nats) lower, so its point is near −2.46.

Each line extends one paired standard error in each direction. This error measures how uncertain the total
difference is, using the differences between scores for the same held-out units. A single unit gives no standard
error. Check both fits and read the score warnings before interpreting the order, especially with so few readings.

## Which units favor the candidate?

Suppose the readings were taken one second apart, alternating between two sensors. Join each predictor to the
scores by observation key. The dictionaries can be in any order.

```csharp
var comparison = ModelComparison.Compare(baseline, candidate);
var times = keys.Select((key, i) => (key, i)).ToDictionary(row => row.key, row => (double)row.i);
var sensors = keys.Select((key, i) => (key, i)).ToDictionary(row => row.key, row => row.i % 2 == 0 ? "A" : "B");
var rows = comparison.ByUnit(times);
var categories = comparison.ByUnit(sensors);
Save("times.svg", BayesPlots.ScoreDifferences(rows, "Time (s)", "reading", "SD 1", "SD 0.5"));
Save("sensors.svg", BayesPlots.ScoreDifferencesByCategory(categories, "Sensor", "reading", "SD 1", "SD 0.5"));
```

```fsharp
let comparison = ModelComparison.Compare(baseline, candidate)
let times = keys |> Array.mapi (fun i key -> key, float i) |> readOnlyDict
let sensors = keys |> Array.mapi (fun i key -> key, (if i % 2 = 0 then "A" else "B")) |> readOnlyDict
let rows = comparison.ByUnit(times)
let categories = comparison.ByUnit(sensors)
save "times.svg" (BayesPlots.ScoreDifferences(rows, "Time (s)", "reading", "SD 1", "SD 0.5"))
save "sensors.svg" (BayesPlots.ScoreDifferencesByCategory(categories, "Sensor", "reading", "SD 1", "SD 0.5"))
```

Here the zero line means that the models scored equally for one reading. A point above it favors the candidate
(SD 0.5). A point below it favors the reference (SD 1). The differences add up to the candidate's total ELPD minus
the reference total, about +2.46 here. Swapping the arguments to `ModelComparison.Compare` reverses the signs.
Changing the labels alone leaves the scores unchanged.

For a unit with several observations, such as a participant with multiple visits, specify how to summarize the
predictor. For example, pass `comparison.ByUnit(ages, values => values.Average())` in C# or
`comparison.ByUnit<float>(ages, fun values -> Seq.average values)` in F#. Supply `"mean over visits"` as the final
argument to the plotting method to label that calculation.

Points can overlap. Keep the table with the plot so readers can look up each key, both scores and both diagnostics.
The [batch examples][batches] use the same table for two views.

For an exact refit, fit the model again without the unit being scored. The legend flags a replacement score or an
unresolved warning on either model. A pair can have both. If a refit failed, the original score keeps its warning.
Read the refit report to see whether anyone attempted a refit. Check `IsExactRefit` to identify replacement scores.

[bayesian]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian/README.md
[plot]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md
[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app
[gallery]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Gallery/README.md
[trace]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/ChainPredictions/README.md
[batches]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/BatchPlots/README.md
[convergence]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Convergence.md
[loo-pit]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Held-out-data.md#check-calibration-with-loo
