# Axiotypic.Statistics.Bayesian

Use this package to estimate unknown quantities from data and predict new observations. A Bayesian model combines
a **prior** (what you assume about the unknowns before seeing the data) with a **likelihood** (how well each choice
of those unknowns explains the observations). The resulting distribution of the unknowns given the data is the
**posterior**.

Build the model in C# or F# and call `Sample`. The No-U-Turn Sampler (NUTS) uses the slope of the log density to
explore the posterior. It runs several sequences called *chains*. Each retained step gives a *draw*, one set of
values for all the unknowns together. Check the chains before using their draws to summarize uncertainty, make
predictions or compare models.

See the [design builder][modeling] for regression inputs, observations and contrasts.
Versions 0.23.0 and 0.24.0 call this package `Axiotypic.Bayesian`. Earlier versions do not include it.

F# callers can use the graph directly or compose models with the optional [computation expression][fsharp], which is in
a package of its own.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error `AXNU0001`,
because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide][browser] shows how.

## Guides

The first examples are below. The guides have the rest, and most show both C# and F#.
If you use 0.27.0, see the [table of old and new calls][migration] for counts, copies, diagnostics and maximum likelihood.

| Guide | What it covers |
| --- | --- |
| [Choose a likelihood][likelihoods] | Continuous data, several measurements per row, regressions, counts, categories, ranges and number types |
| [Choose and check priors][priors] | Distributions and bounds, parameter names in PyMC, R and SciPy, priors set through probabilities, the order of inputs, prior checks and how much the prior matters |
| [Model groups][groups] | Fitted and new groups, which group a rate describes, averages over a population and effects that add up to zero |
| [Fit curves with Gaussian processes][curves] | Exact and approximate curves |
| [Write your own distributions and expressions][custom-models] | Custom densities, functions, sums over a few possibilities, best-fit estimates and how a model runs |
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
var before = model.Simulate(prior, 2)["water"].Summary().Mean;
Console.WriteLine($"Mean hits before observing the data {before:F2}");

var fit = model.Sample(new NutsOptions(3) { Chains = 4, Draws = 2000 });
Console.WriteLine(fit.CheckSampling()); // Read this before the estimates.
Console.WriteLine(fit.Summary());
var expected = model.PredictExpectedResponse(fit)["water"].Summary().Mean;
var after = model.Simulate(fit, 4)["water"].Summary().Mean;
Console.WriteLine($"Posterior mean of 9p {expected:F2}, mean replicated hits {after:F2}");
```

The F# version calls the same API. The numbers such as `3UL` are seeds for the random number generator.

```fsharp
open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Modeling

let model = Model()
let p = model.Parameter("p", Beta(1., 1.))
model.Observe("water", Binomial(p), Response.Binomial(ReadOnlySpan<int> [| 6 |], 9))

let prior = model.SamplePrior(20_000, 1UL)
let before = model.Simulate(prior, 2UL).["water"].Summary().Mean
printfn "Mean hits before observing the data %.2f" before

let fit = model.Sample(NutsOptions(3UL, Chains = 4, Draws = 2000))
printfn "%O" (fit.CheckSampling()) // Read this before the estimates.
printfn "%O" (fit.Summary())
let expected = model.PredictExpectedResponse(fit).["water"].Summary().Mean
let after = model.Simulate(fit, 4UL).["water"].Summary().Mean
printfn "Posterior mean of 9p %.2f, mean replicated hits %.2f" expected after
```

One run gave this table. Read the 5% and 95% columns as the ends of a central 90% credible interval. Given
this model and the six hits, about 90% of the posterior probability for p lies between 0.402 and 0.849.

```text
90% central interval

name   mean     sd      5%     95%    mcse  ess bulk  ess tail  rank R-hat
----  -----  -----  ------  ------  ------  --------  --------  ----------
p     0.639  0.137  0.4015  0.8487  0.0026      2746      2928       1.002

