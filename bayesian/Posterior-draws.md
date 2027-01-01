# Read the draws

A fit holds draws of every parameter and named calculation. This guide summarizes them, names their elements and writes
them to a table or a report. [Check the chains](Convergence.md) before you rely on the numbers.

## Inspect named posterior draws

```csharp
model.Deterministic("mu", spec.PredictMean(beta));
model.Deterministic("change", Contrast.Difference(design, 2, 0).Evaluate(beta));
var posterior = model.Sample(new NutsOptions(Seed: 412) { Chains = 4, Draws = 1000 });
var coefficients = posterior["beta"];
var table = coefficients.Summaries();
var slope = posterior.GetQuantity("beta", 1);
var summary = slope.Summary();
double oneDraw = coefficients.ChainValues(0)[100, 1];
var probability = posterior.Probability(row => row["beta", 1] > 0 && row["mu", 2] > 4);
```

The example uses `design`, `spec`, `beta` and `model` from the
[Gaussian regression](src/Axiotypic.Statistics.Bayesian/README.md#compile-gaussian-regression). `Model.Sample` compiles
a snapshot. You can also call `Sample` on a compiled graph. If you already have the raw result from
`NutsSampler.Sample(compiled, settings)`, call `ToPosterior()` on it to project those same draws without running the
sampler again. Custom log densities lack the names and transforms needed for this projection. Use their raw positions.

Start with `Summaries()` for a vector such as `beta`. It has one row for each coefficient. To work with one of them,
[select it](#select-one-element).

[Posterior][posterior] restores each parameter to its declared scale. `Deterministic` records an expression for
evaluation once per retained draw. Its nodes are outside the density and gradient unless separately used in a likelihood
or prior. An invalid output stops projection with the variable, chain, draw and element indices. The raw sampler still
permits inspection of the underlying positions.

Use `GetDraw(chain, draw)` or `Probability` for joint events. `Keep("beta", "mu")` shares the selected immutable buffers
and preserves their alignment. [Check the whole fit](Convergence.md) before you call it, because `CheckSampling()` cannot
see the R-hat or ESS of a variable that you dropped. Coefficient blocks retain their training schema and column labels.
Vector variables retain their declared dimension. Sampling diagnostics in `Statistics(chain)`, `Divergences`,
`MaximumDepthHits` and [`Ebfmi(chain)`](Convergence.md#check-that-the-chains-reach-the-edges) exclude warm-up.

Get a draw from the posterior before reading a scalar or a vector element. Both indexers throw
`InvalidOperationException` on `default(JointDraw)`. If a draw may be absent, use `JointDraw?` in C# or
`JointDraw option` in F# and check for a value before indexing.

```csharp
var draw = posterior.GetDraw(0, 100);
double change = draw["change"];
double coefficient = draw["beta", 1];
```

```fsharp
let draw = posterior.GetDraw(0, 100)
let change = draw["change"]
let coefficient = draw["beta", 1]
```

| Operation | Axes | Ownership |
| --- | --- | --- |
| `v.ChainValues(c)` | draw, element | Borrowed read-only view |
| `v.CopyDrawsTo(destination)` | chain, draw, element | Caller buffer |
| `v.CopyDrawsTo(element, destination)` | chain, draw | Caller buffer |
| `v.ByChain(element)` | One array per chain | Independent copies |
| `v.Draws(element)` | All draws in chain order | Independent copy |
| `q.ChainValues(c)` | draw | Borrowed read-only view |
| `q.CopyDrawsTo(destination)` | chain, draw | Caller buffer |
| `q.ByChain()` | One array per chain | Independent copies |
| `q.Draws()` | All draws in chain order | Independent copy |
| `posterior.CopyWeightsTo(destination)` | chain, draw | Caller buffer |

Here `v` is a variable, such as `posterior["beta"]`, and `q` is one element of it, such as
`posterior.GetQuantity("beta", 1)`. The view of a variable has the element axis even for a scalar. The NUTS posterior
has uniform weights summing to one. `Weights()` exports an independent flat array in the same order as `Draws()`.

## Select one element

A scalar such as `mu` has one element. A vector such as `beta` has several, so say which one you mean. This example uses
a model with the scalar `mu` and the vector `rate`, whose elements are `North` and `South`.

```csharp
var mean = fit["mu"].Summary();
var rates = fit["rate"].Summaries();

var south = fit.GetQuantity("rate", "South");
var summary = south.Summary();
var aboveHalf = south.Probability(rate => rate > 0.5);
double[] draws = south.Draws();
var figure = BayesPlots.Forest([south]);
```

```fsharp
let mean = fit["mu"].Summary()
let rates = fit["rate"].Summaries()

let south = fit.GetQuantity("rate", "South")
let summary = south.Summary()
let aboveHalf = south.Probability(fun rate -> rate > 0.5)
let draws = south.Draws()
let figure = BayesPlots.Forest [ south ]
```

- **By position.** `GetQuantity("rate", 1)` gives the second element. Positions start at 0.
- **By label.** `GetQuantity("rate", "South")` finds the element with that name. The label of a coefficient is the name
  of its design column, and the label of a group effect is the text of the group's key. The match is exact. With groups
  2, 1 and 0 in that order, the label `"2"` finds the first group and the position `2` finds the last.
- **Scalars.** `GetQuantity("mu")` needs neither.

| Problem | Exception |
| --- | --- |
| There is no variable with the name, or no element with the label | `KeyNotFoundException` |
| The position is outside the vector | `ArgumentOutOfRangeException` |
| The elements have no labels, or two of them share the label | `ArgumentException` |
| `GetQuantity("rate")` leaves out the element of a vector | `ArgumentException` |
| `fit["rate"].Summary()` leaves out the element of a vector | `InvalidOperationException` |

The last row also applies to `Draws`, `ByChain`, `Quantile`, `Probability`, `ShortestInterval` and the methods whose
names end in `Precision`. You can pass the position to them too, as in `fit["rate"].Summary(element: 1)`. To give
`ShortestInterval` only the position, name it, as in `ShortestInterval(element: 1)`. A number on its own is the level.

Up to version 0.27, these methods used element 0 of a vector if you left it out. A summary of `beta` could then describe
only the intercept. If you want element 0, write `Summary(element: 0)`. If you want the whole variable, write
`Summaries()`. A program that was compiled against an earlier version still gets element 0 until you compile it again.

Each of these methods now has several overloads, so code that passes one as a value may no longer compile, even for a
scalar. Call the method from a function of your own:

- In F#, replace `let read = fit["mu"].Draws` with `let read () = fit["mu"].Draws()`.
- In C#, replace `probabilities.Select(rate.Quantile)` with `probabilities.Select((p, i) => rate.Quantile(p, i))`. Both
  use the index of each probability as the element. For a scalar, write `probabilities.Select(p => mu.Quantile(p))`.

## Get a mean, standard deviation or median

`Summary()` gives the mean and the standard deviation with an interval and the chain diagnostics. For one number alone,
call `Mean()`, `StandardDeviation()` or `Median()` on a scalar or on a [chosen quantity](#choose-quantities). For an
element of a vector, give its position, as in `Mean(1)`. Without one, a vector throws `InvalidOperationException`.

```csharp
double mean = fit["p"].Mean();
double spread = fit["p"].StandardDeviation();
double median = fit["p"].Median();
```

```fsharp
let mean = fit["p"].Mean()
let spread = fit["p"].StandardDeviation()
let median = fit["p"].Median()
```

These methods use the weight of each draw, as `Summary()` does. For example, give the values 2 and 6 the weights 0.75
and 0.25. The mean is 0.75 × 2 + 0.25 × 6 = 3. `Draws()` returns only the values, and their plain average is 4.
`HasImportanceWeights` on a set of draws says whether you need to think about this. It is true after an
[update](Updates.md) and for predictions from updated draws. It is false after resampling, because every row then counts
equally.

- Draws that have importance weights follow slightly different rules, even if the weights are equal. The variance is the
  weighted mean of the squared deviations. Without weights, it divides their sum by one less than the number of draws.
- The weighted median is the first value at which the cumulative weight reaches one half. Without weights, the median of
  an even number of draws is halfway between the middle two.
- The methods run no checks. [Check the chains](Convergence.md) after a fit, and `UpdateDiagnostics` after an update.

## Choose a credible interval

`Summary()` gives a central 90% interval. Its `Lower` and `Upper` are the 5th and 95th percentiles. At other levels the
two tails still get equal shares of the remaining probability. Ordinary draws use linear interpolation between sorted
values. Reweighted draws use the weighted empirical distribution without interpolation.

For a skewed distribution, the shortest interval can put more of the remaining probability in one tail. Compare the
two intervals for the probability of water in the globe example, or ask for an interval for a future count.

```csharp
var central = fit["p"].Summary(level: 0.5);
var shortest = fit["p"].ShortestInterval(level: 0.5);
var hits = model.Simulate(fit, 4)["water"].ShortestInterval();
```

```fsharp
let central = fit["p"].Summary(level = 0.5)
let shortest = fit["p"].ShortestInterval(level = 0.5)
let hits = model.Simulate(fit, 4UL).["water"].ShortestInterval()
```

`ShortestInterval` also defaults to 90%. It pools the chains and finds the narrowest closed interval containing at
least the requested fraction of draws. For 50% of nine draws it needs at least five. After reweighting, it counts
normalized weight instead and skips zero weights. Both endpoints are observed values, with no interpolation. Among
equally short intervals it takes the one with the lowest `Lower`.

`CoveredMass` includes every draw tied at either endpoint. For example, if six of ten equally weighted predictions
are four hits, the shortest 50% interval is [4, 4] and covers 60%. A single interval can span a gap between modes.
A highest-density set can have separate parts.

Choose the scale before computing the interval. A nonlinear transformation such as a logarithm compresses large
values more than small ones, so a different group of draws can give the shortest interval on the new scale.

## Name the elements in a summary

A summary shows one line for each element of a parameter or a calculation. Give a `Dimension` a name for each element
to show those names. A dimension of groups shows the group keys.

```csharp
var region = new Dimension("region", ["North", "South"]);
var schoolGroups = GroupIndex.Create(Series.Create(["B", "A", "B"], name: "school"), ["A", "B"]);
var labeled = new Model();
labeled.Parameter("rate", new Normal(0, 1), region);
labeled.ParameterBy("effect", new Normal(0, 1), schoolGroups);
labeled.Parameter("other", new Normal(0, 1), new Dimension("item", 2));
var lines = labeled.SamplePrior(draws: 100, seed: 7).Summary();
// rate[North], rate[South], effect[A], effect[B], other[0], other[1]
```

- A name cannot be null, blank or repeated. `North` and `north` are two names.
- Methods such as `Summary(1)` and `Draws(1)` find an element by its position. Use `GetQuantity("rate", "South")` to
  [find it by name](#select-one-element).
- Numbers and dates in group keys have the same text in every culture. If you use a key type of your own and two keys
  give the same text, the summary shows positions for all of them.
- A saved file keeps the names and the keys.
- If a calculation has the same names as a parameter or a named calculation in it, or the same group keys, they must be
  in the same order. Another order gives an error. To change the order of the values, look them up in the new order, as
  in `x[order]`.

## Read a summary table

`fit.Summary()` prints one row per quantity. To limit the table to one variable, use `fit["rate"].Summaries()`.
The default central 90% interval runs from the 5th to the 95th percentile. The table uses the draw weights after an
update. It prints a dash for each unavailable statistic.

- `mean` and `sd` describe the draws. `mcse` estimates the Monte Carlo standard error of the mean. For example, an
  error of 0.05 calls for two decimal places in the printed mean. The row keeps the unrounded number.
- `ess bulk` and `ess tail` report effective sample sizes for the center and tails. `rhat` is the rank-normalized
  R-hat. With one chain it compares only the two halves of that chain, and a note below the table says so. If other rows
  come from a fit with several chains, a `*` marks each value from one chain. See
  [convergence and sampling precision](Convergence.md).

The result is a `SummaryTable`. It implements `IReadOnlyList<ElementSummary>`, so indexing and loops work. If you need
an array, call `ToArray()` in C# or `Seq.toArray` in F#.

## Cancel a summary table

Pass a `CancellationToken` to `Summary` on a draw set or a [selection](#choose-quantities), or to `Summaries`
on one variable. Use the token alone for a central 90% interval, or pass it after the level or options.
For one element, give its position and the level before the token. These calls run on the calling thread.

```csharp
var options = new SummaryOptions(0.8, SummaryInterval.Shortest);
var table = fit.Summary(options: options, cancellationToken: token);
var rates = fit["rate"].Summaries(0.95, token);
var chosen = fit.Quantities.Where(q => q.Variable.Name == "rate");
var selected = chosen.Summary(options, token);
var first = fit["rate"].Summary(element: 0, level: 0.95, cancellationToken: token);
```

```fsharp
let options = SummaryOptions(0.8, SummaryInterval.Shortest)
let table = fit.Summary(options = options, cancellationToken = token)
let rates = fit["rate"].Summaries(0.95, token)
let chosen = fit.Quantities |> Seq.filter (fun q -> q.Variable.Name = "rate")
let selected = chosen.Summary(options, token)
let first = fit["rate"].Summary(element = 0, level = 0.95, cancellationToken = token)
```

The call checks the token before setup, between quantities and before returning the result. For a selection, it
checks before requesting another item and disposes the iterator on cancellation. Within a large quantity it
checks between diagnostic calculations and before finding the interval. A sort, a chain calculation or an
iterator call already under way can finish. If the call observes cancellation, it throws
`OperationCanceledException` with your token. You get no partial table and can reuse the same draws and weights.

## Write results with other options

`SummaryTable`, `ModelRanking`, `CalibrationReport` and `SamplingCheck` describe themselves to the writers of
[Axiotypic.Content](../content/src/Axiotypic.Content/README.md).
`Console.WriteLine` prints them as plain text in the invariant culture. A writer can fit them to a terminal, write
Markdown or HTML, put several in one report or use another culture:

```csharp
using Axiotypic.Content;

var options = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE"), MaxRows = null };
using var page = new ConsoleContentWriter(Console.Out, options);
page.WriteHeading(1, "School effects");
page.Write(fit.CheckSampling());
page.Write(fit.Summary());
```

```fsharp
open Axiotypic.Content

let options = ContentOptions(FormatProvider = CultureInfo.GetCultureInfo "de-DE", MaxRows = Nullable())
use page = new ConsoleContentWriter(Console.Out, options)
page.WriteHeading(1, "School effects")
page.Write(fit.CheckSampling())
page.Write(fit.Summary())
```

- **Digits.** Each type chooses its own digits, so `MaxDigits` has no effect. In a summary table, the Monte Carlo error
  sets those of the mean, and the limits of an interval go to a tenth of the standard deviation or finer.
- **Rows.** `MaxRows` limits the problems of a sampling check and the Pareto k warnings of a calibration report. Both
  say how many they leave out. A summary table and a ranking show every row.

## Choose quantities

`Quantities` lists every element of every variable, in the order of `Summary()`. Choose from it with LINQ in C# or `Seq`
in F#. For a single element, `GetQuantity` is shorter and returns the same object. This example uses the `labeled` model
from [Name the elements in a summary](#name-the-elements-in-a-summary).

```csharp
var prior = labeled.SamplePrior(draws: 100, seed: 7);
var chosen = prior.Quantities.Where(q => q.Variable.Name is "rate" or "effect").ToArray();
var table = chosen.Summary(new SummaryOptions(0.8, SummaryInterval.Shortest));
Console.WriteLine(table);
var frame = table.ToDataFrame();
var south = prior.GetQuantity("rate", "South");
double firstDraw = south.ChainValues(0)[0];
double mean = south.Mean();
```

```fsharp
let prior = labeled.SamplePrior(draws = 100, seed = 7UL)

let chosen =
    prior.Quantities
    |> Seq.filter (fun q -> List.contains q.Variable.Name [ "rate"; "effect" ])
    |> Seq.toArray

let table = chosen.Summary(SummaryOptions(0.8, SummaryInterval.Shortest))
printfn "%O" table
let frame = table.ToDataFrame()
let south = prior.GetQuantity("rate", "South")
let firstDraw = south.ChainValues(0)[ReadOnlySpan [| 0n |]]
let mean = south.Mean()
```

This table shows the shortest contiguous interval covering at least 80% of the weight. The rows follow the order of
the selection. `ToDataFrame()` copies every unrounded statistic, including the classic `rHat` and the effective sample
size for the mean, into a new data frame. Unavailable values are `NaN`.

Each `ElementDraws` has its `Variable`, its position in `Element`, its `Name` and its `Source`, which is the set that you
took it from. Prior draws, posteriors, updated draws and predictions all have the list.

`ChainValues(chain)` borrows the draws of one chain and never copies them. `Draws()` copies those of every chain.
`Mean()` [uses the weights](#get-a-mean-standard-deviation-or-median). To estimate something else after an update,
multiply your value for each draw by its weight from `Source.Weights()`, which has the same order as `Draws()`, and add
the products. Leave out any draw with a weight of zero. Its value can be NaN, and that would make the whole sum NaN.

[posterior]: src/Axiotypic.Statistics.Bayesian/Posterior.cs
