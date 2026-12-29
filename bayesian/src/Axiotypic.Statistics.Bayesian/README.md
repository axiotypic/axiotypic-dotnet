# Axiotypic.Statistics.Bayesian

Build a Bayesian model from expressions and sample it with NUTS. Then check the fit, predict, compare models, update with
new data and save the draws. See the [design builder][modeling] for the shared schema, observations and contrasts.
Versions 0.23.0 and 0.24.0 call this package `Axiotypic.Bayesian`. Earlier versions do not include it.

F# callers can use the graph directly or compose models with the optional [computation expression][fsharp], which is in
a package of its own.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error `AXNU0001`,
because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide][browser] shows how.

## Guides

The first examples are below. The guides have the rest, and most show both C# and F#.

| Guide | What it covers |
| --- | --- |
| [Choose a likelihood][likelihoods] | Continuous data, several measurements per row, regressions, counts, categories, ranges and number types |
| [Choose and check priors][priors] | Distributions and bounds, the order of inputs, prior checks and how much the prior matters |
| [Model groups][groups] | Fitted and new groups, which group a rate describes and averages over a population |
| [Fit curves with Gaussian processes][curves] | Exact and approximate curves |
| [Write your own distributions and expressions][custom-models] | Custom densities, functions, sums over a few possibilities and how a model runs |
| [Check convergence and sampling precision][convergence] | Sampling warnings, R-hat, effective sample size, Monte Carlo error and energy |
| [Read the draws][draws] | Summaries, credible intervals, element names, tables and reports |
| [Control the sampler][sampling] | Target acceptance, records and progress, the parts of NUTS and random streams |
| [Predict and check outcomes][predictions] | New rows, predictive checks, calibration and a mediator |
| [Update a posterior with new evidence][updates] | New data, new groups, resampling and moves |
| [Save and reload draws][saved] | Prediction after a reload, ArviZ, log likelihoods and what a file holds |
| [Compare models][comparison] | LOO, WAIC, rankings and evidence |
| [Score held-out data][held-out] | New groups, refits, influence, cross-validation, forecasts and LOO calibration |
| [Run logistic regression from an analysis plan][plans] | A method and prior set before the data, what to record, repeated draws and saved settings |
| [Move from NetMC][netmc] | The replacement for each call and the import of a saved fit |

## Predict the next nine tosses

In the globe example from *Statistical Rethinking* by Richard McElreath, you toss a globe and catch it nine times.
Your finger lands on water six times. Suppose the tosses are independent given a fixed probability of water, p.
A uniform prior on p gives equal probability to intervals of equal width. What counts would we expect in nine new
tosses, before and after learning from the six hits?

```csharp
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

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
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Modeling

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
  sample sizes [before interpreting the draws](#check-convergence-and-sampling-precision). Six hits and three misses
  give a Beta(7, 4) posterior with mean 7/11.
- At each draw, `PredictExpectedResponse` gives the expected count 9p. `Simulate` replicates the row with fresh binomial
  noise. The replicated count has a beta-binomial distribution. Both arrays have theoretical mean 63/11. Their
  variances are 189/121 and 420/121 respectively. The second includes the variation in nine actual tosses.
- Use `Outcome` for different prediction rows, such as a different number of trials. Use `Deterministic` to record
  a calculation, such as the probability of at least one hit. Neither operation adds evidence.

Run the [Globe sample in C# or F#][globe]. See the [F# version with predictions][fsharp-globe],
[how to read the table][table] and the [checks against exact results][globe-tests].

[Translate models from *Statistical Rethinking*][rethinking]
pairs the book's R notation with C# and F#, and fits four more kinds of model.

## Check convergence and sampling precision

This section and the next three continue the globe example. Check a fit before you use its draws.

```csharp
var check = fit.CheckSampling();
Console.WriteLine(check);
```

The check looks for steps where the sampler failed, chains that disagree and too few effective draws. `Passed` is true
only when every check ran and found no problem. That does not prove that the sampler reached every region. All the
chains can miss the same one. The [guide][convergence] lists the limits and says what to do about each warning.

The draws also have a Monte Carlo error, which falls as you take more of them.
`fit["p"].ProbabilityPrecision(v => v > 0.5)` estimates the probability that water covers more than half the globe, with
[its error][precision].

## Predict means and simulate outcomes

Suppose you toss the globe 20 more times. Declare the new row and use the same fit.

```csharp
model.Outcome("next", new Binomial(p), trials: [20]);
var expectedHits = model.PredictExpectedResponse(fit)["next"].Summary();
var simulatedHits = model.Simulate(fit, 5)["next"].Summary();
```

Both have a mean of about 12.7 hits. The standard deviation of the expected count is about 2.8, from the uncertainty in
p alone. That of the simulated count is about 3.5, because it adds the variation of 20 actual tosses. See the
[guide][predictions] for [new rows of a regression][new-rows] and for [checks of a model][checks] against the data.

## Update a posterior with new evidence

Ten more tosses give seven hits. Use them without another fit.

```csharp
var batch = fit.BeginUpdate();
batch.Observe("more", new Binomial(batch.Retain("p")), Response.Binomial([7], 10));
var updated = batch.Update();
Console.WriteLine(updated.Summary());
if (updated.UpdateDiagnostics.RefitRecommended)
    Console.WriteLine("Fit the model again with all the data.");
