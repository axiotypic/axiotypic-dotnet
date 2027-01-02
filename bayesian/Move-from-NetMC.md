# Move from NetMC to Axiotypic.Statistics.Bayesian

This guide gives the replacement for each call of [NetMC](https://github.com/frankbuckley/netmc). It is for people who
have a program or saved draws from that library. The examples work with version 0.24.0. The guide
says where a later version differs. Versions 0.23.0 and 0.24.0 use the [old names](../docs/versioning.md#packages-with-new-names)
of the packages and namespaces, such as `Axiotypic.Bayesian`.

Both libraries fit the same models and sample them with NUTS. [All the conditions for the move](#what-was-checked) pass
from the published packages, so no kind of model has to stay on NetMC. Only an
[exact repeat of an old run](#what-stays-on-netmc) still needs it.

## Start here

1. Read the [differences that give no error](#differences-that-give-no-error). They can change an answer, or its
   precision, in a program that compiles.
2. Replace the calls with the tables below. Each row that does not say "the same" is a break. The compiler finds most of
   these. The others throw an exception when the program runs.
3. Run the old and the new program on the same data, and compare the summaries. The draws differ, so compare the means
   within a few Monte Carlo standard errors. `MonteCarloStandardError` in each summary row gives one.

The examples need these namespaces. Most programs need only the first two.

```csharp
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;                   // The numbers of successes and trials
using Axiotypic.Statistics.Bayesian.Sampling;          // ILogDensity and NutsTermination
using Axiotypic.Numerics;                   // The import of a NetMC file, up to version 0.24.0
using Axiotypic.Statistics.GaussianProcesses; // Curves
using System.Numerics.Tensors;              // Curves and matrices
```

After version 0.24.0, `PhiloxStreams` is in `Axiotypic.Numerics.RandomNumbers`. Import that namespace instead for the
example that reads a file from NetMC.

To compare both libraries in one program, use an alias for the old one, such as `using Old = NetMC;`. Many types have the
same name in both.

## Differences that give no error

| Topic | NetMC | Axiotypic | What to do |
| --- | --- | --- | --- |
| Height of a curve | The last argument is a standard deviation, `amplitude` | The last argument is a variance | Pass `amplitude * amplitude` |
| Warm-up | `tune` is 1,000 unless you set it | `Warmup` is 500 unless you set it | Set `Warmup = 1000` for the same length |
| Values for new parameters | `Update` tries 10 for each fitted draw | `Update` tries 1 | Pass `drawsEach: 10` |
| Uneven weights after an update | `Update` resamples the draws and moves them 10 times by itself | `Update` never does | [Check the result, and make the moves yourself](#uneven-weights) |
| `Update` without a seed | Takes a new random seed each time | Takes the seed of the fit | Pass another seed for other random numbers |
| The same seed | Gives the draws of its own generator | Gives other draws, because the generator differs | Compare estimates and not draws |
| Standard deviation of weighted draws | Divides the variance by 1 − Σw² | Does not divide | Expect a slightly lower value when few draws carry the weight |
| R-hat after an update without data | A number | NaN | Read R-hat from the original fit |
| Effective sample size after moves | A number | NaN | Read R-hat and `MoveDiagnostics` |

In the row about the standard deviation, w stands for each weight. The weights add up to 1. With 4,000 equal weights the
two values differ by about 0.01%.

## Declare a model

This is the QuickStart model of NetMC:

```csharp
var model = new Model();
var average = model.Normal("average", 0, 1.5);
var spread = model.HalfNormal("spread", 1);
var deviation = model.Normal("deviation", 0, 1, new Dimension("group", 8));
var rate = model.Deterministic("rate", Sigmoid(average + (spread * deviation)));
model.Binomial("successes", trials, rate, observed: successes);
var fit = model.Sample(draws: 1000, tune: 1000, chains: 4, targetAccept: 0.95, seed: 1);
```

And here:

```csharp
int[] trials = [12, 45, 8, 110, 30, 22, 64, 5];
int[] successes = [3, 21, 1, 62, 9, 14, 25, 4];

var model = new Model();
var average = model.Parameter("average", new Normal(0, 1.5));
var spread = model.Parameter("spread", new HalfNormal(1));
var deviation = model.Parameter("deviation", new Normal(0, 1), new Dimension("group", 8));
var rate = model.Deterministic("rate", Functions.Logistic(average + (spread * deviation)));
model.Observe("successes", new Binomial(rate), Response.Binomial(successes, trials));
var fit = model.Sample(new NutsOptions(1) { Warmup = 1000, TargetAcceptance = 0.95 });
```

A parameter and its data no longer share a method. `Parameter` takes a prior, and `Observe` takes a distribution and the
data. The numbers of trials belong to the data and not to the distribution.

| NetMC | Axiotypic |
| --- | --- |
| `model.Normal("x", mean, sd)`, and the same for `HalfNormal`, `LogNormal` and `Beta` | `model.Parameter("x", new Normal(mean, sd))` |
| `model.Normal("y", mean, sd, observed: y)` | `model.Observe("y", new Normal(mean, sd), y)` |
| `model.Binomial("y", trials, p, observed: y)` | `model.Observe("y", new Binomial(p), Response.Binomial(y, trials))` |
| `model.BetaBinomial("y", trials, mean, concentration, observed: y)` | See [below](#beta-binomial-counts) |
| `model.Parameter("x", prior, dimension)` | The same |
| `model.Observe("y", new Normal(mean, sd), y)` | The same. Counts need a `Response`, as above. |
| `model.Deterministic("name", value)` | The same |
| `new Dimension("group", 8)` | The same. You can also give a name for each element. |
| `model.Compile()`, `ILogDensity`, `Dimension` | `model.Compile()`, `ILogDensity` in `Axiotypic.Statistics.Bayesian.Sampling`, `CoordinateCount` |

Names can hold spaces in both. In an update, a [new variable needs a new name](#update-a-fit).

`Compile` gives the same log density and gradient as NetMC for the same coordinates. A program can check a converted
model that way before it fits anything. One compiled model is safe to use from several threads. In NetMC each thread
needed its own.

### Beta-binomial counts

NetMC takes the mean probability and the concentration. The constructor `new BetaBinomial(alpha, beta)` takes the two
shapes of the beta distribution instead, which are mean × concentration and (1 − mean) × concentration. Use
`FromMeanAndConcentration` to pass the same two values as before. In the model above, this replaces `Observe`:

```csharp
var concentration = model.Parameter("concentration", new LogNormal(Math.Log(10), 1));
var counts = BetaBinomial.FromMeanAndConcentration(rate, concentration);
model.Observe("successes", counts, Response.Binomial(successes, trials));
```

`Beta.FromMeanAndConcentration` does the same for a prior.

## Write expressions

| NetMC | Axiotypic |
| --- | --- |
| `Exp`, `Log`, `LogGamma`, `Sum` | The same, in `Axiotypic.Statistics.Bayesian.Functions` |
| `Sigmoid(x)` | `Functions.Logistic(x)` |
| `LogSigmoid(x)` | `Functions.LogLogistic(x)` |
| `LogOneMinus(Sigmoid(x))` | `Functions.Log1mLogistic(x)` |
| `LogOneMinus(p)` | `Functions.Log(1 - p)` |
| `Logit(p)` | `Functions.Log(p) - Functions.Log(1 - p)` |
| `Square(x)` | `x * x` |
| `x[2]`, `x[rows]` | The same after version 0.25.0. Before that, `Functions.Gather(x, [2])` and `Functions.Gather(x, rows)`. |
| `Dot(new Matrix(table), x)` | `Functions.Dot(new ReadOnlyTensorSpan<double>(table), x)`, where `table` is a `double[,]` |
| `new Constant(values)`, or an array where NetMC expects an `Expr` | `Expr.Constant(values)`. After version 0.25.0, an operator also takes the array, as in `x * values`. |
| A number where NetMC expects an `Expr` | The same |

For a regression, a [design][design] can replace the matrix. It keeps the names of the columns, and encodes new rows in
the same way.

## Fit, and read the draws

| NetMC | Axiotypic |
| --- | --- |
| `model.Sample(draws, tune, chains, targetAccept, maxTreeDepth, seed)` | `model.Sample(new NutsOptions(seed) { Draws, Warmup, Chains, TargetAcceptance, MaxDepth })` |
| `Sample()` without a seed | None. Choose a seed, for example with `Random.Shared`. |
| `posterior["x"]`, `Draws(i)`, `ByChain(i)`, `Summary(i)` | `posterior["x"]`, `ToArray(i)`, `ToChainArrays(i)`, `Summary(i)`. Omit `i` only for one element. |
| `posterior.Summary()` | The same. Each row also has the Monte Carlo standard error, and R-hat and sample sizes from ranks. |
| `Console.WriteLine(posterior)` | `Console.WriteLine(fit.Summary())` after version 0.24.0. Before that, print the rows of `Summary()`. |
| `Chains`, `Draws`, `Seed`, `Variables` | `Chains`, `DrawsPerChain`, `Seed`, `Variables` |
| `Divergences` | The same for a fit. After an update, use `Sampler!.Divergences`. |
| `Statistics(chain)` | The same for a fit. After an update, use `Sampler!.Statistics(chain)`. For a file from NetMC, use `Import!.Statistics(chain)`. |
| `AcceptanceProbability`, `TreeDepth`, `Diverged` | `MeanAcceptance`, `Depth`, `Termination == NutsTermination.Divergence` |
| `LogDensity`, `LeapfrogSteps` | The same |
| `StepSize` | None for each draw. [Record the tuning][tuning] to keep the step size of each chain. |
| `Keep("a", "b")` | The same. A repeated name is an error. |
| `Weights()` | `ToWeightArray()` after version 0.28.0. Before that, the same. |
| `IsWeighted`, `ParetoK`, `Moves` | See [uneven weights](#uneven-weights) |
| `ChainDiagnostics.SplitRHat`, `EffectiveSampleSize` | `ChainDiagnostics.ClassicSplitRHat`, `MeanEffectiveSampleSize` |

A summary covers 90% unless you pass another `level`, as in NetMC.

```csharp
foreach (var row in fit.Summary())
{
    Console.WriteLine($"{row.Name,-14} {row.Mean,8:F3} {row.Lower,8:F3} {row.Upper,8:F3} {row.ClassicSplitRHat,6:F3}");
}
```

## Update a fit

A ninth group reports 3 successes in 20 trials. NetMC adds it to the fit like this:

```csharp
var ninth = new Model(fit);
var itsDeviation = ninth.Normal("deviation", 0, 1);
ninth.Deterministic("spread", ninth.Fitted("spread"));
var itsRate = ninth.Deterministic(
    "rate", Sigmoid(ninth.Fitted("average") + (ninth.Fitted("spread") * itsDeviation)));
ninth.Binomial("successes", 20, itsRate, observed: 3);
var updated = ninth.Update(seed: 1);
```

And here:

```csharp
var ninth = fit.BeginUpdate();
var itsDeviation = ninth.Parameter("ninth.deviation", new Normal(0, 1));
var itsSpread = ninth.Retain("spread");
var itsRate = ninth.Deterministic(
    "ninth.rate", Functions.Logistic(ninth.Fitted("average") + (itsSpread * itsDeviation)));
ninth.Observe("ninth.successes", new Binomial(itsRate), Response.Binomial([3], 20));
var updated = ninth.Update(drawsEach: 10, seed: 1);
```

| NetMC | Axiotypic |
| --- | --- |
| `new Model(fit)` | `fit.BeginUpdate()`, which returns an `UpdateModel` |
| `Fitted("x")` | The same |
| `Deterministic("x", Fitted("x"))` | `Retain("x")`, or `RetainAll()` for every variable |
| A new variable with a name of the fit | An error. Give it another name. |
| `Update(drawsEach, seed, moves)` | `Update(drawsEach, seed)`, then [`ResampleAndMove`](#uneven-weights) if needed |

To predict for the new group, declare an `Outcome` and call `Simulate`. NetMC left that to you. See
[predict before and after an update][predict].

### Uneven weights

An update weighs each draw by how well it explains the new data. If a few draws get most of the weight, the estimates
rest on those few. Pareto k measures this: above about 0.7, do not trust the estimates.

NetMC then resampled the draws and moved them. Here, `Update` returns the weighted draws and says what it found:

```csharp
var check = updated.UpdateDiagnostics;
Console.WriteLine($"Pareto k {check.WeightCheck.ParetoK:F2}, refit recommended: {check.RefitRecommended}");
ParameterDraws result = check.RefitRecommended
    ? ninth.ResampleAndMove(updated, moves: 10, seed: 1)
    : updated;
```

- **The two libraries can disagree about k.** NetMC counts every value that it tried for a new parameter. This library
  first averages the weights of all the values that belong to one fitted draw. In a test with a new group and one
  precise observation, NetMC gave 1.42 and moved the draws. This library gave −0.18 and recommended nothing.
- **So also read the effective sample size** of each quantity that you report. In that test it was 654 for the new
  level, close to the 706 of NetMC before its moves. If it is too low, raise `drawsEach` or move the draws.
- **Moves return as many draws as the fit has.** NetMC returned `drawsEach` times as many.
- **Moves cannot repair every update.** They choose fitted values only from the draws of the fit. If those draws miss the
  values that the new data favor, fit again with all the data. This holds in both libraries.
- **An update without new parameters has nothing to move.** `ResampleAndMove` then throws an exception. NetMC kept the
  weights.

| NetMC | Axiotypic |
| --- | --- |
| `updated.ParetoK` | `updated.UpdateDiagnostics.WeightCheck.ParetoK` |
| `updated.IsWeighted` | None. An `UpdatedPosterior` always has weights. They can be equal. |
| `updated.Moves` | `MoveCount`. It adds up over successive updates. |

[Resample and move][moves] explains the diagnostics of the moves.

## Fit a curve

NetMC:

```csharp
var approximation = Hsgp.ForDomain(from: 0, to: 10, shortest: 2.5, longest: 6.5);
var curve = model.GaussianProcess("trend", approximation, length, height);
model.Normal("y", curve.At(inputs), 0.5, observed: y);
```

Here:

```csharp
double[] inputs = [0, 2, 2, 4, 5, 7, 9, 10];
double[] y = [0, 0.2, 0.1, 0.9, 1.4, 1.2, 0.3, -0.2];

// The rule that Hsgp.ForDomain follows.
var (from, to, shortest, longest) = (0d, 10d, 2.5, 6.5);
var halfWidth = Math.Max(1.2 * (to - from) / 2, 3.2 * longest);
var basis = new HilbertSpaceBasis((from + to) / 2, halfWidth, (int)Math.Ceiling(1.75 * halfWidth / shortest));

var curves = new Model();
var length = curves.Parameter("length", new LogNormal(Math.Log(4), 0.25));
var height = curves.Parameter("height", new HalfNormal(1));
var trend = curves.ApproximateGaussianProcess("trend", inputs, basis, length, height * height);
curves.Observe("y", new Normal(trend.Values, 0.5), y);
curves.Deterministic("later", trend.At([1, 3, 6]));
var smooth = curves.Sample(new NutsOptions(1) { Warmup = 1000 });
```

**Square the height once.** NetMC takes a standard deviation, and this library takes a variance.

| NetMC | Axiotypic |
| --- | --- |
| `new Hsgp(centre, halfWidth, waves)` | `new HilbertSpaceBasis(center, halfWidth, count)` |
| `Hsgp.ForDomain(from, to, shortest, longest)` | `HilbertSpaceBasis.ForLengthScales(from, to, shortest, longest)`, which follows a [stricter rule][interval]. For the same rule, use the example. |
| `Centre`, `HalfWidth`, `Waves` | `Center`, `HalfWidth`, `Count` |
| `model.GaussianProcess(name, approximation, lengthScale, amplitude)` | `model.ApproximateGaussianProcess(name, inputs, basis, lengthScale, amplitude * amplitude)` |
| `curve.At(inputs)` | `curve.Values` for the inputs of the declaration, `curve.At(others)` for others |
| `curve.At(inputs, (x, h) => ...)` | None. Write the calculation with `curve.Values`. The result is the same. |
| Draws named `"trend weights"` | `trend.z` has the same standard normal values. `trend.coefficients` has them after scaling. |
| `update.FittedGaussianProcess("trend", length, height)` | `update.FittedCurve("trend", inputs)`. It needs neither the length scale nor the height. |

To read a curve at other inputs without an update, call `fit.PredictCurve("trend", inputs)`.

### Save a curve

A file keeps the interval of the curve with its coefficients, so a later program can read the curve at new inputs:

```csharp
using var store = new MemoryStream();
smooth.Keep("trend.coefficients").Save(store);
store.Position = 0;

var atEight = ParameterDraws.Load<Posterior>(store).PredictCurve("trend", [8])["trend"];
```

In an update, call `FittedCurve` on the reloaded draws.

## Save and load

| NetMC | Axiotypic |
| --- | --- |
| `posterior.Save("fit.json")` | `using var file = File.Create("fit.axiotypic"); fit.Save(file);` |
| `Posterior.Load("fit.json")`, for a file of the same library | `ParameterDraws.Load<Posterior>(stream)`, or another type of draws |
| `Posterior.Load("fit.json")`, for a file from NetMC | `ImportedPosterior.FromNetMC(stream, PhiloxStreams.Scheme)` |
| `InvalidDataException` for a damaged file | `FormatException` |

An imported file keeps the draws, raw weights, seed, number of updates and moves, and the statistics of the original
run. You can update it straight away, and save it in the new format. The [next section](#import-a-fit-from-netmc) has an
example, and lists what the file does not say.

**A curve in a file from NetMC.** The import keeps the interval, so `CurveBasis` gives the functions. The file holds
standard normal values, which still need their scale. With a length scale ℓ and a height a, this takes the place of
`FittedGaussianProcess`:

```csharp
static Expr ImportedCurve(
    UpdateModel update, string name, HilbertSpaceBasis basis, Expr length, Expr height, double[] inputs)
{
    var frequencies = Enumerable.Range(1, basis.Count).Select(j => j * Math.PI / (2 * basis.HalfWidth)).ToArray();
    var scaled = length * Expr.Constant(frequencies);
    var spread = height * Functions.Exp(
        (0.25 * Math.Log(2 * Math.PI)) + (0.5 * Functions.Log(length)) - (0.25 * scaled * scaled));
    return CurveAt(basis, inputs, spread * update.Fitted(name + " weights"));
}

// Adds up the functions of the basis, each times its coefficient.
static Expr CurveAt(HilbertSpaceBasis basis, double[] inputs, Expr coefficients)
{
    nint[] shape = [inputs.Length, basis.Count];
    var values = new double[inputs.Length * basis.Count];
    basis.Evaluate(inputs, new TensorSpan<double>(values, shape));
    return Functions.Dot(new ReadOnlyTensorSpan<double>(values, shape), coefficients);
}
```

Pass `imported["trend weights"].CurveBasis!` as the basis. Take the length scale and height from `Fitted`, or pass the
number if the old model had a constant there. If you keep `trend weights` in the update, keep both of those too.

## Import a fit from NetMC

NetMC saves draws as JSON. `ParameterDraws.Load` rejects such a file, so import
it with a call of its own and save the result to a new file:

```csharp
using Axiotypic.Numerics.RandomNumbers;

ImportedPosterior imported;
using (var netmc = File.OpenRead("fit.json"))
{
    imported = ImportedPosterior.FromNetMC(netmc, PhiloxStreams.Scheme);
}

using (var file = new FileStream("fit.axiotypic", FileMode.CreateNew))
{
    imported.Save(file);
}

var next = imported.BeginUpdate();
next.Observe("hits", new Binomial(next.Retain("p")), Response.Binomial([7], 10));
var updated = next.Update();
```

```fsharp
open Axiotypic.Numerics.RandomNumbers

let imported =
    using (File.OpenRead "fit.json") (fun netmc -> ImportedPosterior.FromNetMC(netmc, PhiloxStreams.Scheme))

using (new FileStream("fit.axiotypic", FileMode.CreateNew)) imported.Save

let next = imported.BeginUpdate()
next.Observe("hits", Binomial(next.Retain "p"), Response.Binomial([| 7 |], 10))
let updated = next.Update()
```

The import only reads the original file. `FileMode.CreateNew` fails if the new file exists, so it cannot replace
anything. Keep the original, because only NetMC can repeat its own steps from it.

**Random numbers.** The second argument is the scheme for every later step, and `PhiloxStreams.Scheme` is the only one.
You have to name it because NetMC uses another generator, xoshiro256++. The same seed therefore gives other draws here
than in NetMC. The old seed alone cannot reproduce what NetMC would have drawn next. The import keeps the seed and the
number of updates. A later step uses them with the new scheme, unless you give another seed. An update of the imported
draws and the same update of the converted file give the same bits.

**What the file says.** The import keeps the draws, the raw log weights and the statistics of the original run.
`imported.Import` has the statistics and the number of divergences, updates and moves.

**What the file does not say.** The library does not guess:

- **The role of a variable.** Each one has `IsImported`, and no dimension, design or group keys. The file does not say
  which ones are parameters, so `Model.PredictExpectedResponse` and similar methods throw. Read the variables by name in
  `BeginUpdate`.
- **The settings, energies and warm-up of the sampler.** `Sampler` is null.
- **Earlier updates.** The file describes only the last one. If there were more, `Import.HasUnknownUpdates` is true. An
  earlier update can then have failed its weight check and moved the draws.
- **Whether a variable has a value for each training row.** `TrainingData` is therefore `Derived`.

**Moved draws.** If the weights of an update are too uneven, NetMC selects draws by weight and moves them. The draws
then have equal weights, and `Import.MoveCount` says how often the update moved each one. As with
[`ResampleAndMove`](Updates.md#resample-and-move) here, each chain selects from its own draws. The file says less about
it:

| | Imported draws that moved | Draws of `ResampleAndMove` |
| --- | --- | --- |
| Selection | Within each chain | Within each chain |
| R-hat | Yes, with two or more chains | The same, unless the source went through `Resample` |
| Effective sample size | NaN | NaN |
| `MoveDiagnostics` | None. The file has only the number of moves. | Step size, acceptance, divergences and more |

Check R-hat for every variable before you use such draws. A high value means that the chains disagree. The moves can be
too few, the original fit can be too short, or the new data can favor values that it seldom drew. More moves help only
with the first. NetMC also gives an effective sample size. The import does not, because copies of one draw need not be
neighbors, and the estimate could then be too high.

The file does not say which rows are copies of one draw. A later update therefore counts each row as separate, and its
weight check can look better than it should.

**Curves.** NetMC approximates a curve with basis functions, and saves one standard normal value for each function.
`CurveBasis` gives the functions. The curve is the sum of value × weight × function, with the weights from
`CurveBasis.Weights`. That method needs the length scale and the variance, which is the square of NetMC's amplitude. The
file does not hold either one if it was a constant in the model.

**Compare the summaries.** Without weights, the mean, standard deviation, interval, R-hat and effective sample size are
the same as in NetMC, apart from rounding and the missing sample size of moved draws. With weights, both libraries
round the Pareto tail length down. NetMC divides the weighted variance by 1 − Σw², where w are the normalized
weights. This corrects the bias of a small sample. Axiotypic omits that correction, so its standard deviation is lower.

**What fails.** A damaged file, another version or an unknown field gives a `FormatException` that starts with the same
fixed words as for [other saved files][saved-errors]. The largest file is 256 MiB unless you pass
other `SavedFileLimits`.

## Use a distribution of your own

NetMC let you derive from `Distribution`. After version 0.24.0, [`CustomDistribution`][custom] takes its place. You give
it a formula for the log density of one value, and it works for data and for priors. It can also simulate, if you supply
a function that draws a value. In version 0.24.0, add the log density to the model instead, as in the rest of this
section.

**For data.** Waiting times with an exponential distribution have the log density log(rate) − rate × time. The library
includes `Exponential`, so take this as a pattern for other distributions:

```csharp
double[] waits = [0.4, 1.7, 0.2];
var queue = new Model();
var perHour = queue.Parameter("per hour", new HalfNormal(2));
queue.AddLogDensity(Functions.Sum(Functions.Log(perHour) - (perHour * Expr.Constant(waits))));
```

In an update, call `AddLogLikelihood` instead.

**For a prior.** Declare a free parameter, which can take any real value. Turn it into the value that you want, and add
the log of the derivative. `Support` did that in NetMC.

| `Support` in NetMC | Value | Add to the log density |
| --- | --- | --- |
| `Real` | `u` | Nothing |
| `Positive` | `Functions.Exp(u)` | `u` |
| `UnitInterval` | `Functions.Logistic(u)` | `Functions.LogLogistic(u) + Functions.Log1mLogistic(u)` |

`Support.Count` marked distributions of counts, which only data can have. After version 0.25.0,
[`CustomCountDistribution`](Custom-models.md#define-a-distribution-of-counts) defines one of your own.

This is an exponential prior with rate 2:

```csharp
var u = queue.FreeParameter("log effort");
var effort = queue.Deterministic("effort", Functions.Exp(u));
queue.AddLogDensity(Math.Log(2) - (2 * effort) + u);
```

A model with `AddLogDensity` cannot draw from its prior, and the library cannot simulate such data. It also cannot score
each observation by itself. You can calculate the scores and pass them to `PointwiseLogLikelihood.FromValues`. NetMC
could not do any of this.

## What has no replacement

| NetMC | Closest option |
| --- | --- |
| A class derived from `Distribution`, and `Support`, in version 0.24.0 | [Add its log density](#use-a-distribution-of-your-own) |
| `ParetoSmoothing.Smooth`, `ParetoSmoothing.Threshold` and `SmoothedWeights` | [`ReweightLogRatios`][ratios] smooths the weights of draws. `WeightCheck` then has `ParetoK` and `Threshold`. |
| `Hsgp.ForDomain` | [The same rule, written out](#fit-a-curve) |
| Moves that start by themselves | [A check and a second call](#uneven-weights) |
| `Posterior.ToString()`, in version 0.24.0 | [A loop over the summary](#fit-and-read-the-draws) |
| `StepSize` for each draw | [A record of the tuning][tuning] |
| A random seed when you give none | Choose one yourself |

## Every NetMC type

| NetMC | Axiotypic |
| --- | --- |
| `Model` | `Model`, and `UpdateModel` for an update |
| `Dimension` | `Dimension` |
| `Expr`, `Constant` | `Expr` |
| `Functions` | `Functions` |
| `Matrix` | `ReadOnlyTensorSpan<double>`, or a `DesignMatrix` |
| `Normal`, `HalfNormal`, `LogNormal`, `Beta` | The same names |
| `Binomial`, `BetaBinomial` | The same names, with the trials in `Response.Binomial` |
| `Distribution`, `Support` | [`CustomDistribution` and `DistributionSupport`](#use-a-distribution-of-your-own), after version 0.24.0 |
| `Hsgp` | `HilbertSpaceBasis` in `Axiotypic.Statistics.GaussianProcesses` |
| `GaussianProcess` | `ApproximateGaussianProcess` |
| `ILogDensity` | `ILogDensity` in `Axiotypic.Statistics.Bayesian.Sampling` |
| `Posterior` | `Posterior`, `UpdatedPosterior`, `ResampledPosterior` or `ImportedPosterior`. All are `ParameterDraws`. |
| `PosteriorVariable` | `VariableDraws` |
| `ElementSummary` | `ElementSummary`, with more columns |
| `DrawStatistics` | `NutsDrawDiagnostics`, or `ImportedDrawDiagnostics` for a file from NetMC |
| `ChainDiagnostics` | `ChainDiagnostics` |
| `ParetoSmoothing`, `SmoothedWeights` | [None](#what-has-no-replacement) |

## Samples

All three NetMC programs are here in C# and F#. Each fits the same data as the original.

| Program | C# | F# |
| --- | --- | --- |
| [QuickStart](samples/QuickStart/README.md) | [QuickStart.cs](samples/QuickStart/QuickStart.cs) | [QuickStart.fsx](samples/QuickStart/QuickStart.fsx) |
| [GrowthCurve](samples/GrowthCurve/README.md) | [GrowthCurve.cs](samples/GrowthCurve/GrowthCurve.cs) | [GrowthCurve.fsx](samples/GrowthCurve/GrowthCurve.fsx) |
| [Updating](samples/Updating/README.md) | [Updating.cs](samples/Updating/Updating.cs) | [Updating.fsx](samples/Updating/Updating.fsx) |

## What was checked

The [plan](../docs/statistical-modelling-plan.md#when-to-switch-development) lists the conditions. Each passed with
version 0.23.0 from the [public feed](../README.md#install-a-package), in programs that do not use the source.

| Condition | Result |
| --- | --- |
| Build all three samples | All six programs, in C# and F#, build and run without divergences. Their estimates agree with NetMC. |
| Update Beta(2, 2) with 3 of 10, then 7 of 10 | The mean and variance match Beta(5, 9), then Beta(12, 12). A fit to both batches agrees. |
| Predict 20 future trials | The variance is 4 for the expected count and 8.8 for a simulated count, within the error of the simulation. |
| Read all five baseline files | The draws, weights and counts of updates and moves are right. The next update continues from the raw weights. |

The [package checks](eng/README.md#the-move-from-netmc) repeat the last three for every new version, with the
functions for curves from this guide. They also record how close each result has to be.

## What stays on NetMC

No condition failed, so no model has to stay. Keep NetMC and the original files for one purpose: to repeat an old run
draw by draw. NetMC uses the generator xoshiro256++, and this library uses Philox. A seed from the old program therefore
gives other draws here, from the same distribution.

[custom]: Custom-models.md#define-a-distribution
[design]: ../site/guides/modeling/build-a-design.qmd
[interval]: Curves.md#choose-the-interval-and-the-number-of-functions
[moves]: Updates.md#resample-and-move
[predict]: Updates.md#predict-before-and-after-an-update
[ratios]: Updates.md#supply-log-importance-ratios-directly
[tuning]: Sampling.md#record-starts-and-tuning
[saved-errors]: ../docs/saved-files.md#errors
