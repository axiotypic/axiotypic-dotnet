# Axiotypic.Statistics.Bayesian.Plot

Check how a sampler explored a model, summarize uncertainty and compare predictions with observations. This package
brings in [Axiotypic.Statistics.Bayesian][bayesian] and [Axiotypic.Plot][plot]. If you only need the calculations,
reference the Bayesian library on its own. Version 0.25.0 and earlier do not include this plotting package.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error `AXNU0001`,
because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide][browser] shows how. The package checks do not run these figures in a browser.

Each method on `BayesPlots` returns an ordinary `Axiotypic.Plot.Figure` with a title and text description. Call
`figure.WriteSvg(stream)` to write a 640 by 480 page. For more room, use `figure.Layout` and call `WriteSvg` on the
layout. Labels use outlines from a bundled font, so the program and the reader need no installed font.
See the [C# and F# gallery][gallery] for five of these figures.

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

### Share a legend with your own layers

Each series of these figures has a key and a fixed style, so it looks the same in any grid. To add your own layer to one
of them in a grid with a [shared legend][shared], give the layer the same key, title, color and opacity, and the style
below. A line also needs the same width. Without the style, the figure fails with `InvalidData`. Earlier versions did not
need it. For example, a line for the series `observed` needs `.WithDashes(LineDashes.Dashed)` in C# or
`|> Mark.withDashes LineDashes.Dashed` in F#.

| Method | Keys and styles |
| --- | --- |
| `Rank` | `chains` solid, `limits` dashed |
| `Trace` | `trace` solid, or a disc for a chain with one draw, `divergences` square |
| `Densities` | `simulated` solid, `observed` dashed |
| `Pit` | `uniform` solid, `pit` dashed, `leading` triangle |
| `ScoreDifferences`, `ScoreDifferencesByCategory` | `original` disc, `refit` square, `warning` triangle, `mixed` diamond |

## From a model to an SVG file

The C# and F# examples below follow the same six readings. Add a reference to `Axiotypic.Statistics.Bayesian.Plot`
and run the blocks for your language in order in a console project. Both use the same .NET API. The examples create
SVG files in the working directory and replace any files with the same names.

Suppose a sensor measures a constant level with independent normal errors of standard deviation 1. Use a normal
prior with mean 0 and standard deviation 2 for the unknown level `mu`. A draw is one possible value of `mu` sampled
from its distribution given the readings, called the posterior. A chain is an ordered sequence of these draws.
The seeds make the examples reproducible.

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics.Tensors;
using Axiotypic.Plot;
using Axiotypic.Statistics;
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
Console.WriteLine(fit.CheckSampling());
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
open System.Numerics.Tensors
open Axiotypic.Plot
open Axiotypic.Statistics
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.Plot

let y = [| 0.8; 1.2; 0.5; 1.5; 0.6; 1.4 |]
let keys = [| "a"; "b"; "c"; "d"; "e"; "f" |]
let target = ObservationTarget("reading", ReadOnlySpan keys, "sensor units", "new measurement")

let sensor (sd: float) =
    let m = Model()
    let mu = m.Parameter("mu", Normal(0., 2.))
    m.Observe("reading", Normal(mu, sd), ReadOnlySpan y)
    m.IdentifyObservations(target)
    m

let model = sensor 1.
let fit = model.Sample(NutsOptions(42UL))
printfn "%O" (fit.CheckSampling())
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

- **Trace** shows each chain in time order from draw zero after warmup. Look for drift or chains that stay in
  different ranges. A divergence signals numerical trouble. The point shows the value the sampler kept for that
  step. The problem can occur elsewhere along the proposed path. To fit more panels, increase the page height
  as in the [trace example][trace].
- **Rank** sorts the pooled draws for each quantity. A chain with 70% of its draws in the lower half of the pool
  reaches 0.7 at the halfway rank. It tends to visit lower values than the other chains. All chain curves share
  a color, so use separate plots to distinguish several quantities.

For a rank plot, use at least two original chains of equal length. The default band aims to cover all chains and
all evaluated ranks together 95% of the time for one quantity. It assumes nearly independent draws. Correlation
between successive draws can make curves cross the limits more often.

With these seeds, the description in `ranks.svg` reports that one of four curves leaves the band. The traces
show similar ranges and `CheckSampling()` reports no problems. These checks answer different questions.
A crossing can happen by chance, and staying inside cannot establish convergence. Check
[R-hat and effective sample sizes][convergence]. R-hat measures agreement across chains. Effective sample size
estimates how many independent draws would give similar precision.

By default, `Rank` simulates its band on every call. Reuse a band across fits with the same numbers of chains and
draws per chain. `RankBand.Create` also accepts a cancellation token.

```csharp
var band = RankBand.Create(
    fit.Chains, fit.Draws, new Axiotypic.Numerics.RandomNumbers.Philox(0UL));
var another = BayesPlots.Rank(fit.Quantities, band);
```

```fsharp
let band =
    RankBand.Create(fit.Chains, fit.Draws, Axiotypic.Numerics.RandomNumbers.Philox 0UL)
let another = BayesPlots.Rank(fit.Quantities, band)
```

### How uncertain is the estimate?

The forest plot shows a point at the mean and a line spanning the credible interval. The six readings average 1.
The prior pulls the mean slightly toward zero. Each reading has variance 1 and the prior has variance 4. Weighting
by the reciprocals of those variances gives the exact posterior mean, (6 × 1 + 0.25 × 0) / (6 + 0.25) = 0.96.
The posterior variance is the reciprocal of the total weight, 1 / 6.25 = 0.16. The standard deviation is 0.4.

The central 95% interval in this example runs from the 2.5th to the 97.5th percentile of the draws. It describes
plausible values of the unknown level given the data and model. Here the posterior is normal, so expect endpoints
near 0.96 ± 1.96 × 0.4, or 0.18 and 1.74. The sampled values will vary a little.

The default is a central 90% interval. You can request the shortest interval instead. The summary respects the draw
weights of each quantity. The figure's description names the level, the kind and, for a central interval, the
[quantile method][intervals]. For many rows, increase the height as in the [gallery][gallery].

## Can the model reproduce the data?

At each draw of `mu`, simulate a whole new set of six readings. They share that draw of the level but each has
its own independent measurement error. Reuse these simulations to compare intervals, densities and percentiles.

```csharp
var check = model.CheckPredictions(fit, "reading", seed: 43);
var first = check.Simulations.Quantities[0];
var both = BayesPlots.Forest([fit.Quantities[0], first], new SummaryOptions(0.95))
    .WithTitle("Sensor level and a new reading")
    .WithDescription("Points show means. The lines show a 95% credible interval for mu " +
        "and a 95% prediction interval for reading[0].");
Save("prediction.svg", both);
var smoothing = new KernelDensityOptions { Bandwidth = 0.3 };
Save("densities.svg", BayesPlots.Densities(check, count: 20, options: smoothing));
Save("pit.svg", BayesPlots.Pit(check, seed: 44));
var report = check.CheckCalibration(seed: 44);
```

```fsharp
let check = model.CheckPredictions(fit, "reading", 43UL)
let first = check.Simulations.Quantities[0]
let both =
    BayesPlots.Forest([ fit.Quantities[0]; first ], SummaryOptions(0.95))
        .WithTitle("Sensor level and a new reading")
        .WithDescription(
            "Points show means. The lines show a 95% credible interval for mu "
            + "and a 95% prediction interval for reading[0]."
        )

save "prediction.svg" both
let smoothing = KernelDensityOptions(Bandwidth = Nullable 0.3)
save "densities.svg" (BayesPlots.Densities(check, count = 20, options = smoothing))
save "pit.svg" (BayesPlots.Pit(check, 44UL))
let report = check.CheckCalibration(44UL)
```

### How much can a new reading vary?

In `prediction.svg`, compare the level `mu` with a repeat of the first measurement, `reading[0]`. Both means are
near 0.96. The new reading adds independent measurement noise, so the variances add. Its standard deviation is
√(0.16 + 1) ≈ 1.08. Expect a much wider 95% prediction interval, roughly −1.15 to 3.07.

### Do the simulated data sets have a similar shape?

The thick line estimates the density of the observed readings. Each thin line does the same for one simulation.
The area under a curve between two values estimates the probability of a reading in that range. If the thick curve
is consistently narrower than the thin curves, the assumed measurement error may be too large.

The estimator smooths each value into a bell curve. Wider bells give a smoother estimate. With only six readings
the shape can depend heavily on this width, called the bandwidth. Here the same bandwidth of 0.3 sensor units
applies to every curve. By default, the estimator selects a width separately for each data set and skips constant
samples. The figure description counts the omissions.

By default, `Densities` examines up to 50 simulated data sets, taking draws in turn from each chain. For weighted
draws, resample before generating simulations. Keep the simulated responses when making the predictive check.
The limit of 20 above applies only to the densities. The forest and percentile plots use all the simulations.

### Where does each reading fall among its predictions?

For each reading, find the fraction of its simulated values at or below it. This fraction estimates its
probability integral transform (PIT). A value near zero means an unusually low reading. For a count, take the
fraction strictly below and add a random fraction of the ties. Both calculations respect the simulation weights.

The step curve shows the fraction of PIT values at or below each threshold. At 0.5 in `pit.svg` its height is
0.5 because three readings fell below their predicted medians. The first step is near 0.33 and the last near
0.70. All six readings lie near the middle of their predictive distributions. That can happen when the model
predicts too much variation. The diagonal shows what to expect from uniformly distributed values. With six
readings each step is large, even for a good model.

The test adjusts for the finite number of predictions before checking for uniformity. The points mark the
original PIT values of up to three observations with the largest positive contributions to the test. Use
`report.LeadingObservations` to identify them. A marked point alone is no reason to discard a reading.

### What if we had left each reading out?

The same readings helped fit the model, which can pull their PIT values toward the middle. A
[leave-one-out check][loo-pit] estimates where each reading would fall if we had fitted the model without it.
`LooPit` changes how much weight each draw gets for each reading. The likelihoods and simulations must match
by chain, draw and observation. Keep that order when copying the simulations into a three-dimensional array.

```csharp
var likelihood = model.LogLikelihood(fit, "reading");
var draws = fit.Chains * fit.Draws;
var samples = new TensorSpan<double>(new double[draws * y.Length], [fit.Chains, fit.Draws, y.Length]);
check.Simulations["reading"].CopyDrawsTo(samples);
var values = likelihood.LooPit(samples);
var heldOut = values.CheckCalibration(draws, seed: 44);
Save("loo-pit.svg", BayesPlots.Pit(values, draws, seed: 44));
```

```fsharp
let likelihood = model.LogLikelihood(fit, "reading")
let draws = fit.Chains * fit.Draws

let looValues () =
    let shape = ReadOnlySpan [| nativeint fit.Chains; nativeint fit.Draws; nativeint y.Length |]
    let buffer = Array.zeroCreate<float> (draws * y.Length)
    let samples = TensorSpan<float>(buffer, shape)
    check.Simulations["reading"].CopyDrawsTo(samples)
    likelihood.LooPit(ReadOnlyTensorSpan<float>(buffer, shape))

let values = looValues ()
let heldOut = values.CheckCalibration(draws, 44UL)
save "loo-pit.svg" (BayesPlots.Pit(values, draws, 44UL))
```

Here `draws` counts predictions **per reading** across all chains. For continuous readings, use the same seed for
the report and plot so they highlight the same observations. For counts, supply both with the exact uniform random
numbers used for `LooPit`, in the same order.

In `loo-pit.svg` the steps now run from about 0.30 to 0.73. The model still seems to predict more variation
than we see, so we will try a smaller measurement error.

Check `heldOut.ParetoWarnings` separately. A high Pareto k means a few draws may carry so much weight that the
leave-one-out estimate is unreliable. The plot description counts these warnings. The points mark contributions
to the uniformity test, so a reading with a warning may have no marker.

## Which model predicts better?

Compare the original model with a second one that assumes a measurement standard deviation of 0.5. Leave-one-out
cross-validation (LOO) estimates how well each model predicts each reading when that reading is held out. Both
models use the same observation keys, measurement scale and prediction task.

```csharp
var other = Sensor(0.5);
var otherFit = other.Sample(new NutsOptions(45));
var baseline = likelihood.Loo();
var candidate = other.LogLikelihood(otherFit, "reading").Loo();
var ranking = ModelRanking.Create(new Dictionary<string, PredictiveScore>
{
    ["SD 1"] = baseline,
    ["SD 0.5"] = candidate
});
Console.WriteLine(ranking);
Save("ranking.svg", BayesPlots.Compare(ranking));
```

```fsharp
let other = sensor 0.5
let otherFit = other.Sample(NutsOptions(45UL))
let baseline = likelihood.Loo()
let candidate = other.LogLikelihood(otherFit, "reading").Loo()
let ranking = ModelRanking.Create(dict [ "SD 1", baseline; "SD 0.5", candidate ])
printfn "%O" ranking
save "ranking.svg" (BayesPlots.Compare(ranking))
```

Expected log predictive density (ELPD) rewards models that give higher probability or density to held-out data.
The title uses PSIS-LOO for Pareto-smoothed importance sampling, the method used to approximate leave-one-out
prediction by reweighting draws. The plot subtracts the highest estimated total ELPD from each model's total.
Here SD 0.5 comes first, at zero. SD 1 scores about 2.46 natural log units (nats) lower, so its point is near −2.46.

Each line extends one paired standard error in each direction. This error measures how uncertain the total
difference is. Pair the scores for the same reading, take their differences and multiply the sample standard
deviation of those differences by √6. For SD 1 the result is about 0.43, so the line runs from about −2.89 to
−2.03. The best model is compared with itself, so its line has zero length.

This calculation treats the readings as independent units. A single unit gives no standard error. The line
describes uncertainty in the score difference. It gives no probability that a model is best. Check both fits
and read the score warnings before interpreting the order, especially with so few readings.

SD 0.5 ranks first, but `ranking.HasClearBest` is `false`. The library's rule of thumb requires the lead over
each alternative to exceed both 4 nats and twice the paired standard error. Here 2.46 nats exceeds twice 0.43
but falls short of 4. With only six readings, the standard error itself can be unreliable.

## Which units favor the candidate?

Suppose the readings were taken one second apart, alternating between two sensors. Join each predictor to the
scores by observation key. Supply exactly the same keys, including case. The dictionaries can be in any order.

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

In this example, all six points lie above zero in both plots. The candidate gains the most on the first two
readings. These are closest to the sample mean, where the narrower model concentrates more of its probability.

For a unit with several observations, such as a participant with multiple visits, specify how to summarize the
predictor. For example, pass `comparison.ByUnit(ages, values => values.Average())` in C# or
`comparison.ByUnit<float>(ages, fun values -> Seq.average values)` in F#. Supply `"mean over visits"` as the final
argument to the plotting method to label that calculation.

Points can overlap. Keep the table with the plot so readers can look up each key, both scores and both diagnostics.
The [batch examples][batches] use the same table for two views.

For an exact refit, fit the model again without the unit being scored. The legend flags a replacement score or an
unresolved warning on either model. A pair can have both. Each status has the same marker in every figure:

| Marker | Legend | Meaning |
| --- | --- | --- |
| Disc | Original score, or no legend when every score is original | Neither model has a refit or a warning |
| Square | Exact refit | At least one score comes from an exact refit, and neither has a warning |
| Triangle | Unresolved warning | At least one score has a warning, and neither comes from an exact refit |
| Diamond | Refit and warning | The pair has both |

If a refit failed, the original score keeps its warning. Read the refit report to see whether anyone attempted a refit.
Check `IsExactRefit` to identify replacement scores.

[shared]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#arrange-panels-in-a-grid
[bayesian]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian/README.md
[plot]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md
[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app
[intervals]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Posterior-draws.md#compare-intervals-from-different-operations
[gallery]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Gallery/README.md
[trace]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/ChainPredictions/README.md
[batches]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/BatchPlots/README.md
[convergence]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Convergence.md
[loo-pit]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Held-out-data.md#check-calibration-with-loo
