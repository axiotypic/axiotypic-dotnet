# Read the draws

A fit holds draws of every parameter and named calculation. This guide summarizes them, names their elements and writes
them to a table or a report. [Check the chains](Convergence.md) before you rely on the numbers.

## Move from 0.27.0

Here `fit` is a set of draws, `p` is a scalar variable, `beta` is a vector and `row` is one `ElementSummary`.
Editors that honor `EditorBrowsable` hide the old count, copy and diagnostic names from completion.

| Before | Use now | Result |
| --- | --- | --- |
| `fit.Draws` | `fit.DrawsPerChain` | Retained draws in each chain |
| `fit.Chains * fit.Draws` | `fit.TotalDraws` | Joint draws across chains, as a 64-bit integer |
| `beta.Length` | `beta.ElementCount` | Values per draw |
| `p.Draws()`, `p.ByChain()` | `p.ToArray()`, `p.ToChainArrays()` | Independent copies, flat or one array per chain |
| `beta.Draws()`, `beta.ByChain()` | `beta.ToArray(0)`, `beta.ToChainArrays(0)` | Copies of the first element only |
| `beta.Draws(element: 1)` | `beta.ToArray(element: 1)` | Second element, one chain after another |
| `beta.ByChain(1)` | `beta.ToChainArrays(1)` | Second element, keeping chains separate |
| `quantity.Draws()` | `quantity.ToArray()` | A copy of an already selected `ElementDraws` |
| `p.Summary()` | `p.Summary()` | One row for a scalar |
| `beta.Summary()` | `beta.Summary(element: 0)` | One row for the first element |
| `beta.Summaries()` | `beta.Summaries()` | One row per element |
| `fit.Summary()` | `fit.Summary()` | All elements of every variable |
| `model.FindBestFit(options)` | `model.FitMaximumLikelihood(options)` | Maximum likelihood estimates or a reason the search failed |
| `row.RHat` | `row.ClassicSplitRHat` | Split R-hat on the original scale |
| `row.EffectiveSampleSize` | `row.MeanEffectiveSampleSize` | ESS for the mean |
| `ChainDiagnostics.SplitRHat(chains)` | `ChainDiagnostics.ClassicSplitRHat(chains)` | Classic split R-hat |
| `ChainDiagnostics.EffectiveSampleSize(chains)` | `ChainDiagnostics.MeanEffectiveSampleSize(chains)` | ESS for the mean |

After 0.28.0, use `fit.ToWeightArray()` instead of `fit.Weights()`. It returns the same copy, and the old name still works.