Limits interpolate between sorted draws (Linear).
```

- `Parameter` declares an unknown quantity and its prior. Here `Beta(1, 1)` is uniform. A prior can also depend on
  earlier parameters. `Observe` registers evidence. `SamplePrior` ignores that evidence. Simulating from these prior
  draws gives `before`. Every count from 0 through 9 has probability 1/10.
- `Sample` uses the evidence to produce a `Posterior` containing joint draws. `CheckSampling` looks for problems with the
  chains. Read its result [before the estimates](#check-convergence-and-sampling-precision). The likelihood is
  proportional to p⁶(1 − p)³, one factor of p per hit and one of (1 − p) per miss. Multiplying by the uniform prior
  gives a Beta(1 + 6, 1 + 3) posterior. Its exact mean is 7/11, close to the sampled mean of 0.639.
- At each draw, `PredictExpectedResponse` gives the expected count 9p. `Simulate` replicates the row with fresh binomial
  noise. The replicated count has a beta-binomial distribution. Both counts have theoretical mean 63/11. Their
  variances are 189/121 and 420/121 respectively. The second includes the variation in nine actual tosses.
- `Summary().Mean` uses the weight of each draw. The weights are equal here, but an
  [update](#update-a-posterior-with-new-evidence) changes them. `ToArray()` returns the values without the weights, so
  their plain average would then be wrong. For one number alone, call [`Mean()`, `StandardDeviation()` or
  `Median()`][single-estimates].
- Use `Outcome` for different prediction rows, such as a different number of trials. Use `Deterministic` to record
  a calculation, such as the probability of at least one hit. Neither operation adds evidence. Use
  [`Calculate`][calculate] for a quantity that you think of after the fit.

Run the [Globe sample in C# or F#][globe]. See the [F# version with predictions][fsharp-globe],
[how to read the table][table] and the [checks against exact results][globe-tests].

[Translate models from *Statistical Rethinking*][rethinking]
pairs the book's R notation with C# and F#, and fits four more kinds of model.

## Check convergence and sampling precision

This section and the next three continue the globe example. Check a fit before you use its draws. The example printed
the result of the check. You can also test it in code.

```csharp
var check = fit.CheckSampling();
if (!check.Passed)
    Console.WriteLine("Read the warnings before you use the draws.");
```

```fsharp
let check = fit.CheckSampling()

if not check.Passed then
    printfn "Read the warnings before you use the draws."