```

The update gives each draw a weight, the likelihood of the new data at that draw. The exact posterior is Beta(14, 7),
with mean 2/3. Supply only the new data, because the draws already hold the first nine tosses. If few draws agree with
the new data, their weights are too uneven and `RefitRecommended` is true. The [guide][updates] also adds a new group.

## Save and reload draws

```csharp
using (var file = File.Create("globe.axiotypic"))
{
    fit.Save(file);
}

using var saved = File.OpenRead("globe.axiotypic");
var loaded = ParameterDraws.Load<Posterior>(saved);
```

A reloaded fit gives the same summaries, updates and simulated outcomes, bit for bit, with the same version of the
library on the same platform. A file does not hold the model or its data, so keep the code that declares the model. It
can reveal some of the data, for example through group names. See [what a file holds][saved] before you share one.

## Compile Gaussian regression

```csharp
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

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
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;
using Axiotypic.DataFrames;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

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

`(line | school)` gives each school its own intercept and slope, as deviations from the common line. The fit estimates
how much schools vary and how the two deviations go together. `fit["school.slope.effect"]` holds the deviation of each
school's slope. The guide to [groups][groups] explains the parameters and predicts for these schools and for new ones.

## Compare predictive accuracy

Do these 20 made-up counts vary more than a Poisson model allows? Fit two models and compare how well each predicts a
count that it has not seen. The scores estimate this from one fit per model.

```csharp
var counts = Response.Poisson([3, 0, 10, 0, 5, 1, 2, 6, 0, 4, 1, 12, 2, 0, 7, 3, 1, 8, 0, 5]);
var ranking = ModelRanking.Create(new Dictionary<string, PredictiveScore>
{
    ["Poisson"] = Score((_, mean) => new Poisson(mean)),
    ["negative binomial"] = Score((m, mean) =>
        new NegativeBinomial(mean, m.Parameter("precision", new Exponential(0.5)))),
});
Console.WriteLine(ranking);

PredictiveScore Score(Func<Model, Expr, CountDistribution> law)
{
    var candidate = new Model();
    candidate.Observe("events", law(candidate, candidate.Parameter("mean", new Gamma(2, 1))), counts);
    return candidate.LogLikelihood(candidate.Sample(new NutsOptions(1)), "events").Loo();
}
```

```text
Models ranked by PSIS-LOO on 20 units, best first.

Model                ELPD  Difference  Paired SE  Weight  Warnings
-----------------  ------  ----------  ---------  ------  --------
negative binomial  -49.40        0.00       0.00    1.00         0
Poisson            -63.11      -13.71       6.28    0.00         0
```