When you recompile, [select an element](#select-one-element) for a vector. Without a position, `ToArray()`,
`ToChainArrays()`, `Draws()`, `ByChain()` and `Summary()` throw `InvalidOperationException` on a vector.
Programs compiled against 0.27.0 still pass zero for the omitted argument.
Keep `Summary` for one element and `Summaries` for the whole variable. The machine learning package keeps
`SummarizePrediction`, `SummarizeContribution` and `SummarizeBaseValue` to say which quantity it summarizes.

Both diagnostic methods accept arrays or a tensor. For a weighted mean, change
`ChainDiagnostics.EffectiveSampleSize(chains, weights)` to `ChainDiagnostics.MeanEffectiveSampleSize(chains, weights)`.
`ChainDiagnostics.Evaluate` keeps the tuple names `RHat` and `EffectiveSampleSize`. The `ElementSummary` constructor
and its `init` properties keep those names too, so named arguments and `with` expressions still work.

**Source change for maximum likelihood.** On both `Model` and `CompiledModel`, the shipped `FindBestFit` issues an
obsolete warning. A build that treats warnings as errors must change the method name. Existing binaries still call the
original signature. The overload with `startingValues` appeared only in development builds. Replace
`FindBestFit(options, startingValues: starts)` with `FitMaximumLikelihood(options, startingValues: starts)`.
For the shipped overload, keep the same arguments, including names and order.

```csharp
var result = model.FitMaximumLikelihood(options: options, initialPositions: null, cancellationToken: token);
var second = beta.ToChainArrays(element: 1);
var all = beta.Summaries();
```

```fsharp
let result = model.FitMaximumLikelihood(options = options, initialPositions = null, cancellationToken = token)
let second = beta.ToChainArrays(element = 1)
let all = beta.Summaries()
```

If you stored the method in C# with `var estimate = model.FindBestFit;`, changing the name alone gives CS8917.
Both `Model` and `CompiledModel` have two `FitMaximumLikelihood` overloads, so the compiler cannot infer a delegate
type. For calls that pass only the options, use a lambda to select the overload.

```csharp
var estimate = (BestFitOptions o) => model.FitMaximumLikelihood(o);
var result = estimate(options);
```

Priors set parameter ranges and can supply starting points. Their densities do not enter the likelihood. With six hits
in nine trials and a Beta(2, 2) prior, the maximum likelihood estimate is 6/9, the posterior mode is 7/11 and the
posterior mean is 8/13. Keep using `Parameter`, `Observe` and `Sample` for posterior draws. After `CheckSampling()`,
use `PredictExpectedResponse` for expected outcomes and `Simulate` for replicated observations.

### Read diagnostic columns

`ToDataFrame()` keeps the diagnostic column names, order and statistics. The printed `rank R-hat` and the sampling check
use `RankNormalizedRHat`. The column `rHat` has always held the classic statistic. On
[chains with different spreads](Convergence.md#inspect-one-quantity), the two can be far apart.

In 0.27.0, the last column of the printed table was headed `rhat`. The number has not changed. If your code reads the
printed text, look for `rank R-hat`. The heading is wider and now contains a space. The notes about one chain are new,
and also use `rank R-hat`. To avoid depending on the text, read the rows or the data frame.

| Property | Column | Meaning |
| --- | --- | --- |
| `RankNormalizedRHat` | `rankNormalizedRHat` | Checks location and spread |
| `ClassicSplitRHat` | `rHat` | Compares split chains on the original scale |
| `MeanEffectiveSampleSize` | `effectiveSampleSize` | Precision of the mean |
| `BulkEffectiveSampleSize` | `bulkEffectiveSampleSize` | Precision in the bulk |
| `TailEffectiveSampleSize` | `tailEffectiveSampleSize` | Precision in the tails |

Use `Series<double>` from `Axiotypic.DataFrames` to read the unrounded numbers. Unavailable estimates are `NaN`.

```csharp
var frame = fit.Summary().ToDataFrame();
double rank = ((Series<double>)frame["rankNormalizedRHat"]!)[0];
double classic = ((Series<double>)frame["rHat"]!)[0];
double meanEss = ((Series<double>)frame["effectiveSampleSize"]!)[0];
```

```fsharp
let frame = fit.Summary().ToDataFrame()
let rank = (nonNull frame["rankNormalizedRHat"] :?> Series<double>)[0]
let classic = (nonNull frame["rHat"] :?> Series<double>)[0]
let meanEss = (nonNull frame["effectiveSampleSize"] :?> Series<double>)[0]
```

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
`MaximumDepthHits` and [`Ebfmi(chain)`](Convergence.md#check-that-the-chains-reach-the-edges) exclude warm-up. Chains
count from zero, and one that does not exist throws `ArgumentOutOfRangeException`.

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

Element positions start at zero, and a scalar has only element 0. A negative position, or one past the last element,
throws `ArgumentOutOfRangeException`. A name that the draws do not have throws `KeyNotFoundException`. To test a position
before you use it, compare it with `posterior["beta"].ElementCount`.

### Know the axes and who owns the values

| Operation | Axes | Ownership |
| --- | --- | --- |
| `v.ChainValues(c)` | draw, element | Borrowed read-only view |
| `v.CopyDrawsTo(destination)` | chain, draw, element | Caller buffer |
| `v.CopyDrawsTo(element, destination)` | chain, draw | Caller buffer |
| `v.ToChainArrays(element)` | One array per chain | Independent copies |
| `v.ToArray(element)` | All draws in chain order | Independent copy |
| `q.ChainValues(c)` | draw | Borrowed read-only view |
| `q.CopyDrawsTo(destination)` | chain, draw | Caller buffer |
| `q.ToChainArrays()` | One array per chain | Independent copies |
| `q.ToArray()` | All draws in chain order | Independent copy |
| `posterior.CopyWeightsTo(destination)` | chain, draw | Caller buffer |
| `posterior.ToWeightArray()` | All draws in chain order | Independent copy |
| `updated.RawLogWeights()` | chain, draw | Borrowed read-only view |

Here `v` is a variable, such as `posterior["beta"]`, and `q` is one element of it, such as
`posterior.GetQuantity("beta", 1)`. The view of a variable has the element axis even for a scalar. `updated` is the
result of an [update](Updates.md) or of `Reweight`. An `ImportedPosterior` has `RawLogWeights()` too. If its
`HasImportanceWeights` is false, the view is an empty tensor with no `[chain, draw]` axes, so check that before you index
it.

In this table, the name says who owns the values. `To...` returns new arrays, which you can change without changing the
draws. `Copy...To` fills a tensor that you supply. The others borrow. To keep a copy of a borrowed view, call `FlattenTo`
or `CopyTo` on it.

`ToWeightArray()` gives the normalized weights, which add up to one over all chains. Those of a NUTS posterior are equal.
`RawLogWeights()` gives their logarithms before smoothing and normalizing. A later update adds to these.

### Find a draw in a flat array

`ToArray` and `ToWeightArray` put all draws of the first chain first, then all draws of the second. This is
chain-major order. Draw `d` of chain `c` is at position `c * DrawsPerChain + d`. For example, take two chains of three
draws. Draw 1 of chain 1 is at position 1 × 3 + 1 = 4, counting from zero.

`CopyDrawsTo(destination)` can fill a flat array with every element. If you create the `TensorSpan` from the array and
the lengths alone, as below, the last axis changes fastest. Element `e` of that draw is then at position
`(c * DrawsPerChain + d) * ElementCount + e`. If you also give strides, they set the positions instead.

```csharp
var beta = posterior["beta"];
double[] one = beta.ToArray(element: 1);
double value = one[2 * beta.DrawsPerChain + 100]; // Chain 2, draw 100.

var all = new double[beta.TotalDraws * beta.ElementCount];
beta.CopyDrawsTo(new TensorSpan<double>(all, [beta.Chains, beta.DrawsPerChain, beta.ElementCount]));
double same = all[(2 * beta.DrawsPerChain + 100) * beta.ElementCount + 1];
```

```fsharp
let beta = posterior["beta"]
let one = beta.ToArray(element = 1)
let value = one[2 * beta.DrawsPerChain + 100] // Chain 2, draw 100.

let all = Array.zeroCreate<float> (int beta.TotalDraws * beta.ElementCount)
let shape = [| nativeint beta.Chains; nativeint beta.DrawsPerChain; nativeint beta.ElementCount |]
beta.CopyDrawsTo(TensorSpan<float>(all, ReadOnlySpan shape))
let same = all[(2 * beta.DrawsPerChain + 100) * beta.ElementCount + 1]
```

To give these arrays their axes elsewhere, here with four chains of 1,000 draws and three elements:

| Array | NumPy | R |
| --- | --- | --- |
| `one` | `one.reshape(4, 1000)` | `matrix(one, nrow = 4, byrow = TRUE)` |
| `all` | `all.reshape(4, 1000, 3)` | `aperm(array(all, dim = c(3, 1000, 4)), c(3, 2, 1))` |

NumPy changes the last axis fastest by default, as this library does. R changes the first axis fastest, so the plain
`matrix(one, nrow = 4)` would mix the chains. Positions start at 1 in R.

## Select one element

A scalar such as `mu` has one element. A vector such as `beta` has several, so say which one you mean. This example uses
a model with the scalar `mu` and the vector `rate`, whose elements are `North` and `South`.

```csharp
var mean = fit["mu"].Summary();
var rates = fit["rate"].Summaries();

var south = fit.GetQuantity("rate", "South");
var summary = south.Summary();
var aboveHalf = south.Probability(rate => rate > 0.5);
double[] draws = south.ToArray();
var figure = BayesPlots.Forest([south]);
```

```fsharp
let mean = fit["mu"].Summary()
let rates = fit["rate"].Summaries()

let south = fit.GetQuantity("rate", "South")
let summary = south.Summary()
let aboveHalf = south.Probability(fun rate -> rate > 0.5)
let draws = south.ToArray()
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

The last row also applies to `ToArray`, `ToChainArrays`, `Draws`, `ByChain`, `Quantile`, `Probability`, `ShortestInterval`
and the methods whose names end in `Precision`. Pass the position as in `fit["rate"].Summary(element: 1)`. To give
`ShortestInterval` only the position, name it, as in `ShortestInterval(element: 1)`. A number on its own is the level.

In 0.27.0, omitting the index in `Draws`, `ByChain` or `Summary` selected element 0. A summary of `beta` could describe
only the intercept. If you want element 0, write `Summary(element: 0)`. If you want the whole variable, write
`Summaries()`. A program that was compiled against an earlier version still gets element 0 until you compile it again.

Each of these methods now has several overloads, so code that passes one as a value may no longer compile, even for a
scalar. Call the method from a function of your own:

- In F#, replace `let read = fit["mu"].Draws` with `let read () = fit["mu"].ToArray()`.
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
and 0.25. The mean is 0.75 × 2 + 0.25 × 6 = 3. `ToArray()` returns only the values, and their plain average is 4.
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

## Compare intervals from different operations

Two intervals at the same level can have different endpoints. The library has three ways to choose them:

- A central interval with `QuantileMethod.Linear` interpolates between the two sorted draws on either side of each
  percentile.
- A central interval with `QuantileMethod.InvertedCdf` takes the first sorted draw where the cumulative weight reaches
  the percentile. Draws of zero weight do not count. Each endpoint is one of the draws.
- A shortest interval has no quantile method. It compares the distance between pairs of draws, so neither endpoint
  estimates a given percentile.

For example, take the four draws 1, 2, 3 and 10 with equal weights. These are their 50% intervals:

| Interval | Lower | Upper |
| --- | ---: | ---: |
| Central, `Linear` | 1.75 | 4.75 |
| Central, `InvertedCdf` | 1 | 3 |
| Shortest | 1 | 2 |

The two central intervals estimate the same percentiles. They differ most with few draws or long tails. With thousands of
draws of a continuous quantity, the difference is usually smaller than the simulation error.

A shortest interval can cover a different part of the distribution, and more draws do not close that gap. For example, as
the number of draws from a `Beta(4, 1)` distribution grows, the central 50% interval approaches 0.707 to 0.931 and the
shortest approaches 0.841 to 1.

Each operation has its own default level. Only the two marked as fixed have no setting for it.

| Operation | Default level | Kind | Quantile method |
| --- | --- | --- | --- |
| `Summary`, `Summaries` and `BayesPlots.Forest` | 90% | Central, or shortest with `SummaryOptions` | `Linear`, or `InvertedCdf` for weighted draws |
| `ShortestInterval` | 90% | Shortest | None |
| `PredictiveCheck.Intervals` | 90% | Central | `Linear`, or `InvertedCdf` for counts and weighted draws |
| `BayesianLogit.Plan` | None, so you must give one | Central | `Linear` |
| `StudyPrecision.Plan` | 95%, from `tail: 0.025` | Central | `Linear` |
| [`PosteriorShapResult`][shap] `SummarizeBaseValue`, `SummarizePrediction` and `SummarizeContribution` | 95% | Central | `InvertedCdf`, with or without weights |
| The ranking that `PosteriorShapResult` prints | 95%, fixed | Central | `InvertedCdf`, with or without weights |
| The difference in [`LogisticResult.Summary`][causal] | 95%, fixed | Central | `Linear` |

Weighted draws are those that carry weights, such as the result of `Reweight`, even if all the weights are equal.

`BayesPlots.Compare` and `BayesPlots.ScoreDifferences` draw no credible intervals. The lines in `Compare` extend one
standard error each way.

To report one level throughout, pass it to each operation. For the causal difference, summarize the draws of
`difference` instead of reading `Summary`. In this example, `explanation` is a `PosteriorShapResult` and `effect` is a
`LogisticResult` that has a posterior.

```csharp
const double level = 0.9;
var table = fit.Summary(level);
var figure = BayesPlots.Forest(fit.Quantities, new SummaryOptions(level));
var contribution = explanation.SummarizeContribution(row: 0, input: 0, level: level);
var difference = effect.Posterior!["difference"].Summary(level: level);
Console.WriteLine($"{difference.IntervalKind} {difference.IntervalLevel:P0} interval, {difference.QuantileMethod}");
Console.WriteLine($"{difference.Lower:G4} to {difference.Upper:G4}");
```

```fsharp
let level = 0.9
let table = fit.Summary level
let figure = BayesPlots.Forest(fit.Quantities, SummaryOptions level)
let contribution = explanation.SummarizeContribution(0, 0, level = level)

match effect.Posterior with
| null -> ()
| posterior ->
    let difference = posterior["difference"].Summary(level = level)
    printfn "%O %O interval, %O" difference.IntervalKind difference.IntervalLevel difference.QuantileMethod
    printfn "%.4g to %.4g" difference.Lower difference.Upper
```

Each result says how its endpoints were chosen:

| Result | Level | Kind | Quantile method |
| --- | --- | --- | --- |
| `ElementSummary`, one row of a table | `IntervalLevel` | `IntervalKind` | `QuantileMethod` |
| `SummaryTable.ToDataFrame()` | `intervalLevel` | `intervalKind` | `quantileMethod` |
| `CredibleInterval` | `Level` | `Kind` | `QuantileMethod` |
| `PosteriorShapSummary` | `Level` | `IntervalKind` | `QuantileMethod` |

`QuantileMethod` is null for a shortest interval, and missing (`NA`) in a data frame. All three are null in an
`ElementSummary` or a `CredibleInterval` that you create yourself, unless you set them. Printed tables, the ranking of
SHAP contributions and the description of a forest plot name the level, the kind and any quantile method in words. An
`EffectRow` holds the level of a causal interval and says that it is credible, but not that it is central or which
quantile method it used. Keep the printed note with it or export the summary of the draws. The record of a planned study
holds the level of its interval only.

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
- Methods such as `Summary(1)` and `ToArray(1)` find an element by its position. Use `GetQuantity("rate", "South")` to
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
- `ess bulk` and `ess tail` report effective sample sizes for the center and tails. `rank R-hat` is the rank-normalized
  R-hat. With one chain it compares only the two halves of that chain, and a note below the table says so. If other rows
  come from a fit with several chains, a `*` marks each value from one chain. See
  [convergence and sampling precision](Convergence.md).
- A note below a table of central intervals names the [quantile method](#compare-intervals-from-different-operations).
  If only some of the rows come from weighted draws, it gives their numbers.

To read the printed R-hat in code, use the property `RankNormalizedRHat` or the column `rankNormalizedRHat` of
`ToDataFrame()`. `CheckSampling()` also calls it rank R-hat, and tests the unrounded number when it can. After
resampling, a table can show an R-hat that the check lists in `Unavailable`. An empty `Findings` then does not mean that
the value passed.

The property `ClassicSplitRHat` and the column `rHat` hold a different statistic, the classic split R-hat on the
original scale. It can miss chains with the same mean but different spreads. In
[one such example](Convergence.md#inspect-one-quantity), the classic value is 0.987 and the rank-normalized one is
1.871. Only the second is above the limit of 1.01. The [list of columns](#read-diagnostic-columns) has every property
and its column.

The result is a `SummaryTable`. It implements `IReadOnlyList<ElementSummary>`, so indexing and loops work. An index that
is negative, or not less than `Count`, throws `ArgumentOutOfRangeException`. If you need an array, call `ToArray()` in C#
or `Seq.toArray` in F#.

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
size for the mean, into a new data frame. Unavailable values are `NaN`. The last three columns repeat the level, the
kind and the quantile method in each row, so the limits keep their meaning in a file of their own. The kind and the
method are columns of `NaValue<string>`. The method is missing here, because none applies to a shortest interval.

Each `ElementDraws` has its `Variable`, its position in `Element`, its `Name` and its `Source`, which is the set that you
took it from. Keeping even one quantity keeps its whole source in memory. You can keep the summary table alone to let
the runtime reclaim the draws.

`ChainValues(chain)` borrows the draws of one chain and never copies them. `ToArray()` copies those of every chain.
`Mean()` [uses the weights](#get-a-mean-standard-deviation-or-median). To estimate something else after an update,
multiply your value for each draw by its weight from `Source.ToWeightArray()`, which has the same order as `ToArray()`,
and add the products. Leave out any draw with a weight of zero. Its value can be NaN, and that would make the whole sum
NaN.

[causal]: ../causal/src/Axiotypic.Causal.Bayesian/README.md#read-the-draws
[posterior]: src/Axiotypic.Statistics.Bayesian/Posterior.cs
[shap]: ../learning/src/Axiotypic.MachineLearning.Bayesian/README.md#read-individual-draws-and-summaries