```

The check looks for steps where the sampler failed, chains that disagree and too few effective draws. `Passed` is true
only when every check ran and found no problem. That does not prove that the sampler reached every region. All the
chains can miss the same one. A fit with one chain never passes, because nothing shows whether another start would
agree. Nor does a fit with fewer than 20 warm-up steps, unless `AdaptMass` is false. The sampler cannot then learn a scale
for each parameter. The [guide][convergence] lists the limits and says what to do about each warning.
[`SampleWithRepairs`][repairs] tries those changes that leave the model as it is, and records each fit.

- R-hat compares variation across and within chains. Values near 1 suggest agreement.
- Neighboring draws can be similar. Effective sample size (ESS) estimates how many independent draws would give
  comparable precision. Bulk ESS describes the main part of the distribution and tail ESS describes its extremes.
- The posterior standard deviation (0.137) describes uncertainty about p. The Monte Carlo standard error (MCSE,
  0.0026) describes the sampling error in the estimate of its mean. More effective draws reduce this error.

A different estimate has its own [sampling error][precision]. For example, how likely is it that p exceeds 0.5?
Estimate this probability by the fraction of draws above 0.5.

```csharp
var chance = fit["p"].ProbabilityPrecision(v => v > 0.5);
Console.WriteLine($"{chance.Estimate:F3} (MCSE {chance.MonteCarloStandardError:F3})");
```

```fsharp
let chance = fit["p"].ProbabilityPrecision(fun v -> v > 0.5)
printfn "%.3f (MCSE %.3f)" chance.Estimate chance.MonteCarloStandardError
```

This run gave 0.832 with a Monte Carlo standard error of 0.007. The exact probability from Beta(7, 4) is 0.828125.

## Predict means and simulate outcomes

Suppose you toss the globe 20 more times. Declare the new row and use the same fit.

```csharp
model.Outcome("next", new Binomial(p), trials: [20]);
var expectedHits = model.PredictExpectedResponse(fit)["next"].Summary();
var simulatedHits = model.Simulate(fit, 5)["next"].Summary();
```

```fsharp
model.Outcome("next", Binomial(p), trials = ReadOnlySpan<int> [| 20 |])
let expectedHits = model.PredictExpectedResponse(fit).["next"].Summary()
let simulatedHits = model.Simulate(fit, 5UL).["next"].Summary()
```

Both have a mean of about 12.7 hits. The standard deviation of the expected count is about 2.8, from the uncertainty in
p alone. That of the simulated count is about 3.5, because it adds the variation of 20 actual tosses. See the
[guide][predictions] for [new rows of a regression][new-rows] and for [checks of a model][checks] against the data.

## Update a posterior with new evidence

Suppose you observe seven hits in ten more tosses. Try updating the fit by reusing the original draws.

```csharp
var batch = fit.BeginUpdate();
batch.Observe("more", new Binomial(batch.Retain("p")), Response.Binomial([7], 10));
var updated = batch.Update();
Console.WriteLine(updated.Summary());
if (updated.UpdateDiagnostics.RefitRecommended)
    Console.WriteLine("Fit the model again with all the data.");
```

```fsharp
let batch = fit.BeginUpdate()
batch.Observe("more", Binomial(batch.Retain("p")), Response.Binomial(ReadOnlySpan<int> [| 7 |], 10))
let updated = batch.Update()
printfn "%O" (updated.Summary())

if updated.UpdateDiagnostics.RefitRecommended then
    printfn "Fit the model again with all the data."
```

Each draw starts with equal weight. The update multiplies it by the likelihood of the new data at that draw.
By default it tries to smooth the largest weights before normalizing them to sum to one. Only add the new tosses.
The fit already accounts for the first nine. The exact posterior is Beta(7 + 7, 4 + 3), with mean 2/3.

If a few draws carry most of the weight, estimates can be unstable. Inspect the effective sample size and the weight
diagnostics. `RefitRecommended` flags a failed weight check in this or an earlier update. The [guide][updates] also
shows how to add a new group.

## Save and reload draws

To keep the log likelihood for later scoring, compute it with the original fit and include it when saving.

```csharp
var toSave = fit.WithLogLikelihoods(model.LogLikelihood(fit, "water"));
using (var file = File.Create("globe.axiotypic"))
{
    toSave.Save(file);
}

using var saved = File.OpenRead("globe.axiotypic");
var loaded = ParameterDraws.Load<Posterior>(saved);
var water = loaded.LogLikelihood("water");
```

```fsharp
open System.IO

let toSave = fit.WithLogLikelihoods(model.LogLikelihood(fit, "water"))

let saveGlobe () =
    use file = File.Create("globe.axiotypic")
    toSave.Save(file)

let loadGlobe () =
    use saved = File.OpenRead("globe.axiotypic")
    ParameterDraws.Load<Posterior>(saved)

