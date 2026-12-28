# Axiotypic.Bayesian

Build a Bayesian model from expressions and sample it with NUTS. Then check the fit, predict, compare models, update with
new data and save the draws. See the [design builder][modeling] for the shared schema, observations and contrasts.
Version 0.22.0 and earlier do not include this package.

F# callers can use the graph directly or compose models with the optional [computation expression][fsharp], which is in
a package of its own.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Guides

| Guide | Topics |
| --- | --- |
| [Choose a likelihood](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Likelihoods.md) | Continuous data, several measurements per row, regressions, counts, categories, ranges and number types |
| [Write your own distributions and expressions](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Custom-models.md) | Custom densities, functions for expressions, sums over a few possibilities and how a model runs |
| [Choose and check priors](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Priors.md) | Distributions and bounds, order of the inputs, prior checks and sensitivity to the prior |
| [Model groups](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md) | Fitted and new groups, which group a rate describes and averages over a population |
| [Fit curves with Gaussian processes](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Curves.md) | Exact and approximate curves |
| [Read the draws](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Posterior-draws.md) | Summaries, credible intervals, names, tables and reports |
| [Check convergence and sampling precision](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Convergence.md) | Sampling warnings, Monte Carlo error, effective sample size and energy |
| [Control the sampler](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Sampling.md) | Target acceptance, records and progress, the parts of NUTS and random streams |
| [Predict and check outcomes](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Predictions.md) | New rows, predictive checks, calibration and a mediator |
| [Update a posterior with new evidence](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Updates.md) | New data, new groups, resampling and moves |
| [Save and reload draws](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Saved-draws.md) | Prediction after a reload, ArviZ and what a file holds |
| [Compare models](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Model-comparison.md) | LOO, WAIC, rankings and evidence |
| [Score held-out data](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Held-out-data.md) | New groups, refits, influence, cross-validation, forecasts and LOO calibration |
| [Move from NetMC](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Move-from-NetMC.md) | The replacement for each call and the import of a saved fit |

## Predict the next nine tosses

In the globe example from *Statistical Rethinking* by Richard McElreath, you toss a globe and catch it nine times.
Your finger lands on water six times. Suppose the tosses are independent given a fixed probability of water, p.
A uniform prior on p gives equal probability to intervals of equal width. What counts would we expect in nine new
tosses, before and after learning from the six hits?

```csharp
using Axiotypic.Bayesian;
using Axiotypic.Modeling;

var model = new Model();
var p = model.Parameter("p", new Beta(1, 1));
model.Observe("water", new Binomial(p), Response.Binomial([6], 9));

var prior = model.SamplePrior(20_000, 1);
var before = model.Simulate(prior, 2)["water"].Draws();
var fit = model.Sample(new NutsOptions(3) { Chains = 4, Draws = 2000 });
var expected = model.PredictExpectedResponse(fit)["water"].Draws();
var after = model.Simulate(fit, 4)["water"].Draws();
Console.WriteLine($"Divergences {fit.Divergences}");
Console.WriteLine(fit.Summary());
Console.WriteLine($"Mean hits before observing the data {before.Average():F2}");
Console.WriteLine($"Posterior mean of 9p {expected.Average():F2}, mean replicated hits {after.Average():F2}");
```

In F#, the same graph gives the same table.

```fsharp
open System
open Axiotypic.Bayesian
open Axiotypic.Modeling

let model = Model()
let p = model.Parameter("p", Beta(1., 1.))
model.Observe("water", Binomial(p), Response.Binomial(ReadOnlySpan<int> [| 6 |], 9))
let fit = model.Sample(NutsOptions(3UL, Chains = 4, Draws = 2000))
printfn "Divergences %d" fit.Divergences
printfn "%O" (fit.Summary())
```

One run gave this table. The draws of p had a standard deviation of 0.137. The Monte Carlo standard error of the
estimated mean was much smaller, about 0.0026.

```text
90% central interval

name   mean     sd      5%     95%    mcse  ess bulk  ess tail   rhat
----  -----  -----  ------  ------  ------  --------  --------  -----
p     0.639  0.137  0.4015  0.8487  0.0026      2746      2928  1.002
```

- `Parameter` declares an unknown quantity and its prior. Here `Beta(1, 1)` is uniform. A prior can also depend on
  earlier parameters. `Observe` registers evidence. `SamplePrior` ignores that evidence. Simulating from these prior
  draws gives `before`. Every count from 0 through 9 has probability 1/10.
