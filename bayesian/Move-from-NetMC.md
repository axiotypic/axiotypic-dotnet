# Move from NetMC to Axiotypic.Bayesian

This guide gives the replacement for each call of [NetMC](https://github.com/frankbuckley/netmc). It is for people who
have a program or saved draws from that library. The examples work with version 0.23.0 of `Axiotypic.Bayesian`. The
guide says where you need a later version.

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
using Axiotypic.Bayesian;
using Axiotypic.Modeling;                   // The numbers of successes and trials
using Axiotypic.Bayesian.Sampling;          // ILogDensity and NutsTermination
using Axiotypic.Numerics;                   // The import of a NetMC file
using Axiotypic.Numerics.GaussianProcesses; // Curves
using System.Numerics.Tensors;              // Curves and matrices
```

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
| `model.Compile()`, `ILogDensity`, `Dimension` | `model.Compile()`, `ILogDensity` in `Axiotypic.Bayesian.Sampling`, `CoordinateCount` |

Names can hold spaces in both. In an update, a [new variable needs a new name](#update-a-fit).

`Compile` gives the same log density and gradient as NetMC for the same coordinates. A program can check a converted
model that way before it fits anything. One compiled model is safe to use from several threads. In NetMC each thread
needed its own.

### Beta-binomial counts

NetMC takes the mean probability and the concentration. Version 0.23.0 takes the two shapes of the beta distribution,
which are mean × concentration and (1 − mean) × concentration. In the model above, this replaces `Observe`:

```csharp
Expr logOdds = average + (spread * deviation);
var concentration = model.Parameter("concentration", new LogNormal(Math.Log(10), 1));
var counts = new BetaBinomial(
    Functions.Logistic(logOdds) * concentration,
    Functions.Logistic(-logOdds) * concentration);
model.Observe("successes", counts, Response.Binomial(successes, trials));
```

Write 1 − mean as `Functions.Logistic(-logOdds)`, as in the example. If you subtract the mean from 1 instead, a mean that
rounds to 1 gives a shape of zero, and the log density is minus infinity. That happens at log odds of about 37. NetMC
handled that case itself, and so does `BetaBinomial.FromMeanAndConcentration(mean, concentration)` in versions after
0.23.0. The same versions have `Beta.FromMeanAndConcentration`.

## Write expressions

| NetMC | Axiotypic |
| --- | --- |
| `Exp`, `Log`, `LogGamma`, `Sum` | The same, in `Axiotypic.Bayesian.Functions` |
| `Sigmoid(x)` | `Functions.Logistic(x)` |
| `LogSigmoid(x)` | `Functions.LogLogistic(x)` |
| `LogOneMinus(Sigmoid(x))` | `Functions.Log1mLogistic(x)` |
| `LogOneMinus(p)` | `Functions.Log(1 - p)` |
| `Logit(p)` | `Functions.Log(p) - Functions.Log(1 - p)` |
| `Square(x)` | `x * x` |
| `x[2]`, `x[rows]` | `Functions.Gather(x, [2])`, `Functions.Gather(x, rows)` |
| `Dot(new Matrix(table), x)` | `Functions.Dot(new ReadOnlyTensorSpan<double>(table), x)`, where `table` is a `double[,]` |
| `new Constant(values)`, or an array where NetMC expects an `Expr` | `Expr.Constant(values)` |
| A number where NetMC expects an `Expr` | The same |

For a regression, a [design][design] can replace the matrix. It keeps the names of the columns, and encodes new rows in
the same way.

## Fit, and read the draws

| NetMC | Axiotypic |
| --- | --- |
| `model.Sample(draws, tune, chains, targetAccept, maxTreeDepth, seed)` | `model.Sample(new NutsOptions(seed) { Draws, Warmup, Chains, TargetAcceptance, MaxDepth })` |
| `Sample()` without a seed | None. Choose a seed, for example with `Random.Shared`. |
| `posterior["x"]`, `Draws(i)`, `ByChain(i)`, `Summary(i)` | The same. The variable is a `VariableDraws`. |
| `posterior.Summary()` | The same. Each row also has the Monte Carlo standard error, and R-hat and sample sizes from ranks. |
| `Console.WriteLine(posterior)` | None. Print the rows of `Summary()`. |
| `Chains`, `Draws`, `Seed`, `Variables` | The same |
| `Divergences` | The same for a fit. After an update, use `Sampler!.Divergences`. |
| `Statistics(chain)` | The same for a fit. After an update, use `Sampler!.Statistics(chain)`. For a file from NetMC, use `Import!.Statistics(chain)`. |
| `AcceptanceProbability`, `TreeDepth`, `Diverged` | `MeanAcceptance`, `Depth`, `Termination == NutsTermination.Divergence` |
| `LogDensity`, `LeapfrogSteps` | The same |
| `StepSize` | None in 0.23.0. In later versions, [record the tuning][tuning]. |
| `Keep("a", "b")` | The same. A repeated name is an error. |
| `Weights()` | The same |
| `IsWeighted`, `ParetoK`, `Moves` | See [uneven weights](#uneven-weights) |
| `ChainDiagnostics.SplitRHat`, `EffectiveSampleSize` | The same |

A summary covers 90% unless you pass another `level`, as in NetMC.

```csharp
foreach (var row in fit.Summary())
{
    Console.WriteLine($"{row.Name,-14} {row.Mean,8:F3} {row.Lower,8:F3} {row.Upper,8:F3} {row.RHat,6:F3}");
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
| `Hsgp.ForDomain(from, to, shortest, longest)` | None. Use the rule in the example, or a [stricter one][interval]. |
| `Centre`, `HalfWidth`, `Waves` | `Center`, `HalfWidth`, `Count` |
| `model.GaussianProcess(name, approximation, lengthScale, amplitude)` | `model.ApproximateGaussianProcess(name, inputs, basis, lengthScale, amplitude * amplitude)` |
| `curve.At(inputs)` | `curve.Values` for the inputs of the declaration, `curve.At(others)` for others |
| `curve.At(inputs, (x, h) => ...)` | None. Write the calculation with `curve.Values`. The result is the same. |
| Draws named `"trend weights"` | `trend.z` has the same standard normal values. `trend.coefficients` has them after scaling. |
| `update.FittedGaussianProcess("trend", length, height)` | `update.FittedCurve("trend", inputs)`. It needs neither the length scale nor the height. |

To read a curve at other inputs without an update, call `fit.PredictCurve("trend", inputs)`.

### Save a curve

A file has no place for the interval of a curve that this library fitted. `Save` therefore throws an exception if the
draws hold `trend.z` or `trend.coefficients`. NetMC could save them. There are two ways to do without:

- **You know the inputs.** Record the values with `Deterministic`, as `later` above, and keep those.
- **You do not know them yet.** Record a calculated copy of the coefficients, such as `1 * trend.Coefficients`. The
  program that reads the file must create the same `HilbertSpaceBasis`, so write down its three numbers. Nothing checks
  that they match.

The second way needs this function. It adds up the functions of the basis, each times its coefficient:

```csharp
static Expr CurveAt(HilbertSpaceBasis basis, double[] inputs, Expr coefficients)
{
    nint[] shape = [inputs.Length, basis.Count];
    var values = new double[inputs.Length * basis.Count];
    basis.Evaluate(inputs, new TensorSpan<double>(values, shape));
    return Functions.Dot(new ReadOnlyTensorSpan<double>(values, shape), coefficients);
}
```

Add `curves.Deterministic("trend copy", 1 * trend.Coefficients)` before the fit. Then the draws can go to a file and
back:

```csharp
using var store = new MemoryStream();
smooth.Keep("trend copy").Save(store);
store.Position = 0;

var next = ParameterDraws.Load<Posterior>(store).BeginUpdate();
next.Deterministic("trend at 8", CurveAt(basis, [8], next.Fitted("trend copy")));
var rebuilt = next.Update();
```

## Save and load

| NetMC | Axiotypic |
| --- | --- |
| `posterior.Save("fit.json")` | `using var file = File.Create("fit.axiotypic"); fit.Save(file);` |
| `Posterior.Load("fit.json")`, for a file of the same library | `ParameterDraws.Load<Posterior>(stream)`, or another type of draws |
| `Posterior.Load("fit.json")`, for a file from NetMC | `ImportedPosterior.FromNetMC(stream, PhiloxStreams.Scheme)` |
| `InvalidDataException` for a damaged file | `FormatException` |

An imported file keeps the draws, raw weights, seed, number of updates and moves, and the statistics of the original run.
You can update it straight away, and save it in the new format. [Import a fit from NetMC][import] has an example. It also
lists what the file does not say.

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
```

Pass `imported["trend weights"].CurveBasis!` as the basis. Take the length scale and height from `Fitted`, or pass the
number if the old model had a constant there. If you keep `trend weights` in the update, keep both of those too.

## Use a distribution of your own

NetMC let you derive from `Distribution`. Here that class has no counterpart, because the library must also draw from
each distribution and score each observation. [Issue 72][custom] tracks this. Add the log density to the model instead.

**For data.** Waiting times with an exponential distribution have the log density log(rate) − rate × time. Versions after
0.23.0 include `Exponential`, so take this as a pattern for other distributions:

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

`Support.Count` marked distributions of counts, which only data can have. This is an exponential prior with rate 2:

```csharp
var u = queue.FreeParameter("log effort");
var effort = queue.Deterministic("effort", Functions.Exp(u));
queue.AddLogDensity(Math.Log(2) - (2 * effort) + u);
```

A model with `AddLogDensity` cannot draw from its prior, and the library cannot simulate such data. It also cannot score
each observation by itself. In versions after 0.23.0, you can calculate the scores and pass them to
`PointwiseLogLikelihood.FromValues`. NetMC could not do any of this.

## What has no replacement

| NetMC | Closest option |
| --- | --- |
| A class derived from `Distribution`, and `Support` | [Add its log density](#use-a-distribution-of-your-own) |
| `ParetoSmoothing.Smooth`, `ParetoSmoothing.Threshold` and `SmoothedWeights` | [`ReweightLogRatios`][ratios] smooths the weights of draws. `WeightCheck` then has `ParetoK` and `Threshold`. |
| `Hsgp.ForDomain` | [The same rule, written out](#fit-a-curve) |
| A saved curve that a later program reads at new inputs | [A calculated copy of the coefficients](#save-a-curve) |
| Moves that start by themselves | [A check and a second call](#uneven-weights) |
| `Posterior.ToString()` | [A loop over the summary](#fit-and-read-the-draws) |
| `StepSize` for each draw | [A record of the tuning][tuning], after version 0.23.0 |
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
| `Distribution`, `Support` | [None](#use-a-distribution-of-your-own) |
| `Hsgp` | `HilbertSpaceBasis` in `Axiotypic.Numerics.GaussianProcesses` |
| `GaussianProcess` | `ApproximateGaussianProcess` |
| `ILogDensity` | `ILogDensity` in `Axiotypic.Bayesian.Sampling` |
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
| QuickStart | [Program.cs](samples/Axiotypic.Bayesian.Samples.QuickStart/Program.cs) | [Program.fs](samples/Axiotypic.Bayesian.Samples.QuickStart.FSharp/Program.fs) |
| GrowthCurve | [Program.cs](samples/Axiotypic.Bayesian.Samples.GrowthCurve/Program.cs) | [Program.fs](samples/Axiotypic.Bayesian.Samples.GrowthCurve.FSharp/Program.fs) |
| Updating | [Program.cs](samples/Axiotypic.Bayesian.Samples.Updating/Program.cs) | [Program.fs](samples/Axiotypic.Bayesian.Samples.Updating.FSharp/Program.fs) |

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

[custom]: https://github.com/axiotypic/axiotypic-dotnet/issues/72
[design]: ../numerics/src/Axiotypic.Modeling/README.md
[import]: src/Axiotypic.Bayesian/README.md#import-a-fit-from-netmc
[interval]: src/Axiotypic.Bayesian/README.md#choose-the-interval-and-the-number-of-functions
[moves]: src/Axiotypic.Bayesian/README.md#resample-and-move
[predict]: src/Axiotypic.Bayesian/README.md#predict-before-and-after-an-update
[ratios]: src/Axiotypic.Bayesian/README.md#supply-log-importance-ratios-directly
[tuning]: src/Axiotypic.Bayesian/README.md#record-starts-and-tuning