saveGlobe ()
let loaded = loadGlobe ()
let water = loaded.LogLikelihood("water")
```

Here `water` has one log likelihood per draw for the **whole count** of six hits in nine tosses. The model has
one observed row. You cannot recompute its log likelihood from reloaded draws with `model.LogLikelihood`.

Save `fit` directly if you only need draws and sampling information. Keep the model code and data for prediction.
To reproduce simulations, use the same model, settings, seeds, library version and platform. Group names and log
likelihoods can reveal data. See [what a file holds][saved] before sharing a file.

For a regression, `model.Compile().ToPredictor(fit, "name")` makes a [small file for predictions][small-file]. A program
that loads it does not need this package, the model or the data.

## Compile Gaussian regression

Suppose y is normal with standard deviation 1 and mean intercept + slope × x + offset. Each offset is known.
The coefficients have independent standard normal priors. Use `Compile` to evaluate the log density and its
gradient (the derivative with respect to each coordinate) at a point you choose.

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

```fsharp
open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Modeling

let x = [| -1.; 0.; 1. |]
let y = [| 2.; 3.; 6. |]
let design = DesignMatrixBuilder().Intercept().Continuous("x", ReadOnlySpan x).Build()
let offset = Offset.Fixed(ReadOnlySpan [| 1.; -1.; 2. |])
let spec = RegressionSpec(design, Response.Gaussian(y), Link.Identity, offset)
let model = Model()
let beta = model.Coefficients("beta", design.Schema, Normal(0., 1.))
model.Observe("y", spec, beta, standardDeviation = Expr.FromDouble 1.)
let mean = spec.PredictMean(beta)
let change = Contrast.Difference(design, 2, 0).Evaluate(beta)

let target = model.Compile()
let gradient = Array.zeroCreate<float> target.CoordinateCount
let joint = target.Evaluate(ReadOnlySpan [| 1.; 2. |], Span gradient)
```

At intercept 1 and slope 2, the means are [0, 0, 5]. The last mean exceeds the first by 5. The contrast
`change` uses the design rows alone, so it gives 2 × (1 − (−1)) = 4. The extra 1 comes from the difference
in offsets. Supply offsets for new rows too.

The residuals (observations minus means) are [2, 3, 1]. For the intercept, add them and subtract the intercept
for its prior, giving 6 − 1 = 5. For the slope, multiply each residual by x before adding and subtract the
slope, giving −2 + 0 + 1 − 2 = −3. This gives the gradient [5, −3] of the log joint density.

A compiled model captures the graph as it stands. Adding another factor later leaves earlier compilations
unchanged. For other models, check `target.Parameters` for the order and transformation of the coordinates
(`Identity`, `Log`, `Logit` or `ScaledLogit`). For a `Mixed` block, use `TransformAt` for each column.

## Estimate a probability and the dose that gives it

With a straight line on the link scale, you can ask either how often a response occurs at a given dose or what dose
gives a specified probability. For example, LD25 is the dose where the probability reaches 0.25. Use the same link for
the observations and the target.

| Link | Probability at predictor x | Predictor at probability 0.25 |
| --- | --- | ---: |
| Logit | `Functions.Logistic(x)` | −ln(3) |
| Probit | `Functions.Phi(x)` | −0.6744897501960817 |
| Complementary log-log | `Functions.InverseCloglog(x)` | ln(−ln(0.75)) |

Here the intercept is the predictor at dose 2. Record both answers on each joint draw so that the intercept and
slope stay paired.

```csharp
var dose = new Model();
var center = dose.Parameter("center", new Normal(0, 1));
var slope = dose.Parameter("slope", new Normal(0, 1));
var p = Functions.InverseCloglog(center + slope * new double[] { -1, 0, 1 });
dose.Observe("responses", new Binomial(p), Response.Binomial([2, 7, 15], 20));
dose.Deterministic("p2", Functions.InverseCloglog(center));
dose.Deterministic("ld25", 2 + (Math.Log(-Math.Log(0.75)) - center) / slope);
var draws = dose.Sample(new NutsOptions(1065));
var median = draws["ld25"].QuantilePrecision(0.5);
```

```fsharp
let dose = Model()
let center = dose.Parameter("center", Normal(0., 1.))
let slope = dose.Parameter("slope", Normal(0., 1.))
let p = Functions.InverseCloglog(center + slope * [| -1.; 0.; 1. |])
dose.Observe("responses", Binomial(p), Response.Binomial([| 2; 7; 15 |], 20))
dose.Deterministic("p2", Functions.InverseCloglog center) |> ignore
dose.Deterministic("ld25", 2. + (log (-log 0.75) - center) / slope) |> ignore
let draws = dose.Sample(NutsOptions 1065UL)
let median = draws["ld25"].QuantilePrecision 0.5
```

A slope near zero can give a dose far outside the observed range. A zero slope makes the inverse undefined. If the
calculation gives a nonfinite value, projection reports the variable, chain, draw and element. Keep the original chain
order for `QuantilePrecision`. Check `median.Failure` before using `median.MonteCarloStandardError`, which is in dose
units. To add a log probability directly, use `Functions.LogInverseCloglog` even where the probability rounds to zero.

## Fit hierarchical models

This grouped binomial example fits one population line and a pair of deviations per school. The six synthetic
observations illustrate the API. Estimating a covariance reliably takes more groups and within-group variation.
Here `PredictMean` gives a probability per trial. Multiply by ten to get the expected number of successes in a row.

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
Console.WriteLine(fit.CheckSampling());
var rho = fit["school.correlation"].Summary();
```