A higher expected log predictive density (`ELPD`) is better. The Poisson model scores 13.7 lower, which is more than
twice the standard error of the difference. The guides explain [each column][ranking] and how to
[leave out a whole group][new-group].

## Run a sample

Each program below has a C# and an F# version. Run it from the root of the repository. Both commands build the local
libraries as needed. For another sample, replace `QuickStart` in both the folder and the file name.

```shell
dotnet run --file bayesian/samples/QuickStart/QuickStart.cs -c Release --
dotnet fsi --exec bayesian/samples/QuickStart/QuickStart.fsx
```

- **[QuickStart][quickstart]** estimates a success rate for each of eight groups and how much the groups vary. It
  compares [four rates][group-rates], [estimates a plan's success rate][population] and checks the answers after loading
  the saved draws.
- **[GrowthCurve][growth-curve]** fits a straight line plus a smooth departure to children's scores on a test. The data
  are synthetic. Compare the log odds, the expected score and one child's score at each age.
- **[Updating][updating]** predicts a new child's score before any tests and again after each of three tests. Compare the
  last prediction with a fit that includes all the children.
- **[Mediation][mediation]** follows a change in one input through two responses. The [guide][mediation-guide] explains
  the calculation.
- **[CatchRates][catch-rates]** gives each angler a rate of their own and predicts the catch of a known angler and of a
  new one. It compares three laws for counts that vary more than a Poisson.
- **[CustomDistribution][custom]** separates a sensor's bias from the noise in a single reading.
- **[ChangeYear][change-year]** estimates when the rate of coal mining accidents changed, and
  **[NormalMixture][normal-mixture]** which instrument gave each reading. Both sum over a small set of possibilities.

The [samples folder][samples] has more.

## Random streams

The same seed gives the same draws with the same version of the library on the same runtime and hardware, whatever the
number of threads. Record the version with the seed. Each chain and each kind of operation has
[a stream of its own][streams].

## Evidence

The [tests][tests] compare densities with separate calculations, gradients with finite differences, and the sampler with
exact and published posteriors. The [validation page][validation] says what these checks can and cannot find.

[likelihoods]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Likelihoods.md
[priors]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Priors.md
[groups]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md
[curves]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Curves.md
[custom-models]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Custom-models.md
[convergence]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Convergence.md
[draws]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Posterior-draws.md
[sampling]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Sampling.md
[predictions]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Predictions.md
[updates]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Updates.md
[saved]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Saved-draws.md
[comparison]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Model-comparison.md
[held-out]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Held-out-data.md
[plans]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Analysis-plans.md
[netmc]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Move-from-NetMC.md
[table]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Posterior-draws.md#read-a-summary-table
[precision]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Convergence.md#check-the-precision-of-a-reported-statistic
[new-rows]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Predictions.md#predict-at-new-rows
[checks]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Predictions.md#check-each-observed-response
[ranking]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Model-comparison.md#rank-several-models
[new-group]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Held-out-data.md#score-an-entire-new-group
[group-rates]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md#which-group-does-the-rate-describe
[population]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md#average-over-a-reference-population
[mediation-guide]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Predictions.md#simulate-a-mediator-and-an-outcome
[streams]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Sampling.md#random-streams
[catch-rates]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/CatchRates/README.md
[change-year]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/ChangeYear/README.md
[normal-mixture]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/NormalMixture/README.md
[modeling]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Modeling/README.md
[fsharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian.FSharp/README.md
[fsharp-globe]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian.FSharp/README.md#predict-the-next-nine-tosses
[globe-tests]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Statistics.Bayesian.Tests/GlobeTests.cs
[tests]: https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/test/Axiotypic.Statistics.Bayesian.Tests
[validation]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/numerical-validation.md
[quickstart]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/QuickStart/README.md
[growth-curve]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/GrowthCurve/README.md
[updating]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Updating/README.md
[mediation]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Mediation/README.md
[custom]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/CustomDistribution/README.md
[samples]: https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/samples
[globe]: https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/samples/Globe
[rethinking]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Rethinking/README.md
[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app