- `Sample` uses the evidence to produce a `Posterior` containing joint draws. Check divergences, R-hat and effective
  sample sizes
  [before interpreting the draws](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Convergence.md). Six
  hits and three misses give a Beta(7, 4) posterior with mean 7/11.
- At each draw, `PredictExpectedResponse` gives the expected count 9p. `Simulate` replicates the row with fresh binomial
  noise. The replicated count has a beta-binomial distribution. Both arrays have theoretical mean 63/11. Their
  variances are 189/121 and 420/121 respectively. The second includes the variation in nine actual tosses.
- Use `Outcome` for different prediction rows, such as a different number of trials. Use `Deterministic` to record
  a calculation, such as the probability of at least one hit. Neither operation adds evidence.

Run the [Globe sample in C# or F#](https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/samples/Globe). See
the [F# version with predictions][fsharp-globe],
[how to read the table](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Posterior-draws.md#read-a-summary-table)
and the [checks against exact results][globe-tests].

[Translate models from *Statistical Rethinking*](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Rethinking/README.md)
pairs the book's R notation with C# and F#, and fits four more kinds of model.

## Start with a complete program

The multilevel QuickStart estimates a success rate for each of eight groups and how much the groups vary. It compares
[four rates](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md#which-group-does-the-rate-describe),
[estimates a plan's success rate](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md#average-over-a-reference-population)
and checks the answers after loading the saved draws. Run the [C# file-based app][quickstart-csharp] or
[F# script][quickstart-fsharp] from the repository root. Both commands build the local libraries as needed.

```shell
dotnet run --file bayesian/samples/QuickStart/QuickStart.cs -c Release --
dotnet fsi --exec bayesian/samples/QuickStart/QuickStart.fsx
```

Start with `RankNormalizedRHat`. Look for a finite value close to 1. The classic split statistic, `RHat`, can miss
differences in spread when the chains have the same mean. In the [unequal-spread test][unequal-spread], every half-chain
has mean zero. Classic split R-hat is 0.99. Ranking the distances from the median reveals the difference in spread and
raises rank-normalized R-hat to 1.87.

Effective sample size (ESS) estimates how many independent draws would give similar precision. Check bulk ESS for the
center of the distribution and tail ESS for the ends of the interval. In the first table, the rows from `zeroRate`
onward come from updates. They report ESS for the mean and show `NaN` for the
[rank diagnostics](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Convergence.md).

To see how the choice of prior affects predictions before the model sees the data,
[compare two priors for the spread](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Priors.md#check-the-prior-for-a-new-group).

Two more programs follow children's scores on a test. Both use synthetic data and repeat their predictions from
saved draws. Replace `QuickStart` in both the folder and file names to run either sample.

- **GrowthCurve** ([C#][growth-curve-csharp], [F#][growth-curve-fsharp]) fits a straight line plus a smooth
  departure. Compare the log odds, the expected score and one child's score at each age. The file keeps the curve
  at the seven reporting ages, so it can answer the same questions after loading.
- **Updating** ([C#][updating-csharp], [F#][updating-fsharp]) predicts for a new child before any tests and again
  after each of three tests. Compare the last prediction with a fit that includes all the children.

The
[Mediation example](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Predictions.md#simulate-a-mediator-and-an-outcome)
follows a change in one input through two responses. The
[CustomDistribution sample](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Custom-models.md#define-a-distribution)
separates a sensor's bias from the noise in a single reading.

Two samples show how to sum over a small set of possibilities. [ChangeYear][change-year] estimates when the rate
of coal mining accidents changed. [NormalMixture][normal-mixture] estimates which instrument gave each reading.

## Compile Gaussian regression

```csharp
using Axiotypic.Bayesian;
using Axiotypic.Modeling;

double[] x = [-1, 0, 1];
double[] y = [2, 3, 6];
var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();

var offset = Offset.Fixed([1d, -1, 2]);
var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity, offset);
var model = new Model();
var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
model.Observe("y", spec, beta, standardDeviation: 1);
var mean = spec.PredictMean(beta);
var change = Contrast.Difference(design, 2, 0).Evaluate(beta);

var target = model.Compile();
var gradient = new double[target.CoordinateCount];
double joint = target.Evaluate([1, 2], gradient); // -14.094692666023, gradient [5, -3]
```

The effective observations after subtracting offsets are [1, 4, 4]. The symbolic mean includes the
offset. The contrast acts on the encoded rows alone. Use these expressions in additional graph
operations. A prediction matrix requires its own offsets when training used them.

The model checks the schema identity, row count and finite inputs at construction. The gradient is in
declaration order. Inspect `target.Parameters` for each block's offset, length, optional dimension
and transform (`Identity`, `Log`, `Logit` or `ScaledLogit`). A compiled model captures the graph as it stands.
Adding another factor later leaves earlier compilations unchanged.

## Fit hierarchical models

This grouped binomial example fits one population line and a pair of deviations per school. The six synthetic
observations illustrate the API. Estimating a covariance reliably takes more groups and within-group variation.

```csharp
using Axiotypic.Bayesian;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using static Axiotypic.Modeling.Formulas.SeriesFormula;

var age10 = Series.Create([-1d, -1, 0, 1, 1, 0], name: "age10");
var school = Series.Create(["B", "A", "C", "B", "C", "A"], name: "school",
    categories: new CategorySet<string>(["C", "A", "B"]));
var successes = Series.Create([3, 4, 5, 7, 8, 5], name: "successes");
var line = Intercept + age10;
var spec = Binomial(successes, 10).On(line + (line | school));
var prior = GaussianGroupPrior.Correlated(
    scales: [new HalfNormal(1), new HalfNormal(0.5)],
    correlation: CorrelationPrior.Lkj(eta: 2));

var model = new Model();
var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
var u = model.GroupEffects("school", spec.Varying[0], prior);
model.Observe("successes", spec, beta, varying: [u]);
var probability = spec.PredictMean(beta, varying: [u]);
model.Deterministic("p", probability);

var fit = model.Sample(new NutsOptions(123) { Chains = 2, Warmup = 500, Draws = 500 });
var rho = fit["school.correlation"].Summary();
```

The local design defines coefficient order. Each block gets one scale prior per column. It can be any
continuous distribution that gives only positive values, such as `HalfNormal` or `LogNormal`. A single
coefficient uses `GaussianGroupPrior.Diagonal(new HalfNormal(1))`. For independent intercepts and slopes use
`Varying(line, school, Covariance.Diagonal)` and `GaussianGroupPrior.Diagonal(new HalfNormal(1), new HalfNormal(0.5))`.
Give each crossed or nested block its own name and pass all effects to `Observe` in declaration order. Gaussian
observations also need `standardDeviation:`. The linear predictor includes the offset and all deviations once, before
the inverse link. To record the log odds of success, use `spec.LinearPredictor(beta, varying: [u])`.
`PredictMean` gives the probability per trial. `PredictExpectedResponse` gives the expected number of successes.
If `Observe` takes deviations of your own as `additionalPredictor`, pass them to `LinearPredictor` or `PredictMean`
too, because adding them after the inverse link gives another value.

For each group the non-centered deviations are `diag(scale) L z`, where the entries of `z` have independent
standard normal priors. The graph gathers the relevant deviations by key and multiplies by the local columns.
`school.intercept.effect` and `school.slope.effect` each contain one value per declared group in fitted key order. A
summary shows the key, such as `school.slope.effect[C]`. With several slopes the names use `slope1`, `slope2` and so on
in local column order. Corresponding `.scale` and `.z` draws are available.

The [LKJ construction][lkj] uses one logit per partial
correlation. `school.correlation.logits` stores these coordinates. `school.correlation` stores ordinary correlations
in strict lower-triangle row order. With three coefficients the pairs are (1,0), (2,0), (2,1). The transformed density
includes the Jacobian once. Both prior simulation and NUTS use this parameterization.

## Evidence

The [tests][tests] compare densities with separate calculations, gradients with finite differences, and the sampler with
exact and published posteriors. The [validation page][validation] says what these checks can and cannot find.

[change-year]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/ChangeYear/README.md
[normal-mixture]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/NormalMixture/README.md
[modeling]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Modeling/README.md
[fsharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian.FSharp/README.md
[fsharp-globe]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian.FSharp/README.md#predict-the-next-nine-tosses
[globe-tests]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Bayesian.Tests/GlobeTests.cs
[quickstart-csharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/QuickStart/QuickStart.cs
[unequal-spread]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Bayesian.Tests/RankDiagnosticsTests.cs
[quickstart-fsharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/QuickStart/QuickStart.fsx
[growth-curve-csharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/GrowthCurve/GrowthCurve.cs
[growth-curve-fsharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/GrowthCurve/GrowthCurve.fsx
[updating-csharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Updating/Updating.cs
[updating-fsharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Updating/Updating.fsx
[lkj]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/multiple-varying-slopes.md#implement-the-lkj-prior
[tests]: https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/test/Axiotypic.Bayesian.Tests
[validation]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/numerical-validation.md