```fsharp
open Axiotypic.DataFrames
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let age10 = Series.Create([| -1.; -1.; 0.; 1.; 1.; 0. |], name = "age10")
let school =
    Series.Create(
        [| "B"; "A"; "C"; "B"; "C"; "A" |],
        name = "school",
        categories = CategorySet<string>([| "C"; "A"; "B" |])
    )

let successes = Series.Create([| 3; 4; 5; 7; 8; 5 |], name = "successes")
let line = Intercept + Effect age10
let spec = Binomial(successes, 10).On(line + Varying(line, school))
let prior = GaussianGroupPrior.Correlated([| HalfNormal 1.; HalfNormal 0.5 |], CorrelationPrior.Lkj 2.)
let model = Model()
let beta = model.Coefficients("beta", spec.Design.Schema, Normal(0., 1.))
let u = model.GroupEffects("school", spec.Varying[0], prior)
model.Observe("successes", spec, beta, varying = [| u |])
let probability = spec.PredictMean(beta, varying = [| u |])
model.Deterministic("p", probability) |> ignore

let fit = model.Sample(NutsOptions(123UL, Chains = 2, Warmup = 500, Draws = 500))
printfn "%O" (fit.CheckSampling())
let rho = fit["school.correlation"].Summary()
```

`(line | school)` in C# and `Varying(line, school)` in F# give each school its own deviations from the common
intercept and slope on the log odds scale. Schools share a distribution of deviations, so a school with little
data borrows information from the others. This is called partial pooling.

The half-normal priors describe the standard deviations of the two school effects. The correlation
describes whether schools with higher intercepts also tend to have steeper slopes. The LKJ prior here favors
correlations near zero. Check the sampling report before interpreting this short run. Read the slope deviations
from `fit["school.slope.effect"]`. The [groups guide][groups] shows how to predict for new schools. It also shows how to
[sample the coefficients of each school][group-means], which works better with many rows per school.

## Predict counts for a returning hunter and a new hunter

Suppose 38 hunters report counts over 1,302 trips. How many events would we expect over ten more trips for the first
hunter, who reported zero, and for someone new of the same age? The [C#][hunters-cs] and [F#][hunters-fs] examples
use fictional data. Each row gives one hunter's age in years, positive number of trips and nonnegative count.

Center age at the mean across hunters, 40 years here. Square the difference in years. Give the intercept, slope and
quadratic coefficient independent normal priors with mean zero and variance 1,000 in these units. `Normal` takes the
standard deviation. `Gamma` takes shape and rate. The precision governs variation between hunters on the log scale.

```csharp
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

int[] Blocks(int first, int middle, int last) =>
    [.. Enumerable.Repeat(first, 12), .. Enumerable.Repeat(middle, 14), .. Enumerable.Repeat(last, 12)];

var ages = Blocks(30, 40, 50);
var trips = Blocks(20, 33, 50);
int[] counts =
[
    0, 1, 1, 2, 2, 3, 3, 3, 4, 5, 7, 10,
    2, 3, 4, 5, 6, 7, 7, 8, 9, 10, 12, 14, 16, 21,
    1, 2, 3, 4, 5, 5, 6, 7, 8, 10, 13, 18,
];

var years = Expr.Constant<int>(ages) - ages.Average();
var model = new Model();
var prior = new Normal(0, Math.Sqrt(1000));
var intercept = model.Parameter("intercept", prior);
var slope = model.Parameter("slope", prior);
var quadratic = model.Parameter("quadratic", prior);
var eta = intercept + slope * years + quadratic * years * years;
var precision = model.Parameter("precision", new Gamma(shape: 0.001, rate: 0.001));
var sd = model.Deterministic("sd", 1 / Functions.Sqrt(precision));
var hunters = new Dimension("hunter", ages.Length);
var z = model.Parameter("z", new Normal(0, 1), hunters);
var effect = model.Deterministic("effect", sd * z);
var logTrips = Expr.Constant(Offset.LogExposure<int>(trips).Values);
model.Observe("counts", new Poisson(Functions.Exp(logTrips + eta + effect)), Response.Poisson(counts));
```

This is the noncentered form. For the centered form replace the two lines declaring `z` and `effect` with
`var effect = model.Parameter("effect", new Normal(0, sd), hunters);`. Both give the same distribution of rates. If you
add `ParameterCoordinates.Standardized` as a fourth argument, that line declares the noncentered form too. See [how to
choose][parameter-form]. `Coefficients` takes the same argument [for slopes with an estimated scale][slopes].

The [independent calculation][hunter-checks] gives posterior means of −0.005899 per year squared for the quadratic
coefficient and 0.56023 for the standard deviation of the log rate. These are Bayesian estimates for the fictional data.

```csharp
var fresh = model.Parameter("fresh", new Normal(0, 1));
var knownRate = Functions.Exp(eta[0] + effect[0]);
var newRate = Functions.Exp(eta[0] + sd * fresh);
model.Deterministic("marginalRate", Functions.Exp(eta[0] + sd * sd / 2));
model.Outcome("known", new Poisson(10 * knownRate), 1);
model.Outcome("new", new Poisson(10 * newRate), 1);
```

Start the quadratic coefficient near zero. A starting value of 1 would multiply the rate at age 30 by exp(100).
The fourth coordinate is log precision. Check the chains before reading the expected counts or the predictive
intervals, which include Poisson variation.

```csharp
var target = model.Compile();
var options = new NutsOptions(4502) { Chains = 4, Warmup = 1000, Draws = 20_000 };
var starts = Enumerable.Range(0, options.Chains).Select(chain =>
{
    var position = new double[target.CoordinateCount];
    position[0] = -2 + 0.2 * chain;
    position[2] = -0.003 * chain;
    position[3] = 0.5 * chain;
    return position;
}).ToArray();
var fit = target.Sample(options, starts);
var check = fit.CheckSampling();
Console.WriteLine(check);
if (!check.Passed) return;

var expected = model.PredictExpectedResponse(fit);
var countsAfter = model.Simulate(fit, 4503);
foreach (var name in new[] { "known", "new" })
{
    var interval = countsAfter[name].Summary();
    Console.WriteLine($"{name}, expected count at first draw {expected[name].ToArray(element: 0)[0]:F2}");
    Console.WriteLine($"90% predictive interval {interval.Lower} to {interval.Upper}");
}
```

One run gave 90% predictive intervals of 0 to 3 events for the returning hunter and 0 to 5 for the new hunter.
The returning hunter keeps the fitted effect. The new hunter gets one fresh effect per draw, shared across all ten
trips. The observations give no information about `fresh`, so it retains its standard normal distribution.

At fixed coefficients and standard deviation σ, averaging over the fresh effect gives the rate per trip
exp(η + σ²/2). Read it from `fit["marginalRate"]`. Setting the effect to zero gives the median rate exp(η).
Putting the average rate into a single Poisson distribution would lose the variation between hunters. Use predictive
quantiles to describe counts across posterior draws. With this gamma prior on precision, the [mean for a new hunter
over the full posterior][hunter-checks] is infinite even though the mean at each fixed σ is finite.

The normal effect makes the rate lognormal. Mixing a Poisson count over a **gamma rate** gives a negative binomial
instead. Even when both count mixtures have mean 2 and variance 4, the probabilities of zero are about 0.229 for the
lognormal mixture and 0.25 for the gamma mixture. A fixed Poisson mean of 2 gives variance 2 and probability 0.135.
For example, set η to log(0.2) − log(1.5)/2 and σ² to log(1.5). A returning hunter with effect log 2 has an expected
3.27 events in ten trips. A new hunter averages 2 events over ten trips after integrating out the effect. The
[CatchRates sample][catch-rates] fits all three count models to one set of data and ranks them.

## Compare predictive accuracy

Do these 20 made-up counts vary more than a Poisson model allows? Fit two models and compare how well each predicts a
count that it has not seen. The scores estimate this from one fit per model.

```csharp
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

var counts = Response.Poisson([3, 0, 10, 0, 5, 1, 2, 6, 0, 4, 1, 12, 2, 0, 7, 3, 1, 8, 0, 5]);
var ranking = ModelRanking.Create(new Dictionary<string, PredictiveScore>
{
    ["Poisson"] = Score((_, mean) => new Poisson(mean)),
    ["negative binomial"] = Score((m, mean) =>
        new NegativeBinomial(mean: mean, precision: m.Parameter("precision", new Exponential(rate: 0.5)))),
});
Console.WriteLine(ranking);

PredictiveScore Score(Func<Model, Expr, CountDistribution> law)
{
    var candidate = new Model();
    candidate.Observe("events", law(candidate, candidate.Parameter("mean", new Gamma(shape: 2, rate: 1))), counts);
    return candidate.LogLikelihood(candidate.Sample(new NutsOptions(1)), "events").Loo();
}
```

```fsharp
open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Modeling

let values = [| 3; 0; 10; 0; 5; 1; 2; 6; 0; 4; 1; 12; 2; 0; 7; 3; 1; 8; 0; 5 |]
let counts = Response.Poisson(ReadOnlySpan values)

let score (law: Model -> Expr -> CountDistribution) =
    let candidate = Model()
    let mean = candidate.Parameter("mean", Gamma(shape = 2., rate = 1.))
    candidate.Observe("events", law candidate mean, counts)
    let fit = candidate.Sample(NutsOptions 1UL)
    candidate.LogLikelihood(fit, "events").Loo()

let poisson = score (fun _ mean -> Poisson(mean))
let negative = score (fun m mean -> NegativeBinomial(mean = mean, precision = m.Parameter("precision", Exponential(rate = 0.5))))
let ranking = ModelRanking.Create(dict [ "Poisson", poisson; "negative binomial", negative ])
printfn "%O" ranking
```

```text
Models ranked by PSIS-LOO on 20 units, best first.

Model                ELPD  Difference  Paired SE  Weight  Warnings
-----------------  ------  ----------  ---------  ------  --------
negative binomial  -49.40        0.00       0.00    1.00         0
Poisson            -63.11      -13.71       6.28    0.00         0
```

Leave-one-out cross-validation (LOO) asks how much probability a model gives each count when fitted to the other
19. Pareto-smoothed importance sampling (PSIS) approximates those fits by reweighting the draws. Check the
warnings to see where that approximation may be unreliable.

Adding the log probabilities gives the estimated expected log predictive density (ELPD). Higher is better.
The Poisson model scores 13.7 lower, more than twice the standard error of the difference. This error uses
the paired differences for the same counts. A weight of 1.00 means that the predictive mixture relies
almost entirely on the negative binomial model. These weights describe how to combine predictions.
The guides explain [each column][ranking] and how to [leave out a whole group][new-group].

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
- **[CatchRates][catch-rates]** fits three models of how anglers differ to the same counts, ranks them and compares their
  predictions for a new angler.
- **[LaunchRisk][launch-risk]** asks how much a conclusion about shuttle launches depends on the link, on one launch and
  on the prior. It checks the sampler with a grid and with weighted draws, and compares three links by their evidence.
- **[ItemResponse][item-response]** estimates how hard each word is, how well it separates children and how able each
  child is. It then scores new children and looks for pairs of words that the model does not explain.
- **[CustomDistribution][custom]** separates a sensor's bias from the noise in a single reading.
- **[Diffusion][diffusion]** uses choices and response times to estimate how fast evidence builds up and how much of it
  a person wants before choosing. It also shows how a mistake in a custom density gives a false answer.
- **[BehaviorModels][behavior-models]** has models of forgetting, signal detection and learning from rewards. A table
  pairs the usual ideas with C# and F#.
- **[StudyPlanning][study-planning]** finds how many pupils a study needs if its analysis is Bayesian. It simulates many
  studies and counts how many reach a goal, such as a narrow interval.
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
[slopes]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Priors.md#estimate-the-scale-of-several-slopes
[parameter-form]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md#make-the-same-choice-for-any-normal-or-student-t-prior
[group-means]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md#choose-what-the-sampler-moves
[curves]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Curves.md
[custom-models]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Custom-models.md
[convergence]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Convergence.md
[repairs]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Convergence.md#let-the-library-try-the-changes
[draws]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Posterior-draws.md
[migration]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Posterior-draws.md#move-from-0270
[sampling]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Sampling.md
[predictions]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Predictions.md
[updates]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Updates.md
[saved]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Saved-draws.md
[small-file]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Saved-draws.md#make-a-small-file-for-predictions
[comparison]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Model-comparison.md
[held-out]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Held-out-data.md
[plans]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Analysis-plans.md
[netmc]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Move-from-NetMC.md
[table]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Posterior-draws.md#read-a-summary-table
[single-estimates]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Posterior-draws.md#get-a-mean-standard-deviation-or-median
[precision]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Convergence.md#check-the-precision-of-a-reported-statistic
[new-rows]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Predictions.md#predict-at-new-rows
[calculate]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Predictions.md#calculate-another-quantity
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
[modeling]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/build-a-design.html
[fsharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian.FSharp/README.md
[fsharp-globe]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian.FSharp/README.md#predict-the-next-nine-tosses
[globe-tests]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Statistics.Bayesian.Tests/GlobeTests.cs
[hunters-cs]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Statistics.Bayesian.Tests/HunterTests.cs
[hunters-fs]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Statistics.Bayesian.FSharp.Tests/HunterTests.fs
[hunter-checks]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#hunter-counts
[tests]: https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/test/Axiotypic.Statistics.Bayesian.Tests
[validation]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/numerical-validation.md
[quickstart]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/QuickStart/README.md
[growth-curve]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/GrowthCurve/README.md
[updating]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Updating/README.md
[mediation]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Mediation/README.md
[launch-risk]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/LaunchRisk/README.md
[item-response]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/ItemResponse/README.md
[custom]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/CustomDistribution/README.md
[diffusion]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Diffusion/README.md
[behavior-models]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/BehaviorModels/README.md
[study-planning]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/StudyPlanning/README.md
[samples]: https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/samples
[globe]: https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/samples/Globe
[rethinking]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Rethinking/README.md
[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app
