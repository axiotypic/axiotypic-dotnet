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
  sample sizes [before interpreting the draws](#check-convergence-and-sampling-precision). Six hits and three misses
  give a Beta(7, 4) posterior with mean 7/11.
- At each draw, `PredictExpectedResponse` gives the expected count 9p. `Simulate` replicates the row with fresh binomial
  noise. The replicated count has a beta-binomial distribution. Both arrays have theoretical mean 63/11. Their
  variances are 189/121 and 420/121 respectively. The second includes the variation in nine actual tosses.
- Use `Outcome` for different prediction rows, such as a different number of trials. Use `Deterministic` to record
  a calculation, such as the probability of at least one hit. Neither operation adds evidence.

Run the [Globe sample in C# or F#](https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/samples/Globe).
See the [F# version with predictions][fsharp-globe], [how to read the table](#read-a-summary-table) and the
[checks against exact results][globe-tests].

[Translate models from *Statistical Rethinking*](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Rethinking/README.md)
pairs the book's R notation with C# and F#, and fits four more kinds of model.

## Start with a complete program

The multilevel QuickStart estimates a success rate for each of eight groups and how much the groups vary. It compares
[four rates](#which-group-does-the-rate-describe), [estimates a plan's success rate](#average-over-a-reference-population)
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
[rank diagnostics](#check-convergence-and-sampling-precision).

To see how the choice of prior affects predictions before the model sees the data,
[compare two priors for the spread](#check-the-prior-for-a-new-group).

Two more programs follow children's scores on a test. Both use synthetic data and repeat their predictions from
saved draws. Replace `QuickStart` in both the folder and file names to run either sample.

- **GrowthCurve** ([C#][growth-curve-csharp], [F#][growth-curve-fsharp]) fits a straight line plus a smooth
  departure. Compare the log odds, the expected score and one child's score at each age. The file keeps the curve
  at the seven reporting ages, so it can answer the same questions after loading.
- **Updating** ([C#][updating-csharp], [F#][updating-fsharp]) predicts for a new child before any tests and again
  after each of three tests. Compare the last prediction with a fit that includes all the children.

The [Mediation example](#simulate-a-mediator-and-an-outcome) follows a change in one input through two responses.
The [CustomDistribution sample](#define-a-distribution) separates a sensor's bias from the noise in a single reading.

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

## Pass other number types

Observations, constants, and the inputs and query points of a Gaussian process can have any number type that implements
`INumberBase<T>`, such as `int`, `float` or `decimal`. The library converts each value to `double` once and then
calculates as before. Every result is a `double`.

```csharp
using Axiotypic.Bayesian;

int[] days = [0, 1, 2, 3];
float[] change = [1f, 0.2f, -0.7f, -0.4f];

var model = new Model();
var mean = model.Parameter("mean", new Normal(0, 1));
model.Observe("change", new Normal(mean, 1), change);
// An alternative model for the same measurements.
var trend = new Model();
var length = trend.Parameter("length", new HalfNormal(1));
trend.ObserveGaussianProcess("trend", days, change, length, variance: 1, noiseVariance: 0.1);
```

The conversion can round. A `double` has 53 bits of precision, so a `long` beyond 2⁵³ or a `decimal` such as `0.1m` can
change slightly. A value that is missing, not finite or out of range for a `double` raises `ArgumentException` with the
name of the argument. The failed call adds nothing to the model.

These calls accept other types:

- `Observe` with a continuous distribution on `Model`, `ModelScope` and `UpdateModel`
- `Expr.Constant` with a vector
- `GaussianProcess` and `ObserveGaussianProcess` on `Model` and `ModelScope`, and `PredictGaussianProcess` on `Model`
- `ApproximateGaussianProcess` on `Model` and `ModelScope`, and `At` on the curve that it returns
- `PredictCurve` on any draws, and `FittedCurve` on `UpdateModel`
- `GaussianProcess.Condition`, `At` on a latent process, and each prediction method of a `ConditionedGaussianProcess`

In C#, a collection expression that fits `double`, such as `[1, 2]`, still means doubles. In F#, wrap an array of another
type in a span, as in `model.Observe("change", distribution, ReadOnlySpan change)`. An array of floats needs no span. F#
calls `GaussianProcessExtensions.Condition` for other types, because it cannot see a static extension member from C#.

## Compile logistic regression

```csharp
var counts = new RegressionSpec(design, Response.Binomial([2, 4, 7], 10), Link.Logit);
var logistic = new Model();
var effects = logistic.Coefficients("beta", design.Schema, new Normal(0, 2));
logistic.Observe("hits", counts, effects);
var probabilities = counts.PredictMean(effects);
var binomialTarget = logistic.Compile();
```

Use the same overload with `Response.Bernoulli`. The graph evaluates the two log probabilities
directly from the linear predictor, including any offset. Each row contributes its log binomial
coefficient once. The symbolic mean is a probability per trial.

## Compile Poisson regression

```csharp
var events = new RegressionSpec(design, Response.Poisson([0, 2, 4]), Link.Log,
    Offset.LogExposure([1d, 2, 1]));
var poisson = new Model();
var rates = poisson.Coefficients("beta", design.Schema, new Normal(0, 1));
poisson.Observe("events", events, rates);
var expectedCounts = events.PredictMean(rates);
```

The graph uses the log mean directly in the log mass and includes the log factorial. The mean is the expected count over
the supplied exposure. A non-finite exponential rejects the position during evaluation. For a rate of another form, such
as a background plus a slope times x, see [Fit counts with any rate](#fit-counts-with-any-rate).

## Fit exact Gaussian processes

Use one-dimensional finite inputs. The default kernel is squared exponential. `GaussianProcessKernel.Matern32` and
`GaussianProcessKernel.Matern52` live in `Axiotypic.Numerics.GaussianProcesses`. All three use a positive length
scale and a positive **variance**. The Gaussian observation noise is also a variance. Square an amplitude or standard
deviation once when translating a model.

### Integrate out a Gaussian curve

```csharp
double[] x = [0, 0.5, 1, 1.5];
double[] y = [1, 0.2, -0.7, -0.4];
var model = new Model();
var length = model.Parameter("length", new HalfNormal(1));
var amplitude = model.Parameter("amplitude", new HalfNormal(1));
var intercept = model.Parameter("intercept", new Normal(0, 1));
model.ObserveGaussianProcess("response", x, y, length, amplitude * amplitude,
    noiseVariance: 0.04, mean: intercept);

var draws = model.Sample(new NutsOptions(42) { Chains = 4, Warmup = 500, Draws = 1000 });
var prediction = model.PredictGaussianProcess("response", draws, [0.25, 0.75], seed: 101);
var mean = prediction["mean"].Summary(0);
var future = prediction["observed"].Summary(0);
```

`ObserveGaussianProcess` contributes one normalized joint log density. Its reverse pass
propagates through the triangular solve and Cholesky factorization to the mean, length
scale, variance and noise variance. `LogLikelihood` treats the entire response vector as
one deletion unit. Deleting a single row would require a different conditional calculation.

`PredictExpectedResponse` returns the marginal response mean at the training inputs. `Simulate` draws
a fresh joint response for each parameter draw, including the training diagonal
adjustment and observation noise. Use `model.Simulate(model.SamplePrior(100, 41), 42)`
for a prior predictive check. Neither operation conditions the curve on the observed values.

`PredictGaussianProcess` conditions on the training data separately for each parameter draw. It preserves the source
weights and chain and draw order. The default mean is zero. A scalar training mean carries over to queries. For a
vector mean, pass `queryMean` evaluated on the new rows. The result contains conditional `mean`, `latentVariance` and
`observationVariance` for each query. With a seed it also contains a joint `latent` sample and `observed` values with
additional independent noise. Use the simulated values to summarize predictive uncertainty. The spread of conditional
means alone omits the conditional variance. Seeded predictions leave NaN for draws with zero normalized weight,
including underflow. Unseeded predictions retain recoverable draws with finite log weights.

For new locations, pass `query` and, if needed, `queryMean` to the original `Model`. Adding an `Outcome` or a
`Deterministic` calculation also leaves the fitted density unchanged. Adding evidence changes it.
`PredictGaussianProcess` rejects a fit from a different density with `ArgumentException` for `source`. This
includes reweighted, updated and resampled draws that still refer to that fit in memory. `Keep` preserves the check.

To use new weights or selected rows, keep the original `Model` with its training data. Call `BeginUpdate` on the
draws, retain all the model parameters, add the extra evidence to the batch and call `Update`. Adding that evidence
to the base model as well requires a refit. A compiled snapshot alone cannot make Gaussian process queries.
Prior draws have no fitted density. [Reloaded draws](#save-and-reload-draws) use the checks described below.

### Sample a latent curve

For a non-Gaussian likelihood, declare the joint support up front. The curve uses one
standard normal coordinate per distinct point in first-appearance order. The result
retains the independent coordinates as `trend.z` and curve values as `trend`.

```csharp
var model = new Model();
var length = model.Parameter("length", new HalfNormal(1));
var trend = model.GaussianProcess("trend", [0, 0.5, 1, 1.5], length, variance: 1, jitter: 1e-9);
var eta = trend.At([0, 1, 1, 1.5]);
model.Observe("score", new Normal(eta, 0.2), [1, -0.5, -0.7, -0.4]);
model.Deterministic("midpoint", trend.At([0.5]));
```

`Values` follows declaration order. `At` gathers any subset of the declared points, including repeats. A repeated point
shares one latent value. The graph accumulates all its derivatives. Include prediction points before sampling a latent
curve. For arbitrary new inputs after fitting a Gaussian likelihood use the marginal model above.

### Condition at fixed parameters

```csharp
var fit = GaussianProcess.Condition([0, 1], [1, -1],
    lengthScale: 1 / Math.Sqrt(2 * Math.Log(2)), variance: 1, noiseVariance: 0.5);
var joint = fit.PredictJointLatent([0, 1]);
var curve = joint.Sample(new Axiotypic.Numerics.RandomNumbers.Philox(81));
```

This example has mean `[0.5, -0.5]`, latent variances `5/16`, covariance `1/16` and observation variances `13/16`.
`Predict` computes means only. `PredictLatent` and `PredictObservations` give a mean and variance at each point.
Use `PredictJointLatent` for a curve or `PredictJointObservations` for noisy observations when you need the covariance
between points. Only these joint predictions have `HasCovariance` set to true. Both `Covariance` and `Sample` throw
`InvalidOperationException` on a marginal prediction.

If you receive a prediction from another function, check it before drawing a curve. Sampling uses pivoted Cholesky to
handle repeated inputs and noiseless interpolation.

```csharp
if (prediction.HasCovariance)
{
    var values = prediction.Sample(rng);
}
```

```fsharp
if prediction.HasCovariance then
    let values = prediction.Sample(rng)
    printfn "%A" values
```

Exact conditioning requires quadratic training storage and cubic factorization time. No approximation or jitter is
selected automatically. Repeated training inputs in a marginal model require positive observation noise or explicit
jitter. Jitter adjusts the training diagonal only. A latent curve applies jitter once per distinct support point.
Smooth kernels on dense grids often need explicit jitter, especially with a prior on the length scale. A failed
factorization rejects a proposed position during sampling, and a random starting point. NUTS stops if it finds no
valid start in 100 tries or if a given start fails. A failure also stops fixed conditioning, `SamplePrior` for a
latent curve and `PredictGaussianProcess` at a prior draw. The error names the process, except in fixed conditioning.
From `PredictGaussianProcess` it also names the chain and draw, whatever the cause. Choose jitter in variance
units relative to the kernel variance.

`ClampedVariances` counts negative prediction variances rounded to zero within the estimated roundoff bound. This bound
accounts for amplification by the interpolation weights. Larger negative variances fail. Joint sampling compares each
remaining positive pivot with the original predictive variance at that query. A point far from the training data can
have much more uncertainty than a nearby point.

See [the conditioning equations][conditioning], [Murray's Cholesky derivatives](https://arxiv.org/abs/1602.07527) and
[the independent checks][curve-tests].

## Fit an approximate curve

`ApproximateGaussianProcess` approximates a curve with a squared exponential kernel by a weighted sum of sine waves on
an interval. With n distinct inputs and m waves, an evaluation of the density costs about n × m operations. The exact
latent curve above needs about n³. Use the approximation for many distinct inputs, for any likelihood.

```csharp
using Axiotypic.Bayesian;
using Axiotypic.Modeling;
using Axiotypic.Numerics.GaussianProcesses;

double[] age = [0, 2, 2, 4, 5, 7, 9, 10];
var recovered = Response.Binomial([1, 2, 3, 6, 7, 8, 6, 5], 10);

var model = new Model();
var level = model.Parameter("level", new Normal(0, 1.5));
var length = model.Parameter("length", new LogNormal(logMean: Math.Log(4), logStandardDeviation: 0.25));
var sd = model.Parameter("sd", new HalfNormal(1));
var basis = new HilbertSpaceBasis(center: 5, halfWidth: 19, count: 16);
var trend = model.ApproximateGaussianProcess("trend", age, basis, lengthScale: length, variance: sd * sd);
model.Observe("recovered", new Binomial(Functions.Logistic(level + trend.Values)), recovered);
model.Deterministic("grid", trend.At([0, 2.5, 5, 7.5, 10]));
var fit = model.Sample(new NutsOptions(17));
```

```fsharp
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp
open Axiotypic.Modeling
open Axiotypic.Numerics.GaussianProcesses

let age = [| 0.; 2.; 2.; 4.; 5.; 7.; 9.; 10. |]
let recovered = Response.Binomial([| 1; 2; 3; 6; 7; 8; 6; 5 |], 10)
let basis = HilbertSpaceBasis(center = 5., halfWidth = 19., count = 16)

let model =
    build (
        bayes {
            let! level = parameter "level" (Normal(0., 1.5))
            let logLength = log 4.
            let! length = parameter "length" (LogNormal(logLength, 0.25))
            let! sd = parameter "sd" (HalfNormal 1.)
            let! trend = approximateGaussianProcess "trend" age basis length (sd * sd)
            do! observeSuccesses "recovered" (Binomial(Functions.Logistic(level + trend.Values))) recovered
            let! _ = deterministic "grid" (trend.At [| 0.; 2.5; 5.; 7.5; 10. |])
            return ()
        }
    )

let fit = model.Sample(NutsOptions(17UL))
```

- **The parameters.** The length scale and variance can be parameters with any prior, calculations or numbers. Two
  curves can share one. The variance is not a standard deviation, so square a standard deviation once.
- **The inputs.** `Values` has one value per input, in order. Rows with the same input share one value, which the
  model evaluates once. `At` gives the same curve at other inputs, which need not be known in advance. An input
  outside the interval raises `ArgumentOutOfRangeException`, because the waves say nothing about the curve there.
- **The mean.** The curve varies around zero. Add a level or a regression to it, as above.
- **What the draws keep.** `trend.z` holds independent standard normals. `trend.coefficients` holds the multiplier of
  each wave, lowest frequency first. The `Dimension` of both holds the `Basis` and the `Kernel`, and stays with them
  through `Keep`, `Reweight`, `ReweightLogRatios`, `Resample` and updates. The draws do not hold the values at the
  inputs. To keep them, pass `trend.Values` to `Deterministic`.

### Choose the interval and the number of functions

Two choices set the accuracy. Let r be the largest distance from the center to an input, now or in a later prediction.
Let L be the half-width, m the number of functions and ℓ the length scale.

| Rule | Half-width L at least | Count m at least | Error in the covariance |
| --- | --- | --- | --- |
| Rule of thumb | the larger of 1.2 r and 3.2 ℓ | 1.75 L / ℓ | No bound. The authors found it by simulation. |
| Bound | r + 2ℓ | 2 L / ℓ | At most 0.5% of the variance |
| Stricter bound | r + 3ℓ | 4 L / ℓ | At most 10⁻⁷ of the variance |

The rule of thumb is from section 4 of [Riutort-Mayol and others (2023)](https://doi.org/10.1007/s11222-022-10167-2). It
can fail badly at the farthest input. With r = 1, ℓ = 0.375, L = 1.2 and m = 6, which meet the rule, the curve there has
43% of the right variance. Use a bound if the ends of the data matter. The two bounds hold in exact arithmetic at a
given length scale, and [`HilbertSpaceBasis`][basis] gives their source.

The length scale is usually unknown. Take the half-width for the longest plausible value and the count for the
shortest. In the example, 95% of the prior for `length` lies between about 2.5 and 6.5, and r is 5. The bound asks for
L = 5 + 2 × 6.5 = 18 and, with L rounded up to 19, for m = 2 × 19 / 2.5 = 15.2, which the example rounds up to 16.

After the fit, check the draws of the length scale against the basis. The bound turned around gives the range where the
error is at most 0.5% of the variance: from 2 L / m to (L − r) / 2. In the example that is 2.4 to 7.

```csharp
var farthest = 5.0; // The largest distance from the center to an input.
var shortest = 2 * basis.HalfWidth / basis.Count;
var longest = (basis.HalfWidth - farthest) / 2;
var outside = fit["length"].Probability(value => value < shortest || value > longest);
```

```fsharp
let farthest = 5. // The largest distance from the center to an input.
let shortest = 2. * basis.HalfWidth / float basis.Count
let longest = (basis.HalfWidth - farthest) / 2.
let outside = fit["length"].Probability(fun value -> value < shortest || value > longest)
```

`outside` is the posterior probability of a length scale outside that range. The library does not calculate it,
because it does not know the inputs of later predictions, and the length scale can be a calculation. If the
probability is more than you accept, or many draws lie close to an end, change the basis and fit again. Use more
functions if the draws are too short, and a wider interval with more functions if they are too long.

- **Too few functions.** The waves are too slow to follow a curve that turns quickly. The curve comes out too smooth,
  and its uncertainty is too small. With m = L / (2ℓ), the average variance over the interval is less than 57% of the
  right one. The estimated length scale can also be too long.
- **An interval that is too tight.** Every wave is zero at both ends. Near an end the curve is pulled to zero, and its
  uncertainty is too small. More functions do not correct that.
- **More than you need.** The result does not suffer, but each function adds a parameter and time.

### Predict and update from a fitted curve

The draws hold all that the curve needs, so neither call below uses the model, the data or the length scale.

```csharp
var curve = fit.PredictCurve("trend", [1, 3, 6])["trend"];
var atThree = curve.Summary(1);

var next = fit.BeginUpdate();
next.RetainAll();
var later = next.FittedCurve("trend", [3, 6, 6]);
var logit = next.Fitted("level") + later.Values;
next.Observe("later", new Binomial(Functions.Logistic(logit)), Response.Binomial([4, 8, 7], 10));
var updated = next.Update();
var revised = updated.PredictCurve("trend", [1, 3, 6])["trend"];
```

```fsharp
let curve = fit.PredictCurve("trend", [| 1.; 3.; 6. |])["trend"]
let atThree = curve.Summary(1)

let next = fit.BeginUpdate()
next.RetainAll()
let later = next.FittedCurve("trend", [| 3.; 6.; 6. |])
let logit = next.Fitted("level") + later.Values
next.Observe("later", Binomial(Functions.Logistic logit), Response.Binomial([| 4; 8; 7 |], 10))
let updated = next.Update()
let revised = updated.PredictCurve("trend", [| 1.; 3.; 6. |])["trend"]
```

`PredictCurve` returns the curve alone, without `level`, and keeps the order and weights of the draws. Each draw is one
whole curve, so a difference between two inputs has the right uncertainty. Both calls accept inputs that the fit did not
use, and refuse inputs outside the interval. At an input that the fit used, they give the fitted value bit for bit on the
same machine.

New data change the weights of the fitted curves and cannot make a new one. Far from the first inputs, few fitted curves
may agree with the new data. Check `updated.UpdateDiagnostics.RefitRecommended`, as for
[any update](#update-a-posterior-with-new-evidence). Retain `trend.coefficients` to use the curve after the update.

### Save a model with an approximate curve

A file keeps the center, the half-width, the number of functions and the kernel of the curve with its coefficients.
After a reload, `PredictCurve` and `FittedCurve` give the same curve as before, and need only the coefficients:

```csharp
using (var file = File.Create("trend.axiotypic"))
{
    fit.Keep("level", "trend.coefficients").Save(file);
}

using var saved = File.OpenRead("trend.axiotypic");
var reloaded = ParameterDraws.Load<Posterior>(saved).PredictCurve("trend", [1, 3, 6])["trend"];
```

To [predict with the model](#save-and-reload-draws) instead, declare it again with the same basis, and keep `trend.z`,
`trend.coefficients` and the other parameters. The model calculates the coefficients again and compares them with the
file. That finds a changed formula, such as a standard deviation in place of the variance. The inputs can differ,
because the coefficients do not depend on them.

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

### Predict for fitted groups

Transform both designs using their training schemas and map each new key through the fitted lookup. Rows for school C
use the same fitted school deviations within each draw. Simulation generates separate observation noise for each row.

```csharp
ReadOnlyDataFrame frame = [ReadOnlySeries.Create([0d, 1, -1], name: "age10")];
var rows = spec.Design.Schema.Transform(frame);
var local = u.Block.Design.Schema.Transform(frame);
var keys = (GroupIndex<string>)u.Block.Groups;
var future = u.ForRows(local, keys.Map(["C", "A", "C"]));
model.Outcome("next", spec, rows, beta, varying: [future], trials: [10, 12, 10]);
var means = model.PredictExpectedResponse(fit)["next"];
var simulated = model.Simulate(fit, seed: 456)["next"];
```

Call `ForRows` explicitly for a new population design even when an intercept-only block keeps its original
local design and membership. A predictor that doubles as a grouping must match the mapped keys on every
row. The mapping rejects missing or unseen keys. Adding observations for genuinely new groups requires
[an explicit update model](#update-a-posterior-with-new-evidence). A plain prediction without the group terms is
rejected. For reusable components, pass `model.Scope("school")` into an ordinary method. Nested scopes qualify parameter
and output names on the same model. [The F# example][design-graph] checks a component against the
diagonal formula, and [the C# tests][hierarchical-tests] compare a correlated
component with the formula and the independent two-slope fixture.

### Predict for previously unseen groups

Use `ForPrediction` to mix existing and new schools in the same outcome. Reuse the
transformed `rows` and `local` designs above. School A is fitted and school D is new.

```csharp
var schools = u.ForPrediction<string>(local, ["D", "A", "D"]);
model.OutcomeWithNewGroups("future", spec, rows, beta, [schools], trials: [10, 12, 10]);
var expected = model.PredictExpectedResponseWithNewGroups(fit, seed: 456)["future"];
var counts = model.Simulate(fit, seed: 456)["future"];
```

For each joint prior or posterior draw, school A uses its stored deviations. School D gets one fresh intercept and
slope using that draw's scales and correlation factor. The first and third rows share this pair even though their ages
differ. Other outcomes registered with the same `GroupEffect` reuse the pair for D. Separate blocks draw independently,
including crossed groupings. Supply one mapping per block in formula order.

`PredictExpectedResponseWithNewGroups` gives expected success counts conditional on the simulated deviations.
`Simulate` with the same seed reuses the deviations and adds independent observation noise. Average over draws
with their weights to estimate the mean across possible new groups. If any outcome needs a new deviation, seedless
`PredictExpectedResponse` rejects the request. A declared but unused level already has a fitted coordinate.
Missing keys remain invalid and the fitted comparer determines which keys are equivalent.

Prediction adds no parameters or evidence. To learn from observed counts at D, use
[an update model](#update-a-posterior-with-new-evidence) or refit. The [F# test][fsharp-tests] registers the same kind
of outcome in a named scope using `Step.ofFunc`.

### Which group does the rate describe?

In QuickStart, each draw gives a pair of population parameters, the average log odds `m` and the spread `s`. A group
with deviation `z` has success probability `p = logistic(m + s z)`. Compare these rows in the [C#][quickstart-csharp]
and [F#][quickstart-fsharp] output. The intervals describe rates before any observation noise.

| Row | What happens to z in each draw? | What does the 90% interval describe? |
| --- | --- | --- |
| `rate[0]` | Use the first group's fitted deviation, informed by 3 successes in 12 trials. | The rate in that same group. |
| `zeroRate` | Set z to zero. | The rate at the average log odds. |
| `newRate` | Draw one fresh standard normal z. | The rate in one new group, including variation between groups. |
| `populationRate` | Average p over the standard normal distribution of z. | The population mean rate, giving each group equal weight. |

Even if we knew that `m = 1` and `s = 1`, the central 90% of new group rates would range from about 0.344 to 0.934.
The population mean would be known exactly, about 0.697. The rate at zero deviation would be higher, about 0.731,
because the inverse link is nonlinear. At `s = 0` all groups have the same rate.

The [C# calculation][group-prediction] and its F# counterpart average over a grid from −8 to 8 in steps of 0.1.
Within each draw, keep `m` and `s` together and weight each probability by the standard normal density at its grid
point. Divide by the sum of the densities. This gives one population mean per draw. Check the grid again if you
change the model, especially if the spread can be much larger.

Across draws, `Summary()` uses the draw weights, equal here. Averaging `newRate` this way also estimates the overall
mean for a new group, with extra sampling error. Its quantiles still describe single groups. To get an interval for
the population mean, take the quantiles of `populationRate` instead. With these data the posterior means are about
0.442 at zero deviation and 0.448 averaged over groups.

How likely are zero or ten successes in ten trials in **one** new group? All ten trials share the same p. Average
`p^10 + (1-p)^10` over z first, then over the model draws. Using the population mean in the powers would give each
trial a fresh group. With `Normal(0, 1.5)` for m and `HalfNormal(1)` for s, the probability falls from about 0.188
under the prior to 0.035 after fitting. See [prior sensitivity][prior-sensitivity] and
[prediction for a held-out group][held-out-group] for related checks.

In [brms][brms-groups], `re_formula = NA` omits group effects. Allowing new levels and choosing
`sample_new_levels = "gaussian"` draws fresh effects from the fitted population. [Stan's mixed predictive
replication][stan-mixed] also keeps each draw's population parameters, draws new group effects and simulates
observations, as `Simulate` does for school D above.

### Average over a reference population

Suppose we plan 200 more trials: 60 in group 2, 40 in group 4 and 100 in groups that we have not seen. What share do we
expect to succeed? The answer depends on the mix of groups, so describe the population first. In QuickStart the unit is
one trial, and each cell is a group with its number of trials. The [C# calculation][reference-population] and its
[F# counterpart][reference-population-fsharp] then use two kinds of weight.

1. **Cell counts apply within a draw.** Use the inverse link to get the rate in each group. Multiply each rate by the
   group's share of the trials, then add them up. This gives one probability per draw.
2. **Draw weights apply across draws.** `Summary()` uses them for the mean and quantiles of those probabilities. They
   are equal after `Sample` and can differ after [an update](#update-a-posterior-with-new-evidence).

You can check this by hand with two draws of the rates in two groups. The groups have 1 trial and 3 trials.

| Draw | Draw weight | Rate in group 0 | Rate in group 1 | Average over the four trials |
| --- | ---: | ---: | ---: | --- |
| First | 3 | 0.2 | 0.8 | (0.2 + 3 × 0.8) / 4 = 0.65 |
| Second | 1 | 0.8 | 0.2 | (0.8 + 3 × 0.2) / 4 = 0.35 |

Equal draw weights would give (0.65 + 0.35) / 2 = 0.5. The posterior mean with the stated weights is
(3 × 0.65 + 0.35) / 4 = 0.575. If you average the log odds in each draw and then apply the inverse link,
you get about 0.583, which is not the mean probability.

QuickStart does the same with the fitted rates.

| Row | Population | What does it describe? | Posterior mean |
| --- | --- | --- | ---: |
| `studyRate` | The 296 trials in the data, in the same eight groups | Probability per trial | About 0.47 |
| `planRate` | 200 trials, including 100 spread over many new groups | Probability per trial | About 0.39 |
| `planCount` | Same plan | Expected successes, 200 times `planRate` | About 78 |
| `oneGroupRate` | 200 trials, including 100 together in one new group | Probability per trial | About 0.39 |
| `oneGroupCount` | Same plan with one new group | Expected successes, 200 times `oneGroupRate` | About 78 |

- **A new population is a new question.** The first two rows use the same draws of the same fit. They differ only
  because the plan has another mix of groups, so neither one corrects the other. Report the population with the result.
- **The intervals describe expected counts.** They leave out the binomial variation in the trials themselves.
  Use `Simulate` to predict the number that you will observe.
- **Fitted groups need no integration.** Each uses its own deviation from the same draw.
- **A population average integrates over new groups.** For `planRate`, use `populationRate`, the average over z in
  each draw. Setting z to zero gives a different answer because the inverse link is nonlinear. This calculation
  assumes the new groups come from the same population as the eight in the data. Its interval leaves out variation
  from selecting a particular set of new groups.
- **One new group needs a fresh effect.** For `oneGroupRate`, the 100 trials share the same `newRate` within each
  draw. The mean agrees with `planRate` up to sampling error. The interval also includes variation between groups.

The calculation refuses a negative count, a population with no trials and a group that the model did not fit. To allow
the last, pass a single rate per draw for all unfitted cells. The helper rejects a vector of rates because the cells
have no mapping to its entries. The program prints how many planned trials depend on that choice.

## Compose a varying intercept

Use the same design with a new model. The first and last observations belong to group 1. The middle
observation belongs to group 0. Both group effects share one positive scale.

```csharp
var varying = new Model();
var population = varying.Coefficients("beta", design.Schema, new Normal(0, 1));
var scale = varying.Parameter("scale", new HalfNormal(1));
var z = varying.Parameter("z", new Normal(0, 1), new Dimension("group", 2));
var byRow = Functions.Gather(scale * z, [1, 0, 1]);
varying.Observe("y", spec, population, standardDeviation: 1, additionalPredictor: byRow);
var compiled = varying.Compile(); // beta[0], beta[1], log(scale), z[0], z[1]
```

Each block in `compiled.Parameters` records its coordinate transform and optional named `Dimension`.
For coefficient blocks, `Schema.Columns` supplies the column labels in parameter order.
`compiled.CoordinateCount` counts all unconstrained coordinates.

A `HalfNormal` prior transforms each unconstrained position u to exp(u). Its log factor includes the
half-normal normalization and the log Jacobian u, once for each value. The reverse pass sums derivatives at repeated group
indices and at a scalar used across a vector. For a custom target declare real coordinates with
`model.FreeParameter(name)` and add a scalar factor with `model.AddLogDensity(expression)`. Include the
Jacobian yourself for any transformation you introduce when defining a density on another scale.
Without such a factor, the prior density of a free parameter is flat. One call to `AddLogDensity` prevents prior
sampling and prior scoring for the whole model. The model cannot tell which factors describe priors and which
describe data. To keep these operations available, [define a distribution](#define-a-distribution).

Suppose `z` is a free vector of length two and the log density reads only `Functions.Gather(z, [0])`. The density is
constant along `z[1]`, so its integral diverges. You can compile and evaluate this expression. NUTS refuses to sample
and names the unused element. Saving `z[1]` as an output leaves the problem in place. Give the vector a proper prior,
include the missing element in a suitable density or remove it.

This check covers vectors read only by direct gathers in the density. A nested gather can hide an unused element.
For example, `Functions.Gather(Functions.Gather(z, [0, 1]), [0])` reads both elements in the inner gather, so the
check passes even though only the first contributes to the result. You still need to check that the posterior is
proper and the model is identifiable.

### Choose a prior

`Parameter` takes any continuous distribution. The sampler moves along the whole real line, so the model chooses a
coordinate from the values that the distribution allows. It adds the change of variables to the density.

| Distribution | Values | Coordinate |
| --- | --- | --- |
| `Normal` | Any real number | The value |
| `StudentT` | Any real number | The value |
| `HalfNormal` | Positive | Logarithm |
| `HalfStudentT` | Positive | Logarithm |
| `Gamma`, `Exponential` | Positive | Logarithm |
| `LogNormal` | Positive | Logarithm |
| `Beta` | Between 0 and 1 | Log odds |
| `Uniform(a, b)` | Between fixed bounds a and b | Log odds of (x − a)/(b − a) |

```csharp
var priors = new Model();
var shift = priors.Parameter("shift", new Normal(0, 1));
var width = priors.Parameter("width", new HalfNormal(2));
var share = priors.Parameter("share", new Beta(2, 8), new Dimension("clinic", 3));
```

```fsharp
let priors =
    bayes {
        let! shift = parameter "shift" (Normal(0., 1.))
        let! width = parameter "width" (HalfNormal 2.)
        let! share = parameterOn "share" (Dimension("clinic", 3)) (Beta(2., 8.))
        return shift, width, share
    }
```

`Binomial`, `BetaBinomial`, `DirichletMultinomial`, `Poisson` and `NegativeBinomial` describe counts, so they cannot be
priors. To give a coefficient vector a prior, use `Coefficients`, which takes the same distributions as `Parameter`.
A positive prior such as `LogNormal` makes every coefficient positive, including the intercept.

### Choose a rate or a scale

`Gamma(shape, rate)` has mean `shape / rate` and variance `shape / rate²`. The rate is the reciprocal of the scale.
`Exponential(rate)` uses the same calculation and random draws as `Gamma(1, rate)`. At rate 2, the mean waiting time
is 1/2 and the chance of waiting longer than one time unit is exp(−2).

`StudentT(degreesOfFreedom, location, scale)` puts more probability far from its center than a normal distribution
does. A distant observation then has less influence on the fitted location. With ν degrees of freedom and scale s,
the mean is the location for ν > 1 and the variance is s² ν / (ν − 2) for ν > 2. `HalfStudentT` takes the absolute
value of a Student t centered at zero. Use one degree of freedom for a Cauchy or half-Cauchy. Both allow simulation,
but `PredictExpectedResponse` throws `ArithmeticException` if any row has ν ≤ 1.

```csharp
var errors = new Model();
var rate = errors.Parameter("rate", new Exponential(rate: 2));
var scale = errors.Parameter("scale", new Gamma(2, rate));
var width = errors.Parameter("width", new HalfStudentT(1, 5));
var center = errors.Parameter("center", new Normal(0, width));
errors.Observe("y", new StudentT(4, center, scale), [0.1, 0.4, -0.5, 8.2]);
```

```fsharp
let errors =
    bayes {
        let! rate = parameter "rate" (Exponential(rate = 2.))
        let! scale = parameter "scale" (Gamma(2., rate))
        let! width = parameter "width" (HalfStudentT(1., 5.))
        let! center = parameter "center" (Normal(0., width))
        do! observeValues "y" (StudentT(4., center, scale)) [| 0.1; 0.4; -0.5; 8.2 |]
    }
    |> build
```

### Check the prior for a new group

Before fitting the [QuickStart model][quickstart-csharp], how often would one new group have zero or ten successes in
ten trials? Draw the average, the spread and a fresh deviation for the group. Then draw its ten trials. The chance of
either extreme is about 18.8% with the example's `HalfNormal(1)` and 21.1% with `Exponential(1)`. The exponential prior
gives more weight to large spreads. The 1 is a normal standard deviation in the first case and a rate in the second.

```csharp
static double ExtremeFraction(RealDistribution prior)
{
    var model = new Model();
    var average = model.Parameter("average", new Normal(0, 1.5));
    var spread = model.Parameter("spread", prior);
    var deviation = model.Parameter("newGroup", new Normal(0, 1));
    var p = Functions.Logistic(average + (spread * deviation));
    model.Outcome("successes", new Binomial(p), [10]);
    var counts = model.Simulate(model.SamplePrior(50_000, 31), 32)["successes"].Draws();
    return counts.Count(k => k is 0 or 10) / (double)counts.Length;
}

var halfNormal = ExtremeFraction(new HalfNormal(1));
var exponential = ExtremeFraction(new Exponential(rate: 1));
```

```fsharp
let extremeFraction (prior: RealDistribution) =
    let model =
        bayes {
            let! average = parameter "average" (Normal(0., 1.5))
            let! spread = parameter "spread" prior
            let! deviation = parameter "newGroup" (Normal(0., 1.))
            let p = Functions.Logistic(average + spread * deviation)
            do! outcomeSuccesses "successes" (Binomial p) [| 10 |]
        }
        |> build
    let counts = model.Simulate(model.SamplePrior(50_000, 31UL), 32UL).["successes"].Draws()
    counts |> Array.averageBy (fun k -> if k = 0. || k = 10. then 1. else 0.)

let halfNormal = extremeFraction (HalfNormal 1.)
let exponential = extremeFraction (Exponential(rate = 1.))
```

To give the intercept a normal prior and a slope a log-normal prior, use
[`CoefficientsByColumn`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/statistical-modelling.md#assign-a-prior-to-a-design-column).
It pairs scalar priors with columns from the design schema in any order. Assign each column once or supply a default
for the remaining columns.

### Use a uniform prior

For a height model with a known mean of 160 cm, suppose the standard deviation is between 0 and 50 cm. Give the
scale its own name and bounds.

```csharp
var heights = new Model();
var sigma = heights.Parameter("sigma", new Uniform(0, 50));
heights.Observe("height", new Normal(160, sigma), [151, 165]);
```

```fsharp
let heights =
    bayes {
        let! sigma = parameter "sigma" (Uniform(0., 50.))
        do! observeValues "height" (Normal(160., sigma)) [| 151.; 165. |]
    }
    |> build
```

`Uniform(lower, upper)` takes two finite numbers a < b shared by all elements. The mean is (a + b)/2 and the variance
is (b − a)²/12. A group scale can start at zero. Its lower bound cannot be negative.

This gives the same prior as `a + (b - a) * u` with `u` drawn from `Beta(1, 1)`. The model stores the draws of
`sigma` directly. As in [Stan's bounded transform](https://github.com/stan-dev/docs/blob/5c77548f13f4c97610b6824ffac8ff12a3ffd6c6/src/reference-manual/transforms.qmd#L216-L291),
the sampler uses a coordinate z with u = logistic(z). The Jacobian (b − a)u(1 − u) cancels the width in the density
1/(b − a), leaving log u + log(1 − u). At z = 0 the value is the midpoint and the prior contributes −log(4).

The value can round to either endpoint. The model keeps z, so the prior stays finite in both tails. For bounds 0 and 1
the transform is `Logit`, as for a beta prior. Otherwise it is `ScaledLogit`, and the parameter's `LowerBound` and
`UpperBound` give the interval.

### Pair the inputs of a distribution

An input with one value for each element pairs with the elements by position. If the input and the new parameter have the
same element names in different orders, `Parameter` throws an `ArgumentException` and the model does not change. Use
`Functions.Gather` to change the order of an input.

```csharp
var towns = new Model();
var town = new Dimension("town", ["Leeds", "York", "Hull"]);
var byName = new Dimension("town", ["Hull", "Leeds", "York"]);
var level = towns.Parameter("level", new Normal(0, 1), town);
// towns.Parameter("next", new Normal(level, 0.1), byName) throws, because next[Hull] would use level[Leeds].
var next = towns.Parameter("next", new Normal(Functions.Gather(level, [2, 0, 1]), 0.1), byName);
```

```fsharp
let towns =
    bayes {
        let town = Dimension("town", [| "Leeds"; "York"; "Hull" |])
        let byName = Dimension("town", [| "Hull"; "Leeds"; "York" |])
        let! level = parameterOn "level" town (Normal(0., 1.))
        // parameterOn "next" byName (Normal(level, Expr.FromDouble 0.1)) throws when the model is built.
        let sorted = Functions.Gather(level, ReadOnlySpan [| 2; 0; 1 |])
        return! parameterOn "next" byName (Normal(sorted, Expr.FromDouble 0.1))
    }
```

- Group keys count as names. An input with group keys can be out of order with a parameter that has names, and the
  other way round.
- Two inputs of one distribution, such as a mean and a standard deviation, also need the same order. This applies to
  `Observe` and `Outcome` too. Observed values have no names, so check yourself that they are in the order of the inputs.
- A calculation keeps the names of the parameters in it. If you give it names of its own with `Deterministic`, the
  expression that `Deterministic` returns has those too. The expression that you passed does not, so use the returned one
  as the input. A result of `Functions.Gather` has no names.
- Names that differ, or that only overlap, pair by position. So do elements without names.
- Arithmetic such as `level + other` pairs by position and compares no names. If it combines two orders of the same names,
  the result has no order of its own, so it is not compared with another input. `new Normal(sum, sum)` and
  `new Normal(sum, Functions.Exp(sum))` are therefore accepted. A new parameter with those names still needs every
  parameter in the calculation to have its order.

`Coefficients` pairs each input with the columns of the design by position and never compares names. A column name is
only a label for display. If the names of an input are in another order, nothing throws, and each coefficient can get the
prior of another column. Compare the order with `Schema.Columns`, and change it with `Functions.Gather`.

```csharp
var patients = new DesignMatrixBuilder().Continuous<double>("age", [-1, 0, 1]).Continuous<double>("dose", [2, 1, 4]).Build();
var doses = new Model();
var widths = doses.Parameter("widths", new HalfNormal(1), new Dimension("column", ["dose", "age"]));
// The columns are age and then dose. Without Gather, the coefficient of age would use widths[dose].
var slopes = doses.Coefficients("slopes", patients.Schema, new Normal(0, Functions.Gather(widths, [1, 0])));
```

```fsharp
let doses =
    bayes {
        let! widths = parameterOn "widths" (Dimension("column", [| "dose"; "age" |])) (HalfNormal 1.)
        let sorted = Functions.Gather(widths, ReadOnlySpan [| 1; 0 |])
        return! coefficients "slopes" patients.Schema (Normal(Expr.FromDouble 0., sorted))
    }
```

### Estimate the scale of several positive values

Pass an expression as the scale to estimate it. Pass a `Dimension` to declare one value per element.
Here three sites have their own positive spread, and the sites share one estimated scale.

```csharp
var sites = new Model();
var site = new Dimension("site", 3);
var common = sites.Parameter("common", new HalfNormal(1));
var spread = sites.Parameter("spread", new HalfNormal(common), site);
sites.Observe("y", new Normal(0, spread), [0.4, -1.2, 2.5]);
var draws = sites.SamplePrior(draws: 100, seed: 7); // draws common first, then the three spreads
```

- A scale with one value applies to every element. A scale with one value per element pairs with
  them in order. Any other length is an error. If both have names, the names must be [in the same
  order](#pair-the-inputs-of-a-distribution).
- A constant scale must be positive and finite in every element, or the call throws. If an expression gives a
  scale that is not positive, the density rejects that position and a prior draw throws `ArithmeticException`.
  `Normal` treats its standard deviation in the same way.
- The posterior keeps the dimension. Use `Dimension.ForGroups` to declare one value per fitted group.
- `ModelScope` and `UpdateModel` accept the same arguments. In an update the scale can be a fitted
  value, such as `batch.Fitted("common")`.

### Use log-normal and beta priors

A `LogNormal` value is positive. A `Beta` value is between 0 and 1. In this example each of three clinics
has its own rate. The clinics share a mean rate and a concentration, which says how close their rates are.

```csharp
var clinics = new Model();
var clinic = new Dimension("clinic", 3);
var mean = clinics.Parameter("mean", new Beta(2, 2));
var concentration = clinics.Parameter("concentration", new LogNormal(logMean: 2, logStandardDeviation: 1));
var rates = clinics.Parameter("rate", Beta.FromMeanAndConcentration(mean, concentration), clinic);
```

| Prior | Inputs | Mean | Variance | Coordinate |
| --- | --- | --- | --- | --- |
| `LogNormal` | μ = `logMean` and σ = `logStandardDeviation`, the mean and standard deviation of the logarithm | exp(μ + σ²/2) | (exp(σ²) − 1) exp(2μ + σ²) | ln x |
| `Beta` | Shapes α = `alpha` and β = `beta` | α/(α + β) | αβ/((α + β)²(α + β + 1)) | Log odds, ln(x/(1 − x)) |

- The median of a log-normal value is exp(μ). `logMean` is not the logarithm of the mean.
- `Beta.FromMeanAndConcentration(m, k)` takes a mean strictly between 0 and 1 and a positive concentration k = α + β.
  It gives shapes m k and (1 − m) k. For example, `Beta.FromMeanAndConcentration(0.25, 8)` gives `new Beta(2, 6)`.
  The constructor `new Beta(0.25, 8)` takes two shapes and gives a mean of 1/33.
- With known counts, a Beta(α, β) prior becomes Beta(α + successes, β + failures).
- Each log density includes every constant and the change of variables to the coordinate in the table.
- Each input can have one value for all elements or one per element, and it can depend on earlier parameters.
- σ, α and β must be positive and finite. A constant that is not throws `ArgumentException` or a subclass before the
  name is reserved. If an expression gives a value that is not positive, the density rejects that position. A prior
  draw or an update throws `ArithmeticException`.
- A beta draw can round to 0 or 1. The model keeps the log odds, so `Functions.Log(p)` and `Functions.Log(1 - p)`
  stay finite for a beta parameter, including one read with `batch.Fitted("rate")`. You can take the logarithm
  before or after a lookup with `Functions.Gather` or `Functions.ByRow`. For example, use
  `Functions.Log(1 - Functions.ByRow(groups, p))` for the log probability of failure in each row.
- `1 - p` rounds to 0 for log odds above about 36.7. Both `FromMeanAndConcentration` methods use the log odds of a
  beta parameter or a `Functions.Logistic` expression to compute each shape directly. This also works through a
  complement or a lookup. If a shape itself rounds to zero, constant inputs throw `ArgumentOutOfRangeException`.
  For expressions, the fit rejects the position and a draw or update throws `ArithmeticException`.
- A log-normal value that rounds to 0 or overflows throws `ArithmeticException`.
- `Functions.LogGamma` gives ln Γ(z) for your own densities. Its derivative is the digamma function. A z that is not
  positive makes the density reject the position.

## Define a distribution

The [sensor sample][custom-sample] defines a normal distribution for measurement errors and an exponential prior
for their standard deviation. Run [CustomDistribution.cs][custom-csharp] or [CustomDistribution.fsx][custom-fsharp]
from the repository root. Compare the spread of expected errors with the spread of simulated errors, then check
the leave-one-out log score for each of the twelve readings.

```shell
dotnet run --file bayesian/samples/CustomDistribution/CustomDistribution.cs -c Release --
dotnet fsi bayesian/samples/CustomDistribution/CustomDistribution.fsx
```

`CustomDistribution` takes a name, a support, an array of inputs and a formula for the log density of **one value**.
You can also give it a function to draw that value and an expression for its mean. These shorter examples use the
sample's normal distribution with a known standard deviation of 1. The draw function uses `NormalDistribution`
from `Axiotypic.Numerics.Distributions`.

```csharp
static CustomDistribution Gaussian(Expr mu, Expr sd) =>
    new("My normal", DistributionSupport.Real, [mu, sd], (x, p) =>
    {
        var z = (x - p[0]) / p[1];
        return -0.5 * z * z - Functions.Log(p[1]) - (0.5 * Math.Log(2 * Math.PI));
    }, draw: (p, rng) => Math.FusedMultiplyAdd(p[1], NormalDistribution.Standard.Sample(rng), p[0]),
        mean: mu);

var model = new Model();
var center = model.Parameter("center", Gaussian(0, 2));
model.Observe("y", Gaussian(center, 1), [0.2, -0.3, 0.9]);
```

```fsharp
let gaussian (mu: Expr) (sd: Expr) =
    CustomDistribution(
        "My normal",
        DistributionSupport.Real,
        [| mu; sd |],
        (fun x p ->
            let z = (x - p[0]) / p[1]
            -0.5 * z * z - Functions.Log(p[1]) - (0.5 * log (2. * Math.PI))),
        draw = (fun p rng -> Math.FusedMultiplyAdd(p[1], NormalDistribution.Standard.Sample(rng), p[0])),
        mean = mu
    )

let model =
    bayes {
        let! center = parameter "center" (gaussian (Expr.FromDouble 0.) (Expr.FromDouble 2.))
        do! observeValues "y" (gaussian center (Expr.FromDouble 1.)) [| 0.2; -0.3; 0.9 |]
    }
    |> build
```

The constructor calls the formula once with symbolic scalars. Use the entries of `p` for all model inputs in
the formula. Each input can be one value or a vector with one value per row. The model applies the same arithmetic
to every row and differentiates it. Include all constants so that `model.LogLikelihood(fit, "y").Loo()` scores
the normalized density. You are responsible for checking the formula, its input domain and the matching generator.
For example, supply a positive standard deviation above.

Write both the formula and the draw on the original scale. The model chooses the sampler coordinate and adds its
log Jacobian once per parameter element. `LogPrior` and `LogLikelihood` report densities on the original scale.

| Support | Observations | Sampler coordinate |
| --- | --- | --- |
| `DistributionSupport.Real` | Any finite value | The value |
| `DistributionSupport.Positive` | Greater than zero | Natural logarithm |
| `DistributionSupport.Unit` | Strictly between zero and one | Log odds |
| `DistributionSupport.Between(a, b)` | From a to b, inclusive | Log odds of the fraction along the interval |

The generator receives one number per input, in the same order, and the model's random stream. Use the stream only
during the call. Return a finite value strictly inside the support. A draw at a bound has no finite coordinate.
For fixed bounds, allow observed endpoints only if your log density is finite there.

- Fitting, prior scoring and pointwise scoring need only the density.
- `SamplePrior` needs a generator for each prior, as does `Update` for each new parameter. An observation without a
  generator leaves prior sampling available.
- For observed and future outcomes, `Simulate` needs a generator and `PredictExpectedResponse` needs a mean.
  Each operation reports the distribution and declaration if the required part is missing.

### Supply log likelihoods directly

If you already have an expression for each row, for example after summing over mixture components, give the model
those terms and the responses they describe. For two tosses, a success and a failure, use the following calls.

```csharp
var terms = Functions.Concat(Functions.Log(p), Functions.Log(1 - p));
model.ObserveLogLikelihoods("toss", terms, LikelihoodKind.Probability, [1, 0]);
```

```fsharp
let terms = Functions.Concat(Functions.Log p, Functions.Log(1. - p))
do! observeLogLikelihoods "toss" terms LikelihoodKind.Probability [| 1.; 0. |]
```

Use `LikelihoodKind.Density` for continuous measurements. The expression includes the data and every constant.
The model sums the terms for fitting, keeps one per row for scoring and copies the responses for comparison. To
compare with a binomial model, also pass the trial counts to `ObserveLogLikelihoods`. You can still draw priors.
Simulation and expected responses fail by name because the expression supplies neither a generator nor a mean.

## Fit continuous data

`Observe` takes the same distributions as `Parameter`. Use `Beta` for shares and rates, `LogNormal` for positive amounts
such as costs, and `HalfNormal` for sizes without a sign, such as absolute errors. `Outcome` declares new rows.

A **sampling distribution** assigns probability mass or density to possible observations for fixed parameters.
Fix the observations and the same formula gives the **likelihood** as a function of the parameters. At each posterior
draw, `LogLikelihood` evaluates the log likelihood of one named response by observation unit, including constants.

In the [globe example](#predict-the-next-nine-tosses), the likelihood at p = 1/2 is 84/512. The sampler works with
log odds. A compiled model's `Evaluate` returns the log target in those coordinates, including priors, observation
terms, any custom factors and the log Jacobians of parameter transformations. For a proper posterior this is its log
density up to an additive constant. At log odds zero the uniform prior has density 1 and the Jacobian p(1 − p) is
1/4, so `Evaluate` returns log(84/2048).

```csharp
var clicks = new Model();
var center = clicks.Parameter("center", new Beta(2, 2));
var strength = clicks.Parameter("strength", new LogNormal(2, 1));
var shares = Beta.FromMeanAndConcentration(center, strength);
clicks.Observe("share", shares, [0.12, 0.31, 0.22, 0.18]);
clicks.Outcome("next", shares, count: 2);
```

```fsharp
let clicks =
    bayes {
        let! center = parameter "center" (Beta(2., 2.))
        let! strength = parameter "strength" (LogNormal(2., 1.))
        let shares = Beta.FromMeanAndConcentration(center, strength)
        do! observeValues "share" shares [| 0.12; 0.31; 0.22; 0.18 |]
    }
    |> build
```

Each value must be one that the distribution can give. Any other value throws `ArgumentException`, and the model does not
change. The message gives the index of a finite value.

| Distribution | Accepts | At the limits |
| --- | --- | --- |
| `Normal` | Any finite value | |
| `StudentT` | Any finite value | |
| `HalfStudentT` | 0 or more | At 0 the density is twice that of the centered Student t |
| `Gamma` | More than 0 | The density at 0 depends on the shape |
| `Exponential` | 0 or more | At 0 the density equals the rate |
| `HalfNormal` | 0 or more | At 0 the density is √(2/π)/s for a scale s |
| `LogNormal` | More than 0 | At 0 the density is 0, so no parameters could explain the value |
| `Beta` | More than 0 and less than 1 | At 0 the density is 0 if α > 1, β if α = 1, and infinite if α < 1. At 1 the shapes swap |
| `Uniform(a, b)` | From a to b, inclusive | Each observation contributes −log(b − a), including either endpoint |

- **Shares of exactly 0 or 1.** These are often counts, such as 0 clicks from 40 views. Fit the counts with
  [a binomial](#fit-counts-with-any-probability) or [a beta-binomial](#fit-counts-that-vary-more-than-a-binomial). A
  value that was rounded to 0 is a different problem. Moving it to a small number such as 0.001 can change the fit, so
  try more than one number.
- Each log density includes every constant, and is a density of the value itself, not of its logarithm or log odds. You
  can therefore [compare](#compare-predictive-accuracy) different distributions of the same values, such as a `Normal`
  and a `LogNormal`.
- Each input has one value for all rows or one per row. If an expression gives a scale or a shape that is not positive,
  a fit rejects the position. An update, `PredictExpectedResponse` and `Simulate` throw `ArithmeticException` even if
  only one draw has such a value. For a beta value p, `1 - p` [can round to 0](#use-log-normal-and-beta-priors).
- `PredictExpectedResponse` returns the mean of each row. The log-normal mean exp(μ + σ²/2) can overflow for large
  μ or σ, such as a σ above 37.7 with a μ of 0. One such draw stops the whole call with `ArithmeticException`. A wide
  prior on σ, such as `LogNormal(0, 1)`, often gives one among a few thousand prior draws. Use a narrower prior, or
  `Simulate`, which fails only if a simulated value overflows.
- A simulated beta value can round to exactly 0 or 1, and a simulated log-normal value to 0. `Observe` refuses these.

## Fit several measurements together

Each row below holds two measurements of one person. People are independent given the parameters. The two
measurements can vary together. Give each column a mean and a standard deviation, and estimate the correlation with
an LKJ prior. A shape of 2 gives more weight to correlations near zero than to those near 1 or −1.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Bayesian;

var model = new Model();
var columns = new Dimension("measurement", 2);
var mean = model.Parameter("mean", new Normal(0, 2), columns);
var sd = model.Parameter("sd", new HalfNormal(1), columns);
var r = model.CorrelationMatrix("r", 2, CorrelationPrior.Lkj(2));
var pair = new MultivariateNormal(mean, r, sd);
var data = new ReadOnlyTensorSpan<double>([0.2, 1.1, -0.4, double.NaN, 0.7, 0.3], [3, 2]);
model.Observe("pair", pair, data);
model.Outcome("next", pair, count: 1);
var fit = model.Sample(new NutsOptions(12));
var loo = model.LogLikelihood(fit, "pair").Loo();
var simulated = model.Simulate(fit, 13)["pair"].ChainValues(0);
```

The mean can also be a single value or a vector with one entry per cell in row order. A single standard deviation
applies to every column. The model copies the matrix. Use `double.NaN` for a missing value. The second person here
contributes the density of the first measurement alone. A row with no measurements contributes zero on the log scale.
`Loo` leaves out one person at a time. To leave out several people together, pass one key per row to `ByGroup`.

`Simulate` draws a fresh pair for each person, including the second. It does not fill gaps conditional on the observed
values. Both `Simulate` and `PredictExpectedResponse` list the measurements in row order. For example,
`simulated[0, 3]` is the second measurement of the second person at the first draw. The prediction summary labels
that measurement `pair[1, 1]`. The first index gives the row and the second gives the column. Both start at zero.

For a factor model, give one row of loadings per measurement and a separate residual variance for each. Here the
first and third measurements each depend on one factor. The middle measurement depends on both.

```csharp
var factors = new Model();
var phi = factors.CorrelationMatrix("phi", 2, CorrelationPrior.Lkj(2));
var a = factors.Parameter("a", new Normal(0, 1));
var b = factors.Parameter("b", new Normal(0, 1));
var v = factors.Parameter("v", new HalfNormal(1), new Dimension("measurement", 3));
var response = MultivariateNormal.FromFactors(0, [[1, 0], [a, b], [0, 1]], v, phi);
factors.Observe("scores", response, new ReadOnlyTensorSpan<double>([0.5, 1.1, 0.3, -1, 0.2, 0.7], [2, 3]));
```

For loadings B and factor correlations R, the covariance is B R Bᵀ plus the residual variances on the diagonal. Omit
the last argument for independent factors. A fit rejects a position if the full covariance or a measured part fails
the Cholesky factorization. This can happen through rounding when two columns are nearly perfectly correlated.

## Fit counts that vary more than a Poisson

For a Poisson count, the variance equals the mean. `NegativeBinomial(mean, precision)` lets the variance exceed it.
With mean μ and positive precision r, the variance is **μ + μ² / r**. For example, a mean of 3 and a precision of 2
give a variance of 7.5. Larger precisions bring the variance closer to 3.

```csharp
var counts = Response.Poisson([3, 0, 10, 0, 5, 1, 2, 6]);
var visits = new Model();
var mean = visits.Parameter("mean", new Gamma(2, 1));
var precision = visits.Parameter("precision", new Exponential(0.5));
visits.Observe("events", new NegativeBinomial(mean, precision), counts);
```

```fsharp
let counts = Response.Poisson(ReadOnlySpan<int>([| 3; 0; 10; 0; 5; 1; 2; 6 |]))
let visits =
    bayes {
        let! mean = parameter "mean" (Gamma(2., 1.))
        let! precision = parameter "precision" (Exponential 0.5)
        do! observeCounts "events" (NegativeBinomial(mean, precision)) counts
    }
    |> build
```

`Response.Poisson` holds the counts. Use the same rows with `Poisson(mean)` in a second model to
[compare their leave-one-out scores](#compare-predictive-accuracy). A mean of zero allows only zero events. If you
have the log mean, pass `Functions.Exp` of it. The likelihood keeps the logarithm even if the mean rounds to zero.
Simulation first draws a gamma rate, then a Poisson count. If the mean, sampled rate or count exceeds
`int.MaxValue`, simulation throws `OverflowException`.

## Fit counts with any probability

A [regression specification](#compile-logistic-regression) computes the probability of success from a design matrix. If
your probability has another form, pass it to `Binomial` as an expression. If you have its log odds, ln(p/(1 − p)), pass
`Functions.Logistic` of them.

In this example a test finds a share of the affected people, called its sensitivity, and gives a false alarm for 5% of
the others. The second set of counts has the log odds that a treatment works at each of three doses.

```csharp
var screening = new Model();
var prevalence = screening.Parameter("prevalence", new Beta(2, 8));
var sensitivity = screening.Parameter("sensitivity", new Beta(18, 2));
var positive = prevalence * sensitivity + (1 - prevalence) * 0.05;
screening.Observe("positives", new Binomial(positive), Response.Binomial([12, 9], [80, 60]));
screening.Outcome("next", new Binomial(positive), trials: [100]);

var middle = screening.Parameter("middle", new Normal(2, 1));
var slope = screening.Parameter("slope", new LogNormal(0, 0.5));
var logit = slope * (Expr.Constant([1, 2, 3]) - middle);
screening.Observe("cured", new Binomial(Functions.Logistic(logit)), Response.Binomial([2, 5, 9], 10));
```

```fsharp
let screening =
    bayes {
        let! prevalence = parameter "prevalence" (Beta(2., 8.))
        let! sensitivity = parameter "sensitivity" (Beta(18., 2.))
        let falseAlarms = (1. - prevalence) * 0.05
        let positive = prevalence * sensitivity + falseAlarms
        let tests = Response.Binomial(ReadOnlySpan<int>([| 12; 9 |]), ReadOnlySpan<int>([| 80; 60 |]))
        do! observeSuccesses "positives" (Binomial positive) tests

        let! middle = parameter "middle" (Normal(2., 1.))
        let! slope = parameter "slope" (LogNormal(0., 0.5))
        let logit = slope * (Expr.Constant(ReadOnlySpan<float>([| 1.; 2.; 3. |])) - middle)
        let cured = Response.Binomial(ReadOnlySpan<int>([| 2; 5; 9 |]), 10)
        do! observeSuccesses "cured" (Binomial(Functions.Logistic logit)) cured
    }
    |> build
```

- **Prefer the log odds.** Every finite value gives a probability between 0 and 1, so no position is left out. It also stays
  accurate near both limits. A `double` near 1 has a spacing of about 1e-16, so 1 − p loses digits as p approaches 1, and
  p rounds to 1 where the log odds are above about 36.7. Log odds of 40 still give the log probability of a failure.
- `Binomial` calculates with the log odds if the expression is a beta value `p`, `Functions.Logistic(x)`,
  `spec.PredictMean(beta)` of a logistic regression, `1 - p` of any of these, or a lookup of their rows.
  `PredictExpectedResponse` and `Simulate` then use them too.
- This works only if nothing else happens to the probability. `new Binomial(0.9 * Functions.Logistic(x))` calculates with
  the rounded probability.
- If the expression is `Functions.Exp(x)` or a lookup of its rows, `Binomial` uses x as the log probability of a
  success. A probability too small for a `double` then still has a finite log. Write a product of small probabilities as
  the exponential of a sum of logs to get the same.
- A probability of exactly 0 is possible only without successes, and one of exactly 1 only without failures. The log
  probability is then 0. Otherwise it is minus infinity. A fit rejects such a position, and an update gives the draw a
  weight of zero.
- If the expression gives a value below 0 or above 1, there is no such probability. A fit rejects the position, so the
  posterior is limited to the parameters that give a probability. The rejected steps count as divergences. An update,
  `PredictExpectedResponse` and `Simulate` throw `ArithmeticException`. A constant outside the range throws
  `ArgumentOutOfRangeException` before the name is reserved.
- A sum that should be exactly 1 can round to a slightly larger value, which is also rejected. Use the log odds, or
  rewrite the expression, if your data favor probabilities that close to 1.
- The probability has one value for all rows or one per row. A missing count is an error.
- **Rows without trials.** A row can have 0 successes in 0 trials, such as a clinic that nobody visited in a week. Its log
  probability is exactly 0, so it changes neither the density nor the gradient. Its probability must still be between 0
  and 1. This also holds for `BetaBinomial`, a logistic regression and the `trials` of `Outcome`, where the simulated
  count is 0.
- The density, simulated counts and [leave-one-out scores](#compare-predictive-accuracy) are those of the binomial
  regression with the same log odds.

## Fit counts that vary more than a binomial

A binomial model gives every row with the same predictors the same probability. Real counts often vary more. A
beta-binomial model gives each row its own probability from a beta distribution, and then removes that probability from
the model by integration. No parameter per row is needed.

```csharp
var tests = Response.Binomial([1, 9, 5, 2, 8, 10, 0, 6], 10);
var overdispersed = new Model();
var rate = overdispersed.Parameter("rate", Beta.FromMeanAndConcentration(0.25, 8));
var size = overdispersed.Parameter("size", new LogNormal(1, 1));
var passes = BetaBinomial.FromMeanAndConcentration(rate, size);
overdispersed.Observe("passes", passes, tests);
overdispersed.Outcome("next", passes, trials: [20]);
```

For n trials the mean count is nα/(α + β). With p = α/(α + β), the variance is
n p (1 − p)(α + β + n)/(α + β + 1). As α + β grows, the counts approach a binomial distribution. With one trial per
row the two models are the same, so the data cannot tell you α + β.

- α and β have the same meaning and the same checks as in `Beta`. Each has one value for all rows or one per row.
- The log probability includes every constant. It stays accurate for up to 2,147,483,647 trials and for large shapes,
  where a difference of `Functions.LogGamma` values would not.
- `Observe` takes a `BinomialResponse` from Modeling, so a binomial regression can use the same counts. A missing count
  is an error.
- `PredictExpectedResponse` returns nα/(α + β). `Simulate` draws a probability for each row and then a count.
- `BetaBinomial.FromMeanAndConcentration(0.25, 8)` gives `new BetaBinomial(2, 6)`. In 10 trials the mean count is 2.5
  and the variance is 3.75. Each input can be common to all rows or have one value per row.
- To use a design matrix, pass `BetaBinomial.FromMeanAndConcentration(spec.PredictMean(beta), size)`. With a logit
  link this keeps the [log odds](#use-log-normal-and-beta-priors) even where the probability rounds to 0 or 1.
- Use [leave-one-out scores](#compare-predictive-accuracy) to compare this model with a binomial model.

## Divide a total among categories

Suppose each child knows some words in sign alone, some in speech alone and some in both. Count each word once. A
Dirichlet-multinomial model lets the proportions vary from child to child. Each row below gives one child's counts in
that order. The row total is the number of words the child knows.

```csharp
var words = new Model();
var counts = Response.Multinomial([[3, 4, 3], [7, 0, 0], [0, 0, 0], [1, 7, 2]]);
var size = words.Parameter("size", new LogNormal(1, 0.5));
var law = new DirichletMultinomial(0.3 * size, 0.4 * size, 0.3 * size);
words.Observe("words", law, counts);
words.Outcome("next", law, trials: [20]);
```

```fsharp
let rows = [| [| 3; 4; 3 |]; [| 7; 0; 0 |]; [| 0; 0; 0 |]; [| 1; 7; 2 |] |]
let counts = Response.Multinomial(ReadOnlySpan<int array>(rows))
let words =
    bayes {
        let! size = parameter "size" (LogNormal(1., 0.5))
        let law = dirichletMultinomial [| 0.3 * size; 0.4 * size; 0.3 * size |]
        do! observeCategories "words" law counts
        do! outcomeCategories "next" law [| 20 |]
    }
    |> build
```

Give each category a positive shape. The shapes sum to the concentration, here `size`. To set the mean proportions,
choose positive values that sum to one and multiply each by the concentration. With 20 words the expected counts are
6, 8 and 6. A smaller concentration lets the proportions vary more. Each shape can be common to all rows or have one
value per row. The sum must be finite. With two categories, the first count follows a `BetaBinomial` with those shapes.

- `LogLikelihood` gives one log probability per row. [Leave-one-out scoring](#compare-predictive-accuracy) holds out
  all the counts of one child together. A row with no trials has log probability and score 0. It still needs valid shapes.
- `PredictExpectedResponse` and `Simulate` return the cells in row order. For example,
  `words.Simulate(fit, 4)["words"].Draws(5)` gives draws of the second child's count in both languages. A summary labels
  that cell `words[1, 2]`, with the row and then the category. Both start at 0. The dimension of the result is `cell`,
  because each observation has several.
- After each simulated category, the next one uses the trials left by that draw. The counts always add up to the row
  total, even if all the observed words fell in one category.

## Fit counts with any rate

Some counts have no known upper limit, such as the calls in an hour. A
[regression specification](#compile-poisson-regression) computes the logarithm of their expected number from a design
matrix. If your expected number has another form, pass it to `Poisson` as an expression. If you have its logarithm, pass
`Functions.Exp` of it.

In this example a detector counts a constant background and a signal that grows with the strength of a source. The second
set of counts has the logarithm of the expected number of faults in each of three weeks. The first week had two machines
and the others had four.

```csharp
var detector = new Model();
var background = detector.Parameter("background", new HalfNormal(5));
var gain = detector.Parameter("gain", new HalfNormal(5));
var expectedEvents = background + gain * Expr.Constant([0, 1, 2, 4]);
detector.Observe("events", new Poisson(expectedEvents), Response.Poisson([2, 5, 7, 14]));
detector.Outcome("next", new Poisson(background + gain * 3), count: 1);

var start = detector.Parameter("start", new Normal(0, 1));
var decline = detector.Parameter("decline", new HalfNormal(1));
var machines = Expr.Constant([Math.Log(2), Math.Log(4), Math.Log(4)]);
var logFaults = start - decline * Expr.Constant([0, 1, 2]) + machines;
detector.Observe("faults", new Poisson(Functions.Exp(logFaults)), Response.Poisson([4, 5, 2]));
```

```fsharp
let detector =
    bayes {
        let! background = parameter "background" (HalfNormal 5.)
        let! gain = parameter "gain" (HalfNormal 5.)
        let expectedEvents = background + gain * Expr.Constant(ReadOnlySpan<float>([| 0.; 1.; 2.; 4. |]))
        let events = Response.Poisson(ReadOnlySpan<int>([| 2; 5; 7; 14 |]))
        do! observeCounts "events" (Poisson expectedEvents) events

        let! start = parameter "start" (Normal(0., 1.))
        let! decline = parameter "decline" (HalfNormal 1.)
        let machines = Expr.Constant(ReadOnlySpan<float>([| log 2.; log 4.; log 4. |]))
        let logFaults = start - decline * Expr.Constant(ReadOnlySpan<float>([| 0.; 1.; 2. |])) + machines
        let faults = Response.Poisson(ReadOnlySpan<int>([| 4; 5; 2 |]))
        do! observeCounts "faults" (Poisson(Functions.Exp logFaults)) faults
    }
    |> build
```

- The rate is the expected count of a row. If the rows cover different times, areas or numbers of machines, multiply the
  rate by that exposure, or add the logarithm of the exposure to the logarithm of the rate.
- **Prefer the logarithm.** Every logarithm up to about 709 gives a positive rate, so no position is left out. It also
  tells rates apart where they are too small for a `double`. A larger logarithm overflows. A fit then rejects the
  position, and an update gives the draw a weight of zero.
- `Poisson` calculates with the logarithm if the expression is a half-normal, log-normal or beta value,
  `Functions.Exp(x)`, `Functions.Logistic(x)`, `1 - Functions.Logistic(x)`, `spec.PredictMean(beta)` of a Poisson
  regression, or a lookup of their rows.
- This works only if nothing else happens to the rate. `new Poisson(2 * Functions.Exp(x))` calculates with the rounded
  rate. The gradient then needs the count divided by the rate. If that overflows, a fit rejects the position even though
  the rate fits in a `double`. For a very small exposure, such as 1e-300, add its logarithm inside `Functions.Exp`.
- A rate of exactly 0 is possible only if the count is 0, as in a row without exposure. The log probability is then 0.
  Otherwise it is minus infinity. A fit rejects such a position, and an update gives the draw a weight of zero.
- If the expression gives a value below 0, there is no such rate. A fit rejects the position, so the posterior is limited
  to the parameters that give a rate. The rejected steps count as divergences. To avoid them, give each part of a sum a
  prior on positive values, as the background and the gain have here. An update, `PredictExpectedResponse` and
  `Simulate` throw `ArithmeticException`. A negative constant throws `ArgumentOutOfRangeException` before the name
  is reserved.
- The rate or its logarithm has one value for all rows or one per row. A missing count is an error.
- The variance of a count is its rate. Real counts often vary more, so compare
  [simulated counts](#predict-means-and-simulate-outcomes) with yours.
- `PredictExpectedResponse` returns the rate. `Simulate` throws `OverflowException` for a rate above 2,147,483,647.
- The density, simulated counts and [leave-one-out scores](#compare-predictive-accuracy) are those of the Poisson
  regression with the same logarithm.

`Poisson` and `NegativeBinomial` both derive from `CountDistribution` and take a `PoissonResponse` for exact counts.
Both also accept [counts reported as ranges](#fit-counts-reported-as-ranges). `Binomial` and `BetaBinomial` derive
from `SuccessDistribution` and take a `BinomialResponse`, which holds the number of trials of each row. A distribution
with the other kind of data does not compile.

## Fit counts reported as ranges

Suppose a table gives the number of cases in each of three districts with the same population. It reports zero in the
first district and 12 in the third. To protect privacy, the publisher replaces any count from 1 through 9 with the same
label. The second district has that label. The model adds the probabilities of all nine possible counts and takes the
logarithm of the sum.

```csharp
var hidden = new CountRange(1, 9);
var districts = new Model();
var rate = districts.Parameter("rate", new LogNormal(1, 1));
districts.Observe("cases", new Poisson(rate), [new CountRange(0), hidden, new CountRange(12)]);

var prior = districts.SamplePrior(500, 41);
var simulated = districts.Simulate(prior, 42)["cases"].Draws(1);
var wouldHide = simulated.Count(hidden.Contains);
```

```fsharp
let hidden = CountRange(1, 9)
let districts =
    bayes {
        let! rate = parameter "rate" (LogNormal(1., 1.))
        do! observeCountRanges "cases" (Poisson rate) [| CountRange 0; hidden; CountRange 12 |]
    }
    |> build

let prior = districts.SamplePrior(500, 41UL)
let simulated = districts.Simulate(prior, 42UL).["cases"].Draws(1)
let wouldHide = simulated |> Seq.filter hidden.Contains |> Seq.length
```

Both limits are inclusive. `CountRange(12, 12)` means the same as `CountRange(12)`. Every range needs a finite upper
limit. The model treats the rows as independent given the parameters. It does not enforce a published total across
districts.

If counts vary more than a Poisson model allows, use a [negative binomial](#fit-counts-that-vary-more-than-a-poisson)
with the same observations. For example, to set the precision to 2, replace `new Poisson(rate)` with
`new NegativeBinomial(rate, 2)` in C# or `Poisson rate` with `NegativeBinomial(rate, 2.)` in F#.

`Simulate` draws a new count for each district, which can fall outside the published range. The examples count how
often the publisher would hide the second district's simulated count. Apply the same rule to any row, even if the
table gave its exact count. To check the fitted model, pass posterior draws to `Simulate` in place of the prior draws.

For [leave-one-out scoring](#compare-predictive-accuracy), each district contributes one log likelihood.
`ModelComparison.Compare` checks both limits. An exact count of 5 and a report of 1 through 9 describe different
observations, even if the underlying count was 5.

## Calculate with model expressions

The first seven functions below work element by element. Each argument can be a single value or a vector. A single
value pairs with every element of a vector. Vectors must have the same length.

| Function | Result |
| --- | --- |
| `Functions.Max(x, y)` | The larger value |
| `Functions.Min(x, y)` | The smaller value |
| `Functions.Clip(x, lower, upper)` | The nearer limit if x is outside the range, otherwise x |
| `Functions.Sqrt(x)` | The nonnegative square root. A negative value rejects the position |
| `Functions.Softplus(x)` | ln(1 + exp(x)), even when exp(x) would overflow |
| `Functions.Log1mExp(x)` | ln(1 − exp(x)) for x ≤ 0. A positive value rejects the position |
| `Functions.Expm1(x)` | exp(x) − 1, even when exp(x) would round to 1 |
| `Functions.Concat(x, y, …)` | One vector with all the elements in order. The lengths can differ |
| `Functions.CumulativeSum(x)` | One total per element, from the first through that element |

For example, start a trend at zero and add one change per year. If the changes in a draw are 2, −1 and 3,
the four levels are 0, 2, 1 and 4.

```csharp
var trend = new Model();
var changes = trend.Parameter("changes", new Normal(0, 1), new Dimension("year", 3));
var levels = Functions.CumulativeSum(Functions.Concat(0, changes));
trend.Deterministic("levels", levels);
```

```fsharp
let trend = Model()
let changes = trend.Parameter("changes", Normal(0., 1.), Dimension("year", 3))
let levels = Functions.CumulativeSum(Functions.Concat(Expr.FromDouble 0., changes))
trend.Deterministic("levels", levels) |> ignore
```

`Max` and `Min` split the gradient equally at a tie. `Clip` computes `Min(Max(x, lower), upper)`, so the upper limit
wins if the limits cross. At a single limit the value and that limit get half each. If all three are equal, x and
the lower limit each get a quarter and the upper limit gets half. **Outside the limits the slope with respect to x
is zero.** The No-U-Turn Sampler (NUTS) can get stuck there. At zero the slope of the square root from the right is
infinite. The model uses zero for the gradient there.

If x is the logarithm of a probability, `-Functions.Expm1(x)` gives the probability of the opposite outcome.
`Functions.Log1mExp(x)` gives its logarithm. For example, at x = −40 the probability of the opposite outcome
rounds to 1, but its logarithm is about −4.25 × 10⁻¹⁸. At x = 0 the logarithm is minus infinity.

## Add up probabilities stored as logarithms

A model works with the logarithms of probabilities. Sometimes you need the logarithm of a sum of probabilities, for
example when a value can come from one of two sources. `Functions.Log(Functions.Sum(Functions.Exp(x)))` fails for small
probabilities, because exp(−800) rounds to zero in a `double`. A few hundred observations can give a log probability of
that size. Use these functions instead:

| Function | Result |
| --- | --- |
| `Functions.LogSumExp(x)` | ln(exp(x₁) + exp(x₂) + …), one value for the whole vector |
| `Functions.LogAddExp(x, y)` | ln(exp(x) + exp(y)) for each pair of elements. A single value pairs with every element |

A distribution can return an expression with one term per observation. `LogDensities` gives log densities for real
values and `LogProbabilities` gives log probabilities for counts, including successes, ranges and category counts.
For multivariate normal data or category counts, one row gives one joint term. The methods copy the data and include
the same constants and checks as `Observe`. They add no evidence. Combine the terms, then call `AddLogDensity` once.
Calling `Observe` as well would count the data twice.

**Which sum comes first?** If all rows share one unknown, add the row log probabilities for each possible value, add
its log prior probability once, then use `LogSumExp`. If each row makes its own choice, use `LogAddExp` within each row
before summing the rows. NUTS samples only the continuous parameters in both cases.

### When did the rate change?

The [ChangeYear sample][change-year] fits two accident rates with one change year shared by all observations.
The [C# model][change-csharp] and [F# script][change-fsharp] use `Poisson.LogProbabilities` twice to score each
observed year at both rates. A running total gives the log likelihood for each possible split. Add the log prior
probability of each year to get `joint`, then combine years.

```csharp
var total = Functions.LogSumExp(joint);
model.AddLogDensity(total);
model.Deterministic("year", Functions.Exp(joint - total));
```

```fsharp
let total = Functions.LogSumExp joint
do! addLogDensity total
let! _ = deterministic "year" (Functions.Exp(joint - total))
```

At each draw, subtracting `total` and exponentiating gives the conditional probabilities of all 111 years.
They sum to one. After fitting, `fit["year"].Summaries()` averages each probability with the draw weights, which
are equal for NUTS and can differ after reweighting. Normalize within each draw before averaging.

### Which instrument gave each reading?

In [NormalMixture][normal-mixture], a precise instrument and a coarse one both measure a known zero. Each reading
independently comes from the precise instrument with probability p. The [C# model][mixture-csharp] and
[F# script][mixture-fsharp] give p a uniform prior. With the functions from `Axiotypic.Bayesian.Functions` in scope,
combine the two sources within each row.

```csharp
var precise = Log(p) + new Normal(0, 1).LogDensities(readings);
var coarse = Log(1 - p) + new Normal(0, 5).LogDensities(readings);
var rows = LogAddExp(precise, coarse);
model.AddLogDensity(Sum(rows));
model.Deterministic("precise", Exp(precise - rows));
```

```fsharp
let precise = Log p + Normal(0., 1.).LogDensities(readings)
let coarse = Log(1. - p) + Normal(0., 5.).LogDensities(readings)
let rows = LogAddExp(precise, coarse)
do! addLogDensity (Sum rows)
let! _ = deterministic "precise" (Exp(precise - rows))
```

Here `fit["precise"].Summary(i).Mean` is the chance that the precise instrument gave reading `i`. The chance for
the coarse instrument is one minus that value. Each row has its own denominator. The probabilities across rows need
not sum to one. [Check convergence](#check-convergence-and-sampling-precision) before using either fit.

`AddLogDensity` supplies a custom factor. It prevents prior sampling and does not register a named observation for
prediction, simulation or leave-one-out scoring.

[change-year]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/ChangeYear/README.md
[change-csharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/ChangeYear/ChangeYearModel.cs
[change-fsharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/ChangeYear/ChangeYear.fsx
[normal-mixture]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/NormalMixture/README.md
[mixture-csharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/NormalMixture/NormalMixtureModel.cs
[mixture-fsharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/NormalMixture/NormalMixture.fsx

### Limits of sums on the log scale

- **More than two sources.** Add the next one to the result, as in `LogAddExp(LogAddExp(x, y), z)`.
- **Derivatives.** The derivative for each term is its share of the total. The shares add up to one, and equal terms
  have equal shares.
- **Impossible terms.** Minus infinity is the logarithm of zero. A fit normally rejects a position with an infinite
  value anywhere. It accepts minus infinity in a term of these two functions, and gives that term a share of zero. The
  term must come from `Functions.Log` or `Functions.Log1mExp` of zero or from a count likelihood. It can pass through
  `Functions.Sum`, `Functions.Gather`, `Functions.Concat`, an addition, or a subtraction of a finite value.
  If every term is impossible, the fit rejects the position. `PredictExpectedResponse` and `Simulate` follow the same
  rules and throw an `ArithmeticException` where a fit would reject.
- **Overflow.** A sum of finite values below about −1.8e308 also gives minus infinity. That is not a probability of zero,
  so the fit rejects the position.
- **Derivatives at zero.** The derivative through an impossible term is zero. If a probability is exactly zero but still
  changes with a parameter, the gradient leaves out that change. For example, `LogAddExp(Log(x), 0)` is ln(x + 1), with
  a derivative of 1 at x = 0, but the gradient there is 0.
- **Outputs.** `Deterministic` cannot store minus infinity. If a term is impossible at a draw, `Sample` throws an
  `ArithmeticException`. Record the probability, `Functions.Exp(term)`, instead of its logarithm.
- Plus infinity and NaN reject the position. `Expr.Constant` still takes finite values only.

A probability that rounds to zero counts as impossible too, even if its true logarithm is the largest term. The total then
leaves it out without a warning. Never leave the logarithms on the way to a term:

| | Code | Result for x = −800 and y = −900 |
| --- | --- | --- |
| Wrong | `LogAddExp(Log(0.5 * Exp(x)), y)` | −900, because `0.5 * Exp(x)` rounds to zero |
| Right | `LogAddExp(Math.Log(0.5) + x, y)` | −800.69 |

## Take a leapfrog step

This section and the next three use the parts of the sampler directly. They are in the namespace
`Axiotypic.Bayesian.Sampling`. You need them only to sample a density of your own, or to control each step. For a model,
call [`Model.Sample`](#inspect-named-posterior-draws). It and `NutsOptions` are in `Axiotypic.Bayesian`.

[LeapfrogIntegrator][leapfrog] advances a position and momentum for any
[ILogDensity][log-density]. It uses the two half momentum updates and full position update in
[Neal, MCMC Using Hamiltonian Dynamics, equations 2.28–2.30](https://arxiv.org/abs/1206.1901). The example uses the
compiled regression above with a diagonal inverse mass. Omitting the second constructor argument gives unit mass.

```csharp
using Axiotypic.Bayesian.Sampling;

var integrator = new LeapfrogIntegrator(target, [0.25, 1.0 / 3]);
var start = integrator.CreateState([1, 2], [0.5, -1]);
var endpoint = start.Copy();
bool advanced = integrator.TryStep(endpoint, stepSize: 0.05);
double energyChange = (endpoint.KineticEnergy - start.KineticEnergy) - (endpoint.LogDensity - start.LogDensity);
```

For position q, momentum p and inverse mass W, the Hamiltonian is ½ pᵀ W p − log π(q). The gradient is that of the log
density. The momentum updates therefore add half the signed step times this gradient. Position advances by the full
step times W p using the intermediate momentum. The example estimates the energy change from the two components. The
Hamiltonians can round to the same value at a large offset, and the changes in the components can also round to the same
value. NUTS keeps the rounding error of each Hamiltonian to handle both cases. In a custom target, omit constants large
enough to hide changes in the log density itself.

- `CreateState` copies the coordinates and evaluates the initial density and gradient once. Inverse masses must be
  finite and positive. Position, momentum and inverse mass have the target's unconstrained dimension.
- `TryStep` accepts either direction. Each completed step uses one new target evaluation. A non-finite
  proposal returns false and leaves the previous state intact. Invalid arguments and target exceptions
  propagate. During a sampling trajectory, treat `false` as a divergence and stop. Choosing a smaller
  step in response to a failure can break reversibility. Retry only outside the sampling trajectory,
  for example when searching for an initial step size during warm-up.
- State views are borrowed until the next step. Use `Copy()` to retain or branch from an endpoint. Start a new
  trajectory with `endpoint.Copy(newMomentum)` to reuse the position, gradient and log density. Only the kinetic energy
  and Hamiltonian need recalculation. Keep each mutable state on one trajectory. Independent states can share the
  integrator if the target supports concurrent evaluation.

## Build a No-U-Turn trajectory

Use the same integrator for successive [NUTS transitions][trajectory]. The starting state
owns a cached evaluation of the Gaussian target above. Each `Transition` samples fresh Gaussian
momentum with covariance equal to the mass, then reuses that evaluation.

```csharp
var nuts = new NutsTrajectory(integrator, stepSize: 0.4, maxDepth: 8);
var rng = new Axiotypic.Numerics.RandomNumbers.Philox(17);
var draw = nuts.Transition(start, rng);
var next = nuts.Transition(draw.State, rng);
var position = next.State.Position.ToArray();
```

For a caller that has already drawn the initial momentum, `nuts.Build(start, rng)` uses it directly.
Both methods preserve their input, including on divergence. Keep one generator per independent chain
and advance it across transitions. Use the selected position, log density and gradient together.
The state owns its buffers. Copy a span if its contents must survive later in-place leapfrog steps.

Each doubling chooses a direction and attempts 1, 2, 4, … new steps. Inside each proposed half the
algorithm selects a state in proportion to exp(H₀ − H). When appending a complete half, it replaces
the current selection with probability min(1, new weight / old weight). The computation uses log
weights relative to the initial energy. See [Betancourt, Appendix A.3](https://arxiv.org/abs/1701.02434)
and [Hoffman and Gelman, Algorithm 3](https://jmlr.org/papers/v15/hoffman14a.html).

| Termination | What happens to the selection |
| --- | --- |
| `Turning` | Stop when the displacement from left to right has a nonpositive dot product with either endpoint momentum. Each join is checked end to end, then from each end to the nearest state of the other half. A turn inside the new half discards that half. A turn of the full joined tree retains the completed doubling. |
| `Divergence` | Discard the proposed half on a failed step, non-finite energy change or increase above `maxEnergyIncrease` (default 1000). Stop immediately. |
| `MaximumDepth` | Keep the selection after `maxDepth` complete doublings, at most 2^maxDepth − 1 steps. The default depth is 10. |

Keep the default energy limit. It detects numerical failure and is measured from the start of each
trajectory, so where a trajectory stops depends on where it starts. At 1000 the effect is negligible.
A limit near one biases the draws, even for a standard normal target.

`Depth` counts incorporated doublings. `LeapfrogSteps` and `MeanAcceptance` include attempts in discarded
subtrees. A failed step contributes zero acceptance and an infinite `MaximumEnergyIncrease`.
Warm-up uses this mean to adjust the next step size. There is no additional accept/reject draw.

## Adapt the step size during warm-up

For a new chain, start from a finite state and use a fresh generator. Continue that same stream
for sampling. The returned trajectory already uses the **smoothed** step size.

```csharp
var stream = new Axiotypic.Numerics.RandomNumbers.Philox(412);
var warm = NutsWarmup.Run(start, stream, iterations: 500);
double stepSize = warm.Trajectory.StepSize;
var first = warm.Trajectory.Transition(warm.State, stream);
var second = warm.Trajectory.Transition(first.State, stream);
```

[Warm-up][warmup] leaves the caller's state and diagonal mass unchanged. It retains only
the last endpoint and aggregate diagnostics. Exclude that endpoint and all adaptation transitions
from posterior summaries. To skip adaptation entirely, construct a fixed-step trajectory directly.

- Unless you pass `initialStepSize`, draw momentum once and try one leapfrog step of size 1. Double or halve the step
  until acceptance crosses 0.5. Every trial reuses the initial position and momentum. A non-finite proposal triggers a
  smaller step. The search fails if the step leaves the representable range before finding a crossing.
- During warm-up each transition gets fresh momentum. One update uses its `MeanAcceptance`, giving each trajectory
  equal weight regardless of the number of leapfrog steps attempted. Dual averaging uses γ = 0.05, t₀ = 10, κ = 0.75
  and center log(10 ε₀). See [Hoffman and Gelman, Algorithms 4 and 6](https://jmlr.org/papers/v15/hoffman14a.html).
- `InitialStepSize` records the first step size. `Divergences`, `MaximumDepthHits`, `LeapfrogSteps` and `MeanAcceptance`
  cover only the requested warm-up iterations. Inspect these diagnostics and monitor sampling transitions separately. A
  completed warm-up alone cannot establish convergence. Check scaling and the starting point when divergences persist.
  Cancellation takes effect before the next leapfrog step.

### Choose a target acceptance

`NutsOptions.TargetAcceptance`, `NutsWarmup.Run` and `NutsWarmup.RunAdaptive` default to **0.9**. This is a target
for adapting the step size. The mean acceptance of the retained draws can differ. At the default 500 warm-up
transitions, diagonal mass adaptation ends after transition 450. The last 50 adjust only the step size.

Start with 0.9 and [check the retained draws](#check-convergence-and-sampling-precision). If a transition diverges,
try 0.95. Smaller steps can help, but usually cost more gradient evaluations and may hit the depth limit more often.
For a consistently reliable fit, try 0.8 if speed matters. Change just the target for each comparison.

```csharp
var baseline = new NutsOptions(Seed: 412) { TargetAcceptance = 0.9 };
var original = model.Sample(baseline);
var trial = model.Sample(baseline with { TargetAcceptance = 0.95 });
var before = original.CheckSampling();
var after = trial.CheckSampling();
```

Repeat with several seeds, matching the seed, starts, warm-up and draw counts within each pair. Inspect both
`Findings` and `Unavailable`. Look for fewer divergences without new depth, energy, R-hat or ESS warnings.
Compare estimates and tail probabilities against a reference when available, allowing for Monte Carlo error.
Compare bulk and tail ESS per second for the quantities you report on reliable fits.

If chains disagree, tails move substantially or trajectories keep hitting the depth limit, check the model.
Center and scale predictors with very different units. For weakly informed groups, try a standard normal deviation
multiplied by the group scale. In the [comparison across datasets][acceptance-study], changing to this noncentered
form helped more than raising the target. Even a fit with zero divergences can miss a tail.

[acceptance-study]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/notes/performance/nuts-target-acceptance/Replication.md

Set the target yourself in an analysis that you will repeat. Changing it can change the draws for the same seed. Saved
fits keep their recorded target.

## Adapt the diagonal mass and run independent chains

```csharp
var settings = new NutsOptions(Seed: 412)
{
    Chains = 4, Warmup = 500, Draws = 1000, MaxDegreeOfParallelism = 2
};
var sample = NutsSampler.Sample(target, settings);
var chain = sample.Chains[0];
double firstCoordinate = chain.Positions[0, 0];
var firstTransition = chain.Diagnostics[0];
var buffer = new double[settings.Chains * settings.Draws * sample.CoordinateCount];
sample.CopyDrawsTo(new System.Numerics.Tensors.TensorSpan<double>(
    buffer, [settings.Chains, settings.Draws, sample.CoordinateCount]));
```

A [chain][sample] owns the retained unconstrained positions. Its read-only tensor view has axes
`[draw, coordinate]`. Use `Parameters` of the compiled model to interpret coordinates, including any transformations.
`CopyDrawsTo` writes a caller-owned `[chain, draw, coordinate]` tensor, including the final axis for a scalar. Every
retained transition has a log density, energy, termination reason, depth, leapfrog count, mean acceptance and maximum
energy increase. Inspect divergences and depth limits separately during warm-up and sampling. These diagnostics
alone cannot establish convergence.

[NutsSampler][sampler] starts each chain at its own random point, so that R-hat can show when chains
disagree. It draws every unconstrained coordinate uniformly between −2 and 2. If the log density or its gradient is not
finite there, the chain tries another point. After 100 tries, sampling stops with an error that names the chain and says
which of the two was not finite. To choose the starting points yourself, pass one finite vector per chain as
`initialPositions`. They are used exactly as given. Do so when the posterior lies far outside this range on the
unconstrained scale. A compiled model supports concurrent evaluation. Use a worker limit of one for a custom target that
requires serial evaluation. The seed and chain index determine each Philox stream. One stream per chain supplies its
random start, its warm-up and its draws, in that order. Each chain takes one worker. If the limit is higher than the
number of running chains, a compiled model with many rows shares the other workers between the chains and uses them
inside each evaluation. By default the scheduler decides how many chains run at once, which can be more than the number
of processors. The number of processors then sets how many workers the rows can use. Set a positive limit to cap both.
Changing the worker limit preserves chain ordering and results for a deterministic target on the same runtime and
hardware. Pass a cancellation token to stop between leapfrog steps. A canceled run returns no partial sample. An
exception thrown while a chain runs stops the other chains and arrives inside an `AggregateException`.

During warm-up and sampling, each active chain can reuse up to 16 states between transitions. Each state needs
48 bytes per unconstrained coordinate for numeric buffers. The sampler allocates states as needed and keeps only
whole states whose buffers fit within 16 MiB per chain. At 4,096 coordinates, all 16 fit in 3 MiB. At 32,768
coordinates, ten fit in 15 MiB. Changing the mass matrix starts a fresh set.

The limit applies only to buffers kept for reuse. A trajectory can need extra states while it runs. The model,
stored draws, diagnostics and named outputs also take space. Reducing `MaxDegreeOfParallelism` can reduce temporary
memory use. It leaves the number of stored draws unchanged.

`NutsWarmup.RunAdaptive` exposes the same warm-up on one starting state. It estimates the diagonal
**inverse mass** from the marginal variances of unconstrained positions. A wider coordinate gets a
larger entry. The schedule follows the [Stan warm-up description](https://mc-stan.org/docs/reference-manual/mcmc.html).

- At 150 or more iterations, reserve 75 initial and 50 final transitions for step-size adaptation
  alone. Start with a 25-transition window, double its length and combine the remainder into the
  last window when another doubling would overrun the final buffer. From 151 to 199 iterations this
  gives one window. Stan ends the first after 25 transitions and uses the few that remain as a second.
- From 20 to 149 transitions, reserve 15% initially and 10% at the end, rounding down. Use one
  window in between. Shorter runs keep the initial mass. Use `AdaptMass = false` for fixed unit
  mass throughout the chain driver, or `NutsWarmup.Run` to keep a supplied diagonal mass.
- Within each window, update the mean and sum of squared deviations online. For a window of n
  positions, shrink each sample variance v to `(n v + 0.005) / (n + 5)` as in
  [Stan's variance adaptation](https://github.com/stan-dev/stan/blob/develop/src/stan/mcmc/var_adaptation.hpp).
  Reset the moments, bracket a new step size and restart dual averaging at the same position.
  The terminal buffer adapts the step size to the final mass. Both stay fixed during sampling.

### Record starts and tuning

Use `NutsSampler.SampleRecorded` in `Axiotypic.Bayesian.Sampling` to keep initialization attempts and warm-up diagnostics.
The record contains private unconstrained coordinates, including rejected points. Store it separately from the posterior.

```csharp
var run = NutsSampler.SampleRecorded(compiled, options);
run.Record.Save(destination);
if (run.Succeeded)
{
    var posterior = run.Sample.ToPosterior();
}
else
{
    Console.Error.WriteLine(run.Failure.Message);
}
```

```fsharp
let run = NutsSampler.SampleRecorded(compiled, options)
run.Record.Save(destination)
let result =
    if run.Succeeded then Ok ((nonNull run.Sample).ToPosterior())
    else Error (nonNull run.Failure)
```

Exactly one of `Sample` and `Failure` is present. The saved flag `run.Record.Succeeded` agrees with `run.Succeeded`.
Success means all chains finished. Check the diagnostics before you use the draws. Cancellation throws without returning
partial draws.

`SamplingRecord.Load(source).Replay(compiled)` requires the same target. It regenerates random starts so that warm-up
continues at the same point in the stream. It copies supplied positions without drawing any random numbers for them.
Use `first.Streams.Intersect(second.Streams)` on two records to find shared children. Changing the worker limit or the
starting positions leaves the assignment unchanged.

### Follow a recorded fit

Give `NutsSampler.SampleRecorded` a fresh `SamplingProgress` for each run. The call stays synchronous. If your
application needs to stay responsive, queue the call once and read the monitor on a display timer. The overload
requires all five arguments. Pass `null` for random starts and `CancellationToken.None` if you do not need to stop.

Here `starts` is an array of vectors, one per chain. Copy both levels before queuing if the caller may change them
while the job waits. The sampler takes its own copy when the call starts. Keep the compiled model available until
the task ends. A custom target must support concurrent evaluation if several workers can run.

```csharp
var progress = new SamplingProgress(options.Chains);
var owned = Array.ConvertAll(starts, row => (double[])row.Clone());
var work = Task.Run(() => NutsSampler.SampleRecorded(compiled, options, owned, progress, token),
    CancellationToken.None);
var snapshot = progress.Read(); // A display timer can repeat this call.
var run = await work;
```

In an F# task expression:

```fsharp
let progress = SamplingProgress(options.Chains)
let owned = Array.map Array.copy starts
let sample () = NutsSampler.SampleRecorded(compiled, options, owned, progress, token)
let work = Task.Run(sample, CancellationToken.None)
let snapshot = progress.Read() // A display timer can repeat this call.
let! run = work
```

The examples pass the caller's `token` to the sampler. They let the queue start the call even if the caller has
already requested a stop. Otherwise the queue could skip the call and leave the monitor in `Waiting`. To stop,
cancel the source of `token` and await the original task. A target evaluation already in progress can delay the stop.

`snapshot.Chains[i]` gives the latest `Phase`, completed `Warmup` transitions and `Retained` draws for chain `i`.
Chains start in `Waiting`, then report `Warmup`, `Sampling` and `Completed`. They publish in batches. Reads can miss
updates and counts can lag a stop. A count tells you neither whether the chains have converged nor when they will
finish. The monitor keeps no draws or starting positions and stays out of the record and replay.

`snapshot.Status` describes the whole run. It changes from `Waiting` to `Running` during setup. The sampler waits
for all workers before reporting `Completed`, `Failed` or `Canceled`. A rejected start or an exception from the target
returns a failed run. Cancellation throws `OperationCanceledException` with the caller's token. The last counts remain
readable in either case. Reusing the monitor throws `InvalidOperationException`.

## Inspect named posterior draws

```csharp
model.Deterministic("mu", spec.PredictMean(beta));
model.Deterministic("change", Contrast.Difference(design, 2, 0).Evaluate(beta));
var posterior = model.Sample(new NutsOptions(Seed: 412) { Chains = 4, Draws = 1000 });
var coefficients = posterior["beta"];
var firstChain = coefficients.ChainValues(0);
double slope = firstChain[100, 1];
var summary = coefficients.Summary(1, level: 0.9);
var probability = posterior.Probability(row => row["beta", 1] > 0 && row["mu", 2] > 4);
```

The example uses the Gaussian model above. `Model.Sample` compiles a snapshot. You can also call `Sample` on a compiled
graph. If you already have the raw result from `NutsSampler.Sample(compiled, settings)`, call `ToPosterior()` on it to
project those same draws without running the sampler again. Custom log densities lack the names and transforms needed
for this projection. Use their raw positions.

[Posterior][posterior] restores each parameter to its declared scale. `Deterministic` records an expression for
evaluation once per retained draw. Its nodes are outside the density and gradient unless separately used in a likelihood
or prior. An invalid output stops projection with the variable, chain, draw and element indices. The raw sampler still
permits inspection of the underlying positions.

Use `GetDraw(chain, draw)` or `Probability` for joint events. `Keep("beta", "mu")` shares the selected immutable buffers
and preserves their alignment. Coefficient blocks retain their training schema and column labels. Vector variables
retain their declared dimension. Sampling diagnostics in `Statistics(chain)`, `Divergences`, `MaximumDepthHits` and
[`Ebfmi(chain)`](#check-that-the-chains-reach-the-edges) exclude warm-up.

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
| `posterior.CopyWeightsTo(destination)` | chain, draw | Caller buffer |

Keep the element axis even for scalars. The NUTS posterior has uniform weights summing to one.
`Weights()` exports an independent flat array in the same order as `Draws()`.

### Choose a credible interval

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

### Name the elements in a summary

A summary shows one line for each element of a parameter or a calculation. Give a `Dimension` a name for each element
to show those names. A dimension of groups shows the group keys.

```csharp
var region = new Dimension("region", ["North", "South"]);
var schoolGroups = GroupIndex.Create(Series.Create(["B", "A", "B"], name: "school"), ["A", "B"]);
var labeled = new Model();
labeled.Parameter("rate", new Normal(0, 1), region);
labeled.Parameter("effect", new Normal(0, 1), Dimension.ForGroups(schoolGroups));
labeled.Parameter("other", new Normal(0, 1), new Dimension("item", 2));
var lines = labeled.SamplePrior(draws: 100, seed: 7).Summary();
// rate[North], rate[South], effect[A], effect[B], other[0], other[1]
```

- A name cannot be null, blank or repeated. `North` and `north` are two names.
- Methods such as `Summary(1)` and `Draws(1)` still find an element by its position.
- Numbers and dates in group keys have the same text in every culture. If you use a key type of your own and two keys
  give the same text, the summary shows positions for all of them.
- A saved file keeps the names and the keys.
- If a calculation has the same names as a parameter or a named calculation in it, or the same group keys, they must be
  in the same order. Another order gives an error. To change the order of the values, use `Functions.Gather`.

### Read a summary table

`fit.Summary()` prints one row per quantity. To limit the table to one variable, use `fit["rate"].Summaries()`.
The default central 90% interval runs from the 5th to the 95th percentile. The table uses the draw weights after an
update. It prints a dash for each unavailable statistic.

- `mean` and `sd` describe the draws. `mcse` estimates the Monte Carlo standard error of the mean. For example, an
  error of 0.05 calls for two decimal places in the printed mean. The row keeps the unrounded number.
- `ess bulk` and `ess tail` report effective sample sizes for the center and tails. `rhat` is the rank-normalized
  R-hat. See [convergence and sampling precision](#check-convergence-and-sampling-precision).

The result is a `SummaryTable`. It implements `IReadOnlyList<ElementSummary>`, so indexing and loops work. If you need
an array, call `ToArray()` in C# or `Seq.toArray` in F#.

### Write results with other options

`SummaryTable`, `ModelRanking`, `CalibrationReport` and `SamplingCheck` describe themselves to the writers of
[Axiotypic.Content](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/src/Axiotypic.Content/README.md).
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

### Choose quantities

`Quantities` lists every element of every variable, in the order of `Summary()`. Choose from it with LINQ in C# or `Seq`
in F#. This example uses the model above.

```csharp
var prior = labeled.SamplePrior(draws: 100, seed: 7);
var chosen = prior.Quantities.Where(q => q.Variable.Name is "rate" or "effect").ToArray();
var table = chosen.Summary(new SummaryOptions(0.8, SummaryInterval.Shortest));
Console.WriteLine(table);
var frame = table.ToDataFrame();
var south = prior.Quantities.Single(q => q.Name == "rate[South]");
double firstDraw = south.ChainValues(0)[0];
double average = south.Draws().Average();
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
let south = prior.Quantities |> Seq.find (fun q -> q.Name = "rate[South]")
let firstDraw = south.ChainValues(0)[ReadOnlySpan [| 0n |]]
let average = south.Draws() |> Array.average
```

This table shows the shortest contiguous interval covering at least 80% of the weight. The rows follow the order of
the selection. `ToDataFrame()` copies every unrounded statistic, including the classic `rHat` and the effective sample
size for the mean, into a new data frame. Unavailable values are `NaN`.

Each `ElementDraws` has its `Variable`, its position in `Element`, its `Name` and its `Source`, which is the set that you
took it from. Prior draws, posteriors, updated draws and predictions all have the list.

`ChainValues(chain)` borrows the draws of one chain and never copies them. `Draws()` copies those of every chain. The
average above counts each draw equally. After an update, multiply each draw by its weight from `Source.Weights()`, which
has the same order as `Draws()`, and add the products. Leave out any draw with a weight of zero. Its value can be NaN,
and that would make the whole sum NaN.

## Check convergence and sampling precision

Start with `CheckSampling()` after a fit. It checks the retained draws, excluding warm-up.

```csharp
var check = posterior.CheckSampling();
Console.WriteLine(check);
```

```fsharp
let check = posterior.CheckSampling()
printfn "%O" check
```

The first line says whether the check passed. A warning follows for each problem and for each check that could not run,
so a missing record does not look like a clean run. With more than 20 problems, the text shows the first 20 and counts
the others. `Findings` and `Unavailable` hold them all. To show them all,
[write the result](#write-results-with-other-options) with `MaxRows` set to `null`.

`Passed` is true only when every check ran and found no problem. **A pass does not prove that the sampler reached
every region.** For example, all the chains can miss the same mode. Use several chains with different starting points.

| For each | The default check warns when |
| --- | --- |
| Chain | Any transition diverges or stops at the depth limit |
| Chain | [E-BFMI](#check-that-the-chains-reach-the-edges) is below 0.3 |
| Quantity | Rank-normalized split R-hat is above 1.01 |
| Quantity | Bulk or tail ESS is below 100 times the number of chains, so below 400 for four chains |

A finding gives the `Diagnostic`, the `Quantity` or zero-based `Chain`, the `Value`, the `Limit` and `Advice`. Each
element of a vector counts as a quantity, including deterministic outputs. An undefined estimate also gives a finding.
For example, constant energy gives an E-BFMI of `NaN`. To change a limit for one call, use
`posterior.CheckSampling(new SamplingCheckOptions(maxRHat: 1.005))` in C# or
`posterior.CheckSampling(SamplingCheckOptions(maxRHat = 1.005))` in F#.

Each check that lacks data appears in `Unavailable` with its `Reason`. For example, a NetMC file records divergences
but omits energies and the reason each trajectory stopped. Reloading those draws cannot restore the missing checks.
Check the original fit before an importance update. Weights change the target, and selection by importance loses the
time order of the draws. Both make the checks unavailable.

### How often good chains raise a warning

Rank R-hat compares variation between half chains with variation within them. It checks the ranks of both the draws
and their distances from the median, so a difference in location or spread can raise a warning. A value above 1.01
calls for investigation. It does not say how far your estimate is from the truth.

If R-hat is the only warning, **run longer first** with several independent starts. Compare chain ranks, estimates
and tail probabilities before and after. If disagreement persists, check the starts, scales and parameterization.
Investigate divergences, depth hits and low E-BFMI separately. Even chains that agree can miss the same mode.
Use bulk and tail ESS and Monte Carlo error to assess precision. With more chains the minimum ESS also rises.

Each additional quantity gives another chance to warn. In a [simulation with 1,000 normal quantities][rhat-study],
R-hat warned in 12 of 12 runs with independent quantities and 1 of 12 with correlation 0.9. These small counts
illustrate how dependence matters. They cannot predict the warning rate for your model.

**Keep the [default of 1.01][rhat-decision] for routine use.** Among [256 NUTS controls][rhat-study], raising
the limit to 1.02 cleared warnings on six accurate fits. It also let five more inaccurate fits pass all checks.

A tighter limit can help when small differences between chains matter. For an exploratory comparison, a second check
at 1.02 shows which larger discrepancies remain. Choose a limit in advance, justify it against the precision you need
and keep the default findings visible.

```csharp
var sensitivity = posterior.CheckSampling(new SamplingCheckOptions(maxRHat: 1.02));
```

```fsharp
let sensitivity = posterior.CheckSampling(SamplingCheckOptions(maxRHat = 1.02))
```

[rhat-study]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/bayesian-rhat/README.md
[rhat-decision]: https://github.com/axiotypic/axiotypic-dotnet/issues/949

The [seeded simulation](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/SamplingWarnings.cs)
starts four chains of 1,000 draws in the standard normal distribution. Each draw has correlation `r` with the previous
one in a Gaussian AR(1) process. The first column is the approximate ESS of the mean, `4000 × (1 − r) / (1 + r)`.
The first row uses independent draws. The last reaches the default minimum ESS.

| Mean ESS | Warnings in 20,000 trials | 1 quantity | Any of 100 | Any of 1,000 |
| ---: | ---: | ---: | ---: | ---: |
| 4,000 | 0 | 0% | 0% | 0% |
| 1,333 | 12 | 0.060% | 5.83% | 45.13% |
| 1,000 | 184 | 0.920% | 60.32% | 99.99% |
| 706 | 1,119 | 5.595% | 99.68% | >99.99% |
| 444 | 7,610 | 38.050% | >99.99% | >99.99% |
| 400 | 11,919 | 59.595% | >99.99% | >99.99% |

Each trial counts once if rank R-hat, bulk ESS or tail ESS warns. The simulation has no NUTS transitions or energies.
For a measured rate `p`, the chance of at least one warning among `m` independent quantities is estimated by
`1 − (1 − p)^m`. Zero means none observed. Rare warnings are hard to estimate, and quantities in a model often move
together. The last two columns illustrate the effect of checking many quantities under independence.

Run the simulation from the repository root.

```shell
dotnet run --file bayesian/samples/SamplingWarnings.cs -c Release --
```

### Match a prediction to its transition

Choose one scalar from `fit.Quantities` or the expected responses computed from that exact fit. Here `y` is
the response in the [four-site example](https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/samples/Troubleshooting).
Inspect all divergent transitions, then look up a draw by its zero-based chain and draw indices.

```csharp
var predictions = model.PredictExpectedResponse(fit);
var first = predictions.Quantities.First(q => q.Variable.Name == "y");
var trace = fit.Trace(first);
foreach (var row in trace.Rows.Where(r => r.Diverged))
{
    Console.WriteLine($"{row.Chain} {row.Draw} {row.Value} {row.LogDensity} {row.LeapfrogSteps}");
}
var initial = trace[0, 0];
var precise = first.Variable.Summary(first.Element).MeetsMeanTolerance(0.03);
```

```fsharp
let predictions = model.PredictExpectedResponse fit
let first = predictions.Quantities |> Seq.find (fun q -> q.Variable.Name = "y")
let trace = fit.Trace first
for row in trace.Rows |> Seq.filter _.Diverged do
    printfn "%d %d %g %g %d" row.Chain row.Draw row.Value row.LogDensity row.LeapfrogSteps
let initial = trace[0, 0]
let precise = first.Variable.Summary(first.Element).MeetsMeanTolerance 0.03
```

`trace[0, 0]` is the first **retained** value. For a native fit, each row uses the corresponding
`fit.Statistics(chain)[draw]`, including energy, depth and termination. Keep [starts and warm-up](#record-starts-and-tuning)
separate. A NetMC import has a divergence flag but lacks energy and termination. Those fields are null.
The missing checks appear in `trace.Check.Unavailable` and prevent a pass.

`trace.Check` checks the whole fit and the chosen prediction. Its findings identify a chain or a quantity.
Use the row's `Diverged` flag to locate a particular transition. Equal seeds, names and dimensions cannot
establish identity. Select from the same fit object, even after `Keep` or a reload. Use the original fit
before reweighting or importance selection. Simulated observations add noise to the expected response and
are excluded. Expected responses for new groups still depend on their group seed.

Set the tolerance for the Monte Carlo standard error of a mean in the quantity's own units. A missing
error cannot meet it. Meeting it says nothing about sampling warnings or predictive fit.

### Check the precision of a reported statistic

Suppose six of nine tosses of a globe landed on water. In the [Globe sample][precision-globe] the probability of
water is `p`. To report the posterior probability that water covers more than half the globe, set an absolute
Monte Carlo error tolerance of one percentage point before fitting.

```csharp
var pDraws = fit["p"];
var aboveHalf = pDraws.ProbabilityPrecision(draw => draw > 0.5);
var median = pDraws.QuantilePrecision(0.5);
var upper = pDraws.QuantilePrecision(0.95);
var spread = pDraws.StandardDeviationPrecision();
var preciseEnough = aboveHalf.MeetsTolerance(0.01);
```

```fsharp
let pDraws = fit["p"]
let aboveHalf = pDraws.ProbabilityPrecision(fun draw -> draw > 0.5)
let median = pDraws.QuantilePrecision 0.5
let upper = pDraws.QuantilePrecision 0.95
let spread = pDraws.StandardDeviationPrecision()
let preciseEnough = aboveHalf.MeetsTolerance 0.01
```

Each result gives the `Estimate`, its `MonteCarloStandardError` (MCSE) and its own `EffectiveSampleSize` (ESS).
For example, `spread.Estimate` describes posterior variation in the water probability. Its MCSE estimates how
much that **standard deviation** would vary across separate runs. The summary table still gives MCSE for the mean.

For a quantity selected from `fit.Quantities`, the same methods use its element index automatically. The
[Precision sample][precision-sample] checks each number against a tolerance in its own units. A probability can
meet its tolerance while an interval endpoint from the same fit needs a longer run.

```csharp
var selected = fit.Quantities.Single(q => q.Name == "p");
var enough = selected.QuantilePrecision(0.95).MeetsTolerance(0.01);
```

```fsharp
let selected = fit.Quantities |> Seq.find (fun q -> q.Name = "p")
let enough = selected.QuantilePrecision(0.95).MeetsTolerance 0.01
```

| Statistic | Values used to estimate ESS | How to read the error |
| --- | --- | --- |
| Probability | One for each draw satisfying the predicate, zero otherwise | Standard deviation of the indicators divided by the square root of their ESS |
| Quantile | One at or below the estimated quantile, zero above | Half the distance between nearby order statistics in the units of the variable |
| Standard deviation | Squared deviations from the pooled mean | Approximate the error of the square root using the slope at the estimated variance |

The calculations split each ordered chain in half for ESS, omitting the middle draw of an odd chain. The point
estimate uses every draw. For a quantile at probability `q`, find the quantiles of Beta(1 + ESS × q, 1 + ESS × (1 − q))
at 0.1586553 and 0.8413447. Convert them to ranks among all draws and round outward.
This local approximation assumes a continuous distribution near the quantile.

Check `Failure` for an unavailable result. The error and ESS are then NaN and `MeetsTolerance` returns false.
Use at least two unweighted chains with twelve or more draws each. Reweighting and selecting particles are
unsupported. For an event, require five observed and five effective occurrences of each outcome. For a quantile,
require the same minimum expected counts in each tail and enough distinct values to resolve the interval.
Zero observed events or a flat stretch of tied values can hide uncertainty.

The [repeated-fit check][precision-check] compares these errors with the spread across fits. Divide that spread by
the square root of the number of fits only for their average. A product of two posteriors needs a separate error
calculation.

[precision-globe]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Globe/README.md
[precision-sample]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Precision/README.md
[precision-check]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Bayesian.Tests/ReferenceValues/README.md#monte-carlo-precision

### Inspect one quantity

```csharp
var values = new double[posterior.Chains * posterior.Draws];
var chains = new System.Numerics.Tensors.TensorSpan<double>(
    values, [posterior.Chains, posterior.Draws]);
coefficients.CopyDrawsTo(1, chains);
var (rHat, ess) = ChainDiagnostics.Evaluate(chains);
var (rankRHat, bulkEss, tailEss) = ChainDiagnostics.EvaluateRanks(chains);
```

[ChainDiagnostics][chain-diagnostics] takes one scalar quantity across chains. A single chain's `[draw, element]`
view has a different meaning. The methods accept strided `[chain, draw]` views. `SplitRHat` and `EffectiveSampleSize`
also accept equal-length arrays. Unweighted summaries use sample standard deviation, linearly interpolated equal-tailed
bounds (90% by default) and Monte Carlo standard error of the mean.

`Evaluate` works on the original scale of the draws. It splits each chain in two, omitting
the central draw for odd lengths. Split R-hat compares pooled and within-chain variation. The
[ESS calculation](https://mc-stan.org/docs/2_31/reference-manual/effective-sample-size.html) uses paired
autocorrelations with Geyer's initial monotone sequence. Anticorrelation can give ESS above the draw count. The cap is N
log₁₀ N for N draws after splitting. The weighted overload estimates precision for a self-normalized weighted mean using
[Owen's importance sampling analysis](https://artowen.su.domains/mc/), section 9.2.

Fewer than four draws per chain, non-finite draws or no variation give undefined unweighted diagnostics. Chains stuck
at different constants have infinite R-hat. A single split chain can show drift but cannot demonstrate agreement between
independent starts. Check divergences, depth limits and several parameters together.

[Rank diagnostics][rank-diagnostics] follow [Vehtari et al. (2021)](https://doi.org/10.1214/20-BA1221).
Use `EvaluateRanks` for all three together, or request each by name. They also appear
on each unweighted chain summary. Weighted draws and particles resampled across chains report
`NaN` for all three. After [resampling and moving](#compare-chains-after-moves) or
[importing moved draws](#import-a-fit-from-netmc), rank-normalized R-hat is available
if the chains stayed separate. The Monte Carlo standard error of the mean uses mean ESS.

- `RankNormalizedRHat` takes the larger split R-hat from normal scores of the draws and of absolute deviations from the
  pooled median. Folding helps detect differences in scale even when chain means agree.
- `BulkEffectiveSampleSize` uses the normal scores of the split draws.
- `TailEffectiveSampleSize` takes the smaller ESS for draws at or below the pooled
  5th percentile and at or above the 95th percentile.

The median and quantiles use every draw. Ranks use the retained halves, with ties assigned their average rank.
Both ESS estimates require at least six draws per chain and use the finite-sample autocorrelation truncation of
R's [posterior](https://mc-stan.org/posterior/reference/ess_bulk.html) package. When all folded scores coincide,
`RankNormalizedRHat` uses the unfolded scores alone. This differs from R's `posterior` 1.8.1, which returns `NA`
in this case. It preserves evidence of disagreement for balanced binary outcomes, including infinite R-hat for
chains stuck at different constants. If all retained draws are identical, R-hat is `NaN`. Check that R-hat is finite
before using any convergence threshold.

### Check that the chains reach the edges

R-hat and the effective sample sizes can look good when the chains rarely visit the edges of a posterior. The energy
shows this problem. NUTS gives each draw a random push. The energy of a draw is the kinetic energy of that push, at the
selected state, minus the log density. If the energy changes little from one draw to the next compared with how much it
varies overall, the chain reaches the edges slowly.

`Ebfmi` gives the energy-based fraction of missing information (E-BFMI) of one chain:

```csharp
for (var chain = 0; chain < posterior.Chains; chain++)
{
    Console.WriteLine($"Chain {chain}: E-BFMI = {posterior.Ebfmi(chain):F2}");
}
```

It is the sum of squared changes in energy between consecutive draws, divided by the sum of squared distances from the
mean energy. The method is from [Betancourt (2016)](https://arxiv.org/abs/1604.00695). Independent normal parameters give
about 1. Following the rule of thumb from [ArviZ](https://python.arviz.org/), `CheckSampling()` warns by default if
E-BFMI is below 0.3. With only one draw the check is unavailable. With constant energy it reports an undefined value.
In both cases `Ebfmi(chain)` returns `NaN`.

If a value is low:

- **Look for normal effects that share a scale.** For effects with a `Normal(mu, scale)` prior, try drawing `z` from a
  standard normal and using `mu + scale * z`. The prior stays the same. The example in
  [Compose a varying intercept](#compose-a-varying-intercept) uses `mu = 0`. `GroupEffects` already works this way.
- **Look for very long tails.** If a prior allows values that make no sense, choose one with shorter tails, such as a
  normal or half-normal prior.
- **Use more warm-up** if the step size or the mass had too little time to adapt. More draws make every estimate more
  precise, but they do not remove the cause.

After an update or a resampling step, `Sampler.Ebfmi(chain)` still describes the original run. The new rows have no
energies. `Sampler` is null for draws that began with the prior. A [saved file](#save-and-reload-draws) keeps the
energies.

## How much does the prior matter?

Suppose a measurement is zero and the prior on its mean is standard normal. With a measurement standard deviation
of 10, the prior supplies almost all the precision. With a standard deviation of 0.1, the measurement does. The
posterior mean is zero in both cases. A check of the whole distribution can pick up a change in spread.

```csharp
using Axiotypic.Bayesian;

foreach (var sd in new[] { 10.0, 0.1 })
{
    var model = new Model();
    var mu = model.Parameter("mu", new Normal(0, 1));
    model.Observe("y", new Normal(mu, sd), [0.0]);
    var fit = model.Sample(new NutsOptions(435) { Chains = 2, Warmup = 250, Draws = 200 });
    var result = model.Sensitivity(fit, priorNames: ["mu"]);
    foreach (var changed in new[] { result.WeakerPrior, result.StrongerPrior,
                                   result.WeakerLikelihood, result.StrongerLikelihood })
    {
        var check = changed.UpdateDiagnostics.WeightCheck;
        Console.WriteLine($"Pareto k = {check.ParetoK:F2}, passed = {check.Passed}");
    }

    foreach (var row in result.Quantities)
        Console.WriteLine($"{row.Name}  prior {row.Prior:F3}  likelihood {row.Likelihood:F3}");
}
```

After [checking the chains](#check-convergence-and-sampling-precision), check all four sets of weights. If any
fail, the draws may miss important regions of the changed distribution. Refit at the powers of interest before
drawing conclusions. Each result also gives the reweighted draws. For example, compare
`result.StrongerPrior["mu"].Summary().Mean` with `fit["mu"].Summary().Mean` to see the direction of a shift.

Here is one run with the seed above. All four weight checks passed for each fit.

| Measurement standard deviation | Prior sensitivity | Likelihood sensitivity | Largest Pareto k |
| ---: | ---: | ---: | ---: |
| 10 | 0.080 | 0.001 | -0.07 |
| 0.1 | 0.001 | 0.113 | 0.18 |

The scores vary with the seed. Over seeds 1 to 40, the prior score in the first row ranged from 0.061 to 0.149, and the
likelihood score in the second from 0.054 to 0.208.

Use 0.05 as a guide for deciding what to investigate. These scores do not test a hypothesis.

- **High prior, low likelihood.** The prior may be doing most of the work. Check whether it represents what you know.
- **Low prior, high likelihood.** The observations inform this quantity more strongly than the selected priors do.
- **Both high.** Check for tension between the prior and the data. Both can be informative even when they agree.
- **Both low.** These small changes have little effect on the marginal. A different prior family could still matter.

`Sensitivity` uses the [power scaling method of Kallioinen and others](https://doi.org/10.1007/s11222-023-10366-5).
It raises the selected prior factors together, then the likelihood alone, to powers 0.99 and 1.01. It reweights the
original fit each time. The likelihood sums the same terms as `LogLikelihood` over every observed response. The
score averages the cumulative Jensen-Shannon distances per unit change in log base 2 of the power, taking the larger
distance for each quantity and its negative. A constant quantity scores zero. The scores can differ slightly from
ArviZ Stats 1.4.0 because `Reweight` estimates the tail length from the effective sample size of the ratios, while
ArviZ uses the tail effective sample size of the log densities.

Omit `priorNames` to scale every prior. In the [school model](#fit-hierarchical-models), use
`["beta", "school.intercept.scale", "school.slope.scale", "school.correlation"]` to leave the standard normal
priors on `school.intercept.z` and `school.slope.z` unchanged. The result lists the factors in `PriorNames` and
reports sensitivities for every retained parameter and calculation, including the school effects.

To examine the inputs, call `var logs = model.LogPrior(fit);`. Both `logs.Total[chain, draw]` and
`logs["mu"][chain, draw]` use the declared scale. Each name in `logs.Names` gives a conditional log density summed
over a parameter's elements. A free parameter contributes zero. An LKJ prior uses the joint density of the
correlation matrix. The sampler's changes of variables stay at power one.

Use the original fit with all parameters retained. Both calls decline a model with `AddLogDensity` because it does
not identify a prior or a likelihood. For a different question, what observations the model can generate before
seeing the data, use [prior predictive simulation](#predict-means-and-simulate-outcomes).

## Execution and validation

[Expressions][expr] support arithmetic, negation, scalar broadcasting, constants and the
[functions][functions] for logarithms, exponentials, logistic probabilities, sums, sums of logarithms, gathers,
design columns and fixed matrix products. Match vector lengths exactly except for single values. Keep all
parameters in the same model and connect each to the target.

Use `LogLogistic(x)` and `Log1mLogistic(x)` for success and failure log probabilities. The graph also
recognizes `Log(Logistic(x))`, `Log(1 - Logistic(x))` and `Log(Exp(x))` directly. This keeps log values
and gradients finite even when a separately computed probability would round to zero or one.

[Compilation][compiled-model] walks the graph iteratively and gives each distinct node one slice of
storage. It evaluates nodes in dependency order and propagates derivatives in reverse order, as described
by [Baydin et al.](https://jmlr.org/papers/v18/17-468.html). Each operation runs over its whole slice
with `TensorPrimitives`. Exponentials and logarithms use its vector approximations, which are within a few
units in the last place of `Math.Exp` and `Math.Log` and can vary with the processor's vector support.

A sum of 4,096 or more rows that is added straight into the density, such as the likelihood of an `Observe` call, runs
in [blocks][row-blocks] of 1,024 rows instead. Each block runs forward and then backward while its values
are still in the processor's cache. The model alone decides the blocks and the order in which their results are added, so
the number of threads does not change the result. The [measurements][row-block-timings] compare
blocks with whole vectors. Other calculations run as a whole, among them:

- a Gaussian process
- a binomial likelihood of a probability that is not [converted to log odds](#fit-counts-with-any-probability)
- a beta prior, or a gamma, exponential, Student t or half-Student t distribution, with an input that has one value per
  element
- a multivariate normal likelihood
- a vector of rows that two sums use, before the blocks of each sum read it

The two-span call rents private workspace. It and the call below run on the calling thread.
For repeated calls, allocate `new double[target.WorkspaceLength]` once and pass it as a third argument.
Each simultaneous evaluation needs its own gradient and scratch space. A non-finite graph value or final gradient
rejects the position with negative infinity and a NaN gradient. The one exception is
[the logarithm of zero](#add-up-probabilities-stored-as-logarithms). Check for rejection before using the derivative.

## Predict means and simulate outcomes

Continue the Gaussian example. `Model` and its immutable `CompiledModel` snapshot both expose the
following operations. Use the compiled snapshot for repeated calls on a fixed graph.

```csharp
var prior = target.SamplePrior(draws: 1000, seed: 91);
var before = target.Simulate(prior, seed: 92);
var fit = target.Sample(new NutsOptions(93));
var means = target.PredictExpectedResponse(fit);
var after = target.Simulate(fit, seed: 94);
double predictedMean = means["y"].ChainValues(0)[20, 2];
double replicatedValue = after["y"].ChainValues(0)[20, 2];
```

- `SamplePrior` draws every parameter from its prior in declaration order, then evaluates the named calculations. A
  conditional prior sees the preceding draws, including shared scales and group effects. It ignores observations. A free
  parameter, a custom log factor or a custom prior without a draw function prevents this, because a density alone does
  not say how to draw a value.
- `PredictExpectedResponse` returns deterministic calculations and the conditional mean of each response on its
  observed scale. For binomial and beta-binomial data this is trials times mean probability. Use `spec.PredictMean(beta)`
  in a named deterministic calculation for the probability per trial. Another continuous response has the mean of
  [its distribution](#fit-continuous-data).
- `Simulate` draws each response once per joint draw. Gaussian process responses preserve the joint covariance.
  Other continuous outcomes are independent between rows, given the parameters. Binomial and beta-binomial outcomes
  use their own trial counts and Poisson outcomes use their exposure-adjusted means. Count generation uses Numerics'
  `NextBinomial` and `NextPoisson`. An invalid scale, non-finite predictor or unrepresentable count stops simulation.
  Observations and ordinary `Outcome` declarations share a stream per chain, so adding one can change later draws.
  `OutcomeWithNewGroups` uses a separate stream per joint draw, even when every key is fitted. Appending one preserves
  earlier simulations with the same source and seed.

`PriorDraws` has one chain of independent draws. `Predictions.Source` retains the original prior or posterior and the
outputs keep its weights and joint indices. Use `ChainValues` for [draw, observation] and `CopyDrawsTo` for [chain,
draw, observation]. Retain all parameter blocks when using `Keep`. Draws in memory work only with the model that made
them, even if another model has the same names. [Reloaded draws](#save-and-reload-draws) also work with a model that you
declare again in the same way. A prediction cannot be supplied as new parameter draws. Simulation never updates the fit.

### Check each observed response

Does the model predict a plausible range for each observation? Call `CheckPredictions` with prior draws before
fitting, or with posterior draws after checking the fit. For example, for a model with an observed response
named `y`, compare the first observation with its central 90% predictive interval.

```csharp
var prior = model.SamplePrior(1000, 91);
var check = model.CheckPredictions(prior, "y", 92);
var intervals = check.Intervals(0.90);
var pit = check.Pit(93);
var first = intervals[0];
Console.WriteLine($"{check.Observed[0]} in [{first.Lower}, {first.Upper}]? PIT {pit[0]}");
```

```fsharp
let prior = model.SamplePrior(1000, 91UL)
let check = model.CheckPredictions(prior, "y", 92UL)
let intervals = check.Intervals(0.90)
let pit = check.Pit(93UL)
let first = intervals[0]
printfn "%g in [%g, %g]? PIT %g" check.Observed[0] first.Lower first.Upper pit[0]
```

Both methods reuse the same replications. Each result follows `check.Observed` in row order. For a multivariate
response or a table of category counts, each cell gets a marginal check. A 90% interval for each cell does
not give 90% simultaneous coverage. Use [a statistic](#check-a-statistic-within-and-across-groups) to check
relationships between cells.

- `Intervals` takes the two equal-tail quantiles. At the default level of 0.9 these are the 5th and 95th
  percentiles. Ordinary continuous draws use linear interpolation. For counts and weighted draws each endpoint
  is the first simulated value whose cumulative probability reaches the requested percentile. `CoveredMass`
  gives the actual share between the endpoints, including ties. This can exceed 90% for counts.
- The probability integral transform (PIT) places each observation in its predictive distribution. For a
  continuous outcome it gives the share of replications at or below the observation. For a count it picks a
  uniform point in the step between the shares strictly below and at or below the count. For example, if 20%
  fall below and 30% tie, the PIT lies between 0.2 and 0.5. The seed supplies one Philox uniform per count
  in row order. Repeating the seed reproduces those values. It has no effect on continuous outcomes.

Both methods use the simulation weights and ignore zero-weight draws. A posterior check uses the observations
twice, for fitting and for checking, so the model can look better calibrated than it is. Use
[`LooPit`](#check-calibration-with-loo) to check held-out predictions. A [saved file](#save-and-reload-draws)
omits the observations. Rebuild the model after a reload and verify the responses and row order yourself.

### Read the calibration report

Use `CheckCalibration` for a short report on the PIT values. Give it a seed independent of the simulations.

```csharp
var report = check.CheckCalibration(seed: 93);
Console.WriteLine(report);
foreach (var row in report.LeadingObservations)
{
    Console.WriteLine($"Position {row.Position}, PIT {row.Pit}, contribution {row.Contribution}");
}
```

```fsharp
let report = check.CheckCalibration(93UL)
printfn "%O" report
for row in report.LeadingObservations do
    printfn "Position %d, PIT %g, contribution %g" row.Position row.Pit row.Contribution
```

The [PIT test](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Numerics/README.md#pit-values)
asks whether the percentiles spread evenly. `RejectsUniformity` means that `PValue` is below `Level`, by default 0.05.
The approximate p-value cannot exceed 0.5. A larger p-value does not prove calibration. The report lists up to three
positive contributions to the test statistic, largest first. Positions start at zero. Inspect these observations in
context before drawing conclusions about them.

When the test rejects, `Direction` describes a pattern only if both outer quarters of the PIT values support it.

| PIT values below 0.25 | PIT values above 0.75 | Predictions look |
| --- | --- | --- |
| Too few | Too few | Too wide |
| Too many | Too many | Too narrow |
| Too many | Too few | Too high |
| Too few | Too many | Too low |

For each count, the reference is a binomial distribution with one trial per observation and probability 0.25.
Each of the four one-sided comparisons uses a quarter of the chosen level. This is a guide to describing the pattern.
If either count is inconclusive or the test does not reject, the direction is `Unclear`. Strong positive dependence
between observations can cause false alarms.

With `S` simulations, a raw share `s` can be zero or one by chance. The report tests `(S × s + u) / (S + 1)`, with
one uniform draw `u` per observation. For counts the same draw also places the observation within the ties. The
correction is exact for independent draws from the right continuous distribution and approximate for weighted or
dependent draws. `Pit` still gives the original shares. With a posterior fit, use
[leave-one-out predictions](#check-calibration-with-loo) to avoid checking the fit on the data that trained it.

### Check a statistic within and across groups

Can a model reproduce the overall spread and still miss a difference between processes? Give the observed rows
their keys before compiling the model. A label column can describe a predictor the model ignores. Its keys must
match the observation keys in order, even when two responses are equal. Group names may repeat. Keys and names
use ordinal equality. Both constructors copy their inputs.

For a response named `y`, start after `Observe`. Here each process has two rows. Use the same statistic on the
observations and on each whole simulated dataset.

```csharp
string[] keys = ["01", "02", "03", "04"];
model.IdentifyObservations(new ObservationTarget("y", keys, "successes", "known process"));
var groups = new PredictionGroups(keys, ["B", "A", "B", "A"]);
var compiled = model.Compile();
var prior = compiled.SamplePrior(1000, 91);
var check = compiled.CheckPredictions(prior, "y", 92, groups);
var direct = check.Statistic(x => (x[0] + x[2] - x[1] - x[3]) / 2);
var means = check.ByGroup(x => (x[0] + x[1]) / 2);
var gap = means.Contrast("B", "A", (b, a) => b - a);
Console.WriteLine($"{gap.Observed} {gap.AtLeastObserved} {gap.AtMostObserved}");
```

```fsharp
let keys = [| "01"; "02"; "03"; "04" |]
model.IdentifyObservations(ObservationTarget("y", ReadOnlySpan keys, "successes", "known process"))
let groups = PredictionGroups(ReadOnlySpan keys, ReadOnlySpan [| "B"; "A"; "B"; "A" |])
let compiled = model.Compile()
let prior = compiled.SamplePrior(1000, 91UL)
let check = compiled.CheckPredictions(prior, "y", 92UL, groups)
let direct = check.Statistic(fun x -> (x[0] + x[2] - x[1] - x[3]) / 2.)
let means = check.ByGroup(fun x -> (x[0] + x[1]) / 2.)
let gap = means.Contrast("B", "A", fun b a -> b - a)
printfn "%g %g %g" gap.Observed gap.AtLeastObserved gap.AtMostObserved
```

`direct` and `gap` give the same signed difference. For unequal groups, sum the values in each slice and divide
by its length. `means.Names` follows first appearance. `means["A"]` gives the check for A alone. Each contrast pairs
the two group statistics from the same chain and draw. A statistic must be finite, including for a singleton group.

`gap.Replicated.ByChain()` gives the replicated differences. Its summaries and probabilities use the weights in
`check.Simulations.Weights()`. The check skips zero-weight draws before reading a value. `AtLeastObserved` and
`AtMostObserved` each include ties. Use `AboveObserved` and `BelowObserved` to exclude them. With discrete outcomes,
subtracting one inclusive tail from one gives the opposite **strict** tail.

Repeat with a fit in place of the prior. The posterior check uses the observations twice, for fitting and for
checking. For calibration on held-out observations, see [LOO PIT](#check-calibration-with-loo). A saved file
omits the observed data. Rebuild the model with the verified responses and row keys before checking.

#### Keep only the statistics

For a large data set, decide which statistics to check before simulating. With the same `compiled`, `prior`
and `groups` as above, keep the absolute difference between the first and last rows and the two group means.
The contrast can wait until later.

```csharp
var reduced = compiled.CheckStatistics(prior, "y", 92,
    x => Math.Abs(x[0] - x[3]), groups, x => (x[0] + x[1]) / 2);
var gap = reduced.Grouped.Contrast("B", "A", (b, a) => b - a);
Console.WriteLine($"{reduced.Pooled.AtLeastObserved} {gap.AtMostObserved}");
```

```fsharp
let reduced =
    compiled.CheckStatistics(prior, "y", 92UL,
        (fun x -> abs (x[0] - x[3])), groups, (fun x -> (x[0] + x[1]) / 2.))
let gap = reduced.Grouped.Contrast("B", "A", fun b a -> b - a)
printfn "%g %g" reduced.Pooled.AtLeastObserved gap.AtMostObserved
```

Supply `statistic` for the whole response, `groups` and `byGroup` for the groups, or both. Choose functions that
depend only on their inputs. They run on the observations first, then on each replicated dataset in joint draw
order, skipping zero weights. The model still simulates the other outcomes in declaration order. The same source
and seed reproduce the statistics from `CheckPredictions`, including ties and the effects shared by new groups.

For an update, call `IdentifyObservations` on the batch before `Update` to set the keys for grouped checks. Call
`CheckStatistics` on that batch with draws that include its evidence. For a prediction-only outcome, use
`model.CheckSuppliedStatistics(source, target, measured, simulationKeys, seed, statistic, groups, byGroup)`.
The measurements and keys follow the [same rules as supplied simulations](#what-was-simulated).

`reduced.Check` keeps the observations, design, source draws and seed. Each requested statistic retains one
value per draw. For 5,000 batches and 8,000 draws, retaining the counts alone would cost 320 million bytes.
See the [memory comparison][predictive-memory]. When `HasSimulations` is false, asking for the responses,
intervals, PIT or a new statistic throws. Rerun `CheckPredictions` or use `PredictiveCheck.FromSimulations`
if you need the individual responses.

[predictive-memory]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/benchmarks/PredictiveMemory/README.md

#### What was simulated?

`CheckPredictions` uses `Simulate` with the original trial counts, offsets and fitted group structure. Inspect
`Trials`, `Offset`, `Target` and `Simulations.Source` on the check. Slicing by a label never adds a group effect.
A pooled statistic sees every cell of a joint response in row order. Grouping requires one scalar per row.
For counts reported in ranges, the limits alone do not specify how to report each new count. Apply the reporting
rule to the simulations before comparing them with those data.

A prediction-only `Outcome` has no observations. If you have measured responses for its rows, declare their
`ObservationTarget` with the outcome name and use the keys from the simulation design separately. For example,
a caller with a custom likelihood can supply simulations from a separate model with an explicit draw function.

```csharp
var simulations = simulator.Simulate(source, 94);
var supplied = PredictiveCheck.FromSimulations(target, measured, simulations, simulationKeys, groups);
```

```fsharp
let simulations = simulator.Simulate(source, 94UL)
let supplied = PredictiveCheck.FromSimulations(target, ReadOnlySpan measured, simulations, ReadOnlySpan simulationKeys, groups)
```

The caller verifies that the simulation design and measurement rule match the observations. `IsSupplied` records
this pairing. For [new groups](#predict-for-previously-unseen-groups), declare `OutcomeWithNewGroups` first.
`UsesNewGroups` records whether that outcome drew fresh effects. Rows for one new group share its effect within a
draw and receive separate observation noise. A seeded conditional mean still lacks that noise, so the check refuses it.

### Simulate a mediator and an outcome

If we increase A by one unit, how much does D change? A can affect D directly and through a mediator M. The
Mediation sample ([C#][mediation-csharp], [F#][mediation-fsharp]) fits two equations to synthetic data, with
independent, zero-mean Gaussian errors of known standard deviations 1 and 0.5.

```text
M = a + b A       + εM
D = c + d A + e M + εD
```

During fitting, the second equation uses the observed M in each row. Calling `Simulate` on that model would keep
those observations in the predictor for D. Registering M first does not pass its simulated value to D.
Instead, [read the coefficients together][mediation-scenario] with `GetDraw(chain, draw)`. For each draw, choose A,
compute M once and use that very value in D. To hold M fixed, substitute the caller's value for the first equation.

```csharp
var low = Scenario.Simulate(fit, 0, seed: 2);
var high = Scenario.Simulate(fit, 1, seed: 2);
var heldLow = Scenario.Simulate(fit, 0, seed: 2, fixedM: 1);
var heldHigh = Scenario.Simulate(fit, 1, seed: 2, fixedM: 1);
var total = Scenario.MeanD(high) - Scenario.MeanD(low);
var direct = Scenario.MeanD(heldHigh) - Scenario.MeanD(heldLow);
```

Each result keeps the original joint draw and its normalized weight. `MeanD` sums `Weight * D` over positive weights.
The two errors have separate random streams. Repeating the seed pairs the noise across scenarios, even for D when
we skip M. Use different seeds for independent noise. No scenario adds evidence or changes the fit.

- **Let M respond.** At fixed coefficients, increasing A by one changes M by b on average. The expected change in D is
  `d + e b`. In the sample the path through M more than offsets a negative direct effect.
- **Set M to 1 at both inputs.** The expected change is just `d`. With paired noise these differences hold in each
  draw. Average the differences with their weights, keeping each draw's b and e together.

At fixed A and coefficients, `Var(D) = e² σM² + σD²` and `Cov(M,D) = e σM²` when M responds. Drawing M again for D
would preserve the variance but lose the covariance. The [numerical checks][mediation-tests] cover both.

**When is the comparison causal?** Assume A precedes M and both precede D, with no unmeasured common causes of A and
either response or of M and D. The equations must describe how the responses are generated, and setting one variable
must leave the other mechanisms unchanged. Assume well-defined settings, no effects between units and data that
support the values compared. Otherwise the comparison depends on extrapolation or other unverified assumptions.

Observing M selects cases where M took that value and can inform the parameters through its likelihood. Setting M
replaces its equation and gives no such evidence. With these independent errors and known coefficients, the two can
give the same distribution of D at a given A and M. That agreement need not hold with a shared unobserved cause.

### Predict with an earlier fit

Adding `Deterministic`, `Outcome` or `OutcomeWithNewGroups` leaves the fitted density unchanged. Adding data with
`Observe` or a factor with `AddLogDensity` changes it. After such a change, `PredictExpectedResponse`,
`PredictExpectedResponseWithNewGroups` and `Simulate` reject the earlier in-memory `Posterior` with
`ArgumentException` for `source`. The same check rejects a newer fit on an older snapshot. `Keep` preserves this
check. To predict from the original fit, keep the compiled model that you fitted.

For example, with a standard normal prior on the mean and unit observation variance, observing 0 gives a posterior
mean of 0 and variance of 1/2. Observing 9 as well gives a posterior mean of 3 and variance of 1/3. Prediction alone
cannot make that change. Here we refit to include both observations.

```csharp
var experiment = new Model();
var mu = experiment.Parameter("mu", new Normal(0, 1));
var response = new Normal(mu, 1);
experiment.Observe("first", response, [0d]);
var original = experiment.Compile();
var earlier = original.Sample(new NutsOptions(12));
experiment.Observe("second", response, [9d]);
var firstOnly = original.PredictExpectedResponse(earlier);
var both = experiment.Sample(new NutsOptions(13));
var current = experiment.PredictExpectedResponse(both);
```

```fsharp
let experiment = Model()
let mu = experiment.Parameter("mu", Normal(0., 1.))
let response = Normal(mu, Expr.FromDouble 1.)
experiment.Observe("first", response, System.ReadOnlySpan<float>([| 0. |]))
let original = experiment.Compile()
let earlier = original.Sample(NutsOptions(12UL))
experiment.Observe("second", response, System.ReadOnlySpan<float>([| 9. |]))
let firstOnly = original.PredictExpectedResponse(earlier)
let both = experiment.Sample(NutsOptions(13UL))
let current = experiment.PredictExpectedResponse(both)
```

The same check applies to [updated draws](#update-a-posterior-with-new-evidence) and resampled draws whenever
`OriginalFit` identifies a live fit. Predict on the original snapshot with the new weights or selected rows. Use the
update graph for outcomes declared there. Even adding the same observation separately to the base model and the update
changes the base density. The library cannot tell whether the two batches agree.

For [Gaussian process queries](#integrate-out-a-gaussian-curve), keep the original `Model` with its fitted density.

Prior draws and updates that started from the prior have no fitted density to check. A
[saved file](#save-and-reload-draws) loses the density identity. After a reload the parameter and schema checks still
apply, including to later updates. Check the priors, formulas and training data yourself.

### Predict at new rows

Declare `Outcome` on the same model to add future responses without dummy observations.
This example uses the earlier logistic regression. Supply the actual number of new trials.

```csharp
var fitted = logistic.Sample(new NutsOptions(123));
var frame = new Axiotypic.Numerics.DataFrame();
frame.Add(Axiotypic.Numerics.Series.Create([2d], name: "x"));
var rows = design.Schema.Transform(frame);
logistic.Outcome("future", counts, rows, effects, trials: [20]);
var futureMeans = logistic.PredictExpectedResponse(fitted)["future"];
var simulatedCounts = logistic.Simulate(fitted, seed: 124)["future"];
```

The new outcome appears alongside the training responses. Earlier compiled snapshots remain unchanged.
Supply fresh offsets or log exposures if training used them, and the standard deviation for Gaussian regression. As in
`Observe`, `varying` takes group effects and `additionalPredictor` takes deviations of your own. `PredictMean` takes both
too, for the mean or probability of the same rows. For any other mean, use `Outcome(name, new Normal(mean, sd), count)`.
`Outcome` takes any other continuous distribution in the same way.

With a Beta(12, 12) posterior on a rate, the expected number in 20 trials has variance 4.
The simulated count has variance 8.8 because it also includes the conditional variance, averaging 4.8.

## Update a posterior with new evidence

Start from the Gaussian `fit` above. Suppose another observation arrives at x = 2 with a
known zero offset and the same observation standard deviation. Encode it with the training schema.

```csharp
var batch = new Axiotypic.Numerics.DataFrame();
batch.Add(Axiotypic.Numerics.Series.Create([2d], name: "x"));
var extraRows = design.Schema.Transform(batch);
var extra = new RegressionSpec(extraRows, Response.Gaussian([5d]), Link.Identity, Offset.Fixed([0d]));
var next = fit.BeginUpdate();
next.RetainAll();
next.Observe("extra", extra, next.FittedCoefficients("beta"), standardDeviation: 1);
var updated = next.Update();
var slope = updated["beta"].Summary(1);
var diagnostics = updated.UpdateDiagnostics;
if (diagnostics.RefitRecommended)
    Console.WriteLine($"Refit with all observations. Pareto k = {diagnostics.WeightCheck.ParetoK:F2}");
```

Supply only the new evidence. Each call to `next.Update()` starts from `fit`.
Use `updated.BeginUpdate()` for the following batch. The original draws and estimates remain
unchanged. You can also start with `SamplePrior` for importance sampling from the prior.

- `Fitted(name)` reads a scalar or vector on its declared scale. `Retain(name)` also keeps it in
  the result, including any dimension and coefficient labels. `RetainAll()` carries all variables forward.
  `FittedCoefficients` checks the design schema when used in a regression. Only expressions from
  the new graph can be combined. Declare a fresh name for each new variable.
- `Observe` takes the same distributions as `Model.Observe`, including count ranges, category totals and several
  measurements per row. Use `AddLogLikelihood` for a custom scalar increment. New parameters and deterministic
  expressions appear in the result automatically. Keep at least one variable.
- `UpdatedPosterior` supports `Keep`, summaries, joint events, prediction and further updates. For prediction on the
  original graph, retain all its parameters. `OriginalFit` holds the original NUTS fit when available, and `Sampler` its
  settings and transitions. Pointwise LOO and WAIC still require the original NUTS fit.

### Predict before and after an update

On an `UpdateModel`, `PredictExpectedResponse` and `Simulate` use the rows and weights you supply. They never apply
evidence themselves. After each `Observe` or `AddLogLikelihood`, even a zero increment, call `Update()` on that
batch. It applies all the batch's evidence once, starting from the draws you passed to `BeginUpdate`.

A prediction throws `ArgumentException` for `source` if you pass the parent draws, a result from another batch or a
result from before you added evidence. It does so even if two batches have identical data or give the same weights. To
predict before applying the evidence, declare an `Outcome` in a separate batch. Here `fit` holds draws of a mean named
`mu`.

```csharp
var scenario = fit.BeginUpdate();
scenario.Outcome("future", new Normal(scenario.Fitted("mu"), 1), 1);
var before = scenario.PredictExpectedResponse(fit);

var batch = fit.BeginUpdate();
var law = new Normal(batch.Retain("mu"), 1);
batch.Observe("reading", law, [1d]);
batch.Outcome("future", law, 1);
var updated = batch.Update();
var after = batch.PredictExpectedResponse(updated);
```

```fsharp
let scenario = fit.BeginUpdate()
scenario.Outcome("future", Normal(scenario.Fitted("mu"), Expr.FromDouble 1.), 1)
let before = scenario.PredictExpectedResponse(fit)

let batch = fit.BeginUpdate()
let law = Normal(batch.Retain("mu"), Expr.FromDouble 1.)
batch.Observe("reading", law, [| 1. |])
batch.Outcome("future", law, 1)
let updated = batch.Update()
let after = batch.PredictExpectedResponse(updated)
```

You can use any run of the unchanged batch. Adding an `Outcome` or a `Deterministic` calculation leaves those draws
usable if you kept the inputs it needs. A batch without evidence can use any compatible draws. If it declares a
new parameter, call `Update()` to draw that parameter first.

`Keep`, `Reweight`, `Resample`, `ResampleAndMove` and later updates preserve the history of applied batches in memory.
For example, after updating A and then B, both batches can predict from B's result. Adding evidence to A invalidates
that result for A alone. A later `Reweight` can even cancel A's contribution. The check establishes that A ran,
and you remain responsible for what the new weights represent.

### Add a new group

For a fitted population mean and scale, draw a new group effect conditionally on each paired
population draw. Reweight the population parameters and the new effect together.

```csharp
var population = new Model();
var center = population.Parameter("center", new Normal(0, 2));
var spread = population.Parameter("spread", new HalfNormal(1));
population.Observe("previous", new Normal(center, spread), [0.1, -0.4, 0.8, 0.2]);
var original = population.Sample(new NutsOptions(91));

var group = original.BeginUpdate();
var effect = group.Parameter("effect", new Normal(group.Retain("center"), group.Retain("spread")));
group.Observe("visits", new Normal(effect, 1), [0.6, 0.8]);
group.Outcome("nextVisit", new Normal(effect, 1), count: 1);
var expanded = group.Update(drawsEach: 8, seed: 129);

var expected = group.PredictExpectedResponse(expanded)["nextVisit"].Summary();
var future = group.Simulate(expanded, seed: 130)["nextVisit"].Summary();
```

Each new parameter is drawn from its conditional prior in declaration order.
The proposal density cancels the new prior in the importance ratio. Each parent gets `drawsEach` consecutive proposals
within its chain. Without new parameters each parent appears once. The update stream uses the seed (the original seed
by default), cumulative update number and chain. More proposals improve coverage of new parameters only. They cannot
recover regions of the original posterior absent from the source draws.

Use the graph that declared the outcome. `group.PredictExpectedResponse` evaluates the batch's named calculations
and conditional means. `group.Simulate` draws fresh observations for both `visits` and `nextVisit`, including observation
noise. Both preserve joint row order and weights. `Simulate` leaves NaN in rows with zero normalized weight, including
weights that underflowed. `PredictExpectedResponse` still evaluates rows with finite log weights. Both keep the raw
log weights, so a later update can restore mass to these rows. `Outcome` adds no evidence and can also be called after
the update. Retain each fitted input needed in a prediction. A parent used only to generate a new effect can be omitted
when the effect alone determines the outcome. Use `population.Simulate` for the original model.

For regression, supply the training specification, new rows, matching coefficients and any required offset, trial counts
or Gaussian scale. Pass `additionalPredictor: effect` to `group.Observe` and `group.Outcome` for a common group effect,
or supply one deviation per row. Group effects enter before the inverse link. Binomial predictions give expected success
counts for the new trial counts. Poisson predictions include the new exposure.

### Resample and move

Inspect `expanded.UpdateDiagnostics` first. If the new effect has poor coverage, the same batch can resample and run
conditional MCMC. This call makes 10 recorded sweeps for every selected particle, and tunes its own step size first. A
trajectory has at most 8 doublings unless you pass `maxDepth`.

```csharp
var moved = group.ResampleAndMove(expanded, moves: 10, seed: 131);
var selection = moved.ResamplingDiagnostics;
var transitions = moved.MoveDiagnostics!;
var tuning = transitions.Tuning!;
Console.WriteLine($"Step {transitions.StepSize}, acceptance {transitions.MeanAcceptance}. {tuning.Warning}");
foreach (var scale in tuning.Scales)
{
    Console.WriteLine($"{scale.Parameter}[{scale.Element}]: {scale.Value}");
}

var afterMoves = group.Simulate(moved, seed: 132)["nextVisit"].Summary();
var followingBatch = moved.BeginUpdate();
```

```fsharp
let moved = group.ResampleAndMove(expanded, moves = 10, seed = 131UL)
let tuning = nonNull (nonNull moved.MoveDiagnostics).Tuning

for scale in tuning.Scales do
    printfn "%s[%d]: %g" scale.Parameter scale.Element scale.Value
```

To fix the step size, pass it: `group.ResampleAndMove(expanded, moves: 10, stepSize: 0.1)`. Every new
parameter then moves on the same scale, and `Tuning` is null.

For selection alone call `expanded.Resample(seed: 131)`. This also works after `Reweight`, `ReweightLogRatios` or a
batch without new parameters. Both paths use a [systematic resample](https://arxiv.org/abs/cs/0507025) of the **raw**
cumulative weights. `Resample` makes one for all chains, and `ResampleAndMove` makes one for each chain. Each output
row starts from a complete joint draw. `Ancestors` gives the pre-move indices in the weighted sample, flattened in
chain-major order. The result has the original number of draws per chain, even after proposal expansion. All particles
have equal mass. The next update begins with log weights of zero and increments the existing update number.

The [resample-and-move algorithm](https://doi.org/10.1093/biomet/89.3.539) targets a discrete
fitted row together with continuous new parameters. Use the batch that produced the weighted
draws, keep every new parameter and leave its priors and evidence unchanged.

Before selecting rows for moves, the batch checks the conditional density and gradient at each finite-weight proposal.
A finite likelihood can hide overflow in an intermediate calculation. Such proposals receive zero selection mass for
moves alone. Check `MoveDiagnostics.RejectedStarts` and `RejectedMass` (the fraction of raw mass removed, averaged over
the chains). If mass was lost, the target has been restricted numerically. Stabilize the expression, for example with
`Functions.Logistic`, and rerun the update. When no valid start remains the exception identifies the first rejected
chain and draw. Ordinary `Resample` and the original weighted draws are unchanged.

Each sweep

1. holds the fitted row fixed and runs one NUTS transition on the new parameters,
   including their priors, transformation Jacobians and new evidence, then
2. proposes a fitted row from the source's raw mass. This proposal cancels the source mass
   in the Metropolis ratio. The conditional priors and new likelihood still enter the ratio.

The final fitted row and new parameters determine all retained values and derived outputs.
No original observations or gradients are needed. The fitted row can only come from the
source. When those draws miss a population region, refit jointly with all the data.

- `Sampler` retains the original sampler diagnostics. `UpdateDiagnostics` keeps the
  pre-resampling weight check, including any refit warning.
- `ResamplingDiagnostics` reports how many distinct proposals survived. `MoveDiagnostics`
  reports the distinct final fitted rows, acceptance for each kernel, divergences and depth
  limits. Copies of the same row count once, even across successive resampling steps.
  Move diagnostics are null after selection alone. `MoveCount` accumulates sweeps per particle.
- Check divergences and compare results across seeds and sweep counts. A high parent acceptance rate can include
  rediscovering the same row. Resampling alone can duplicate a single row many times.
- Storage order does not define a Markov chain, so chain ESS and Monte Carlo standard error are NaN
  for these rows, their predictions and later reweightings. The weight ESS measures concentration
  of mass only. R-hat is also NaN, unless the [chains are separate](#compare-chains-after-moves).

**How the call tunes itself.** Unless you pass `stepSize`, eight separate runs choose one step size, and one scale for
each element of each new parameter. The recorded sweeps start again from the selected rows, and no draw of a tuning run
is in the result. The settings never change during the recorded sweeps, because settings that follow the draws they move
could bias them.

- Each run starts from one of the selected draws, spaced evenly over the chains, and keeps its fitted row. The step
  size follows the [warm-up](#adapt-the-step-size-during-warm-up), with a target acceptance of 0.8.
- The scales start from the spread of the new parameters in `expanded`. Each run takes 100 transitions. Two windows, 16
  to 35 and 36 to 75, replace the scales with the standard deviation inside the runs.
- A scale is on the unconstrained scale: the logarithm of a positive value, or the log odds of a value between 0 and 1.
  The step size is a multiple of it.
- One scale for each element cannot follow a strong correlation. The step size then shrinks. Raise `maxDepth` if
  `MaximumDepthHits` is high.
- Tuning takes 800 transitions, whatever the number of draws, and less than twice that if some runs stay in place. A
  sweep takes one for each draw. In an example with 4,000 draws and one new effect, tuning added 7 to 24 ms. With 1,000
  draws and 50 new effects it added about 50 ms. Neither was longer than three recorded sweeps, so tuning matters only
  for a call with few draws and few sweeps.

**When tuning fails.** The call still returns. `Tuning.Succeeded` is false, `Tuning.Warning` says so in a sentence, and
the next update keeps the failed weight check. There are two causes:

- More than a fifth of the runs stayed in place, in any element of a new parameter, during their last 25 transitions.
  The recorded sweeps then use the settings of the other runs, if there are any.
- The recorded sweeps left more than a quarter of the draws of any chain where they started. The selected draws can lie
  far out in a steep tail, where the density needs much smaller steps than near the posterior. The summaries are then
  wrong. One such chain is enough, because every chain has equal mass.

Refit the model with the new parameters and all the data. More sweeps rarely help. In one example, a new group had no
events in 10,000 units of exposure. After 50 sweeps, 3,999 of 4,000 draws had not moved, and the mean of its log rate was
-4.7 instead of -7.9.

A smaller share in place gives no warning, and the mean can still be wrong. In a trial with one chain, 13% of the draws
stayed in place and the mean was off by one standard deviation. With several chains, also check
[R-hat](#compare-chains-after-moves).

Tuning can also succeed when the sweeps are too few. If `ResamplingDiagnostics.DistinctAncestors` is low, run the call
again with more sweeps and compare the results. `Tuning.DistinctStarts` counts the different draws that the runs started
from.

#### Compare chains after moves

R-hat compares chains, so it means something only if the chains share no draws. With one selection for all chains, a
heavy draw can fill several of them. They then agree because they hold copies, even if the moves did nothing. A swap of
the fitted row would also mix the chains, and hide that the original chains disagreed.

`ResampleAndMove` therefore gives each chain its own selection. A chain selects from its own weighted draws, and takes
fitted rows only from its own source draws. `HasSeparateChains` is then true, and `Summary` gives R-hat. This does not
depend on whether you pass `stepSize`. If a chain has no valid draw to start from, the call throws an
`InvalidOperationException` that names the chain.

R-hat is still NaN in these cases, and `RHatUnavailableReason` says which one applies:

- The draws have one chain, as prior draws do.
- The draws, or their source, went through `Resample`. That method selects across all chains.
- A chain has fewer than four draws.

```csharp
Console.WriteLine(moved.RHatUnavailableReason ?? $"R-hat {moved["effect"].Summary().RankNormalizedRHat}");
```

```fsharp
match moved.RHatUnavailableReason with
| null -> printfn "R-hat %f" (moved["effect"].Summary().RankNormalizedRHat)
| reason -> printfn "%s" reason
```

Read R-hat with care:

- **Check every parameter, also the fitted ones.** A new parameter can look settled while a fitted one does not.
- **It cannot show a fault that all chains share.** If every chain of the original fit missed a region, so do the moved
  draws, and R-hat can be near 1.
- **Every chain has equal mass,** as in an ordinary fit. A chain that is stuck in a poor place keeps its full share of the
  draws, even if the new evidence speaks against it. A high R-hat warns of this.
- **It does not replace the other checks.** Look at the divergences and at `DistinctParents` too.
- **A high value can come from too few sweeps.** Run the call again with more, and compare.
- **The draws of a chain are not in time order,** so ESS stays NaN.

### Supply log importance ratios directly

```csharp
var alternative = fit.Reweight(draw =>
{
    var error = 5 - (draw["beta", 0] + 2 * draw["beta", 1]);
    return -0.5 * error * error;
});
```

This gives the same normalized weights as the extra Gaussian observation above, up to rounding. A constant shared by all
log ratios cancels.

If you already have the **incremental log ratios**, call `fit.ReweightLogRatios(logRatios)`. Supply a read-only tensor
in `[chain, draw]` order. Strided views work too.

Negative infinity permanently excludes a draw. Later batches skip its callback, tensor entry
and graph. Retained values keep their original indices. New parameters, outputs and predictions for these skipped rows
contain NaN with weight zero. Weighted summaries and event predicates skip zero-weight rows. An all-zero update or a NaN
or positive infinity on a live draw raises an exception.

`RawLogWeights()` exposes the accumulated unsmoothed log ratios as a read-only tensor. Subsequent
updates add their contribution to these values even when a normalized weight underflowed to zero.
`Weights()` and `CopyWeightsTo` export normalized weights for estimation across all chains. By default
[Pareto smoothing](https://jmlr.org/papers/v25/19-556.html) stabilizes the largest ratios when the tail can be fitted.
As in [leave-one-out scoring](#compare-predictive-accuracy), the fit rounds the tail length down. With fewer than
25 distinct sources, the tail cannot supply the five ratios needed for smoothing.
Use `smooth: false` for ordinary self-normalized importance sampling. The tail diagnostic is still computed.

Inspect `UpdateDiagnostics.WeightCheck` after each batch. `OriginalDraws` counts the original draws per chain, even
after several expansions. For each original draw we average its descendants' accumulated importance ratios, fit the
Pareto tail across those averages and use the number of distinct fitted sources for the threshold. After resampling,
we restore each source's multiplicity before splitting its mass among descendants in proportion to their raw ratios.
Copying an unrelated proposal cannot improve the diagnostic. `MaximumWeight` is the largest total mass on one fitted
source. Weight ESS is the inverse sum of the squared source masses, before accounting for serial dependence.

A later batch retains the source identities through selection, moves and `Keep`. If a weight check fails and nothing
repairs the draws, `EarlierWeightFailure` keeps `RefitRecommended` true in later batches. Selection alone repairs
nothing, because equal weights on replicated rows cannot restore lost support. Moves repair nothing if they leave more
than a quarter of the draws of a chain in place. With your own `stepSize` that share is an estimate from the mean
acceptance over all chains, so check `Divergences` and `MeanAcceptance` too.

Constant ratios need no smoothing. When a nonconstant sample has the same maximum through the nominal tail and its
cutoff (at least five tail observations), `HasTiedMaximum` is true. There are no excesses to fit. The check passes with
`ParetoK` set to NaN. An unresolved or undersized tail uses the original ratios and recommends a refit. Poor overlap
calls for a joint refit with all observations. No automatic resampling or MCMC moves are performed.

Weighted summaries use the normalized mean, population standard deviation and inverse empirical CDF. With just one
positive weight the standard deviation and Monte Carlo standard error are NaN. The ESS of each mean also accounts for
serial correlation. R-hat is unavailable (NaN). Predictions and simulations preserve the updated weights and row order.
Array exports of the draws alone omit those weights, so export the matching weights for external calculations.

## Save and reload draws

Save draws to a stream and load them later in C# or F#. The type argument says which kind of draws to expect.

```csharp
using (var file = File.Create("schools.axiotypic"))
{
    fit.Save(file);
}

using var saved = File.OpenRead("schools.axiotypic");
var loaded = ParameterDraws.Load<Posterior>(saved);
```

To replace a file, save to a new one and then move it over the old one. `File.Create` empties an old file before `Save`
can [report an error][saved-errors].

Use `UpdatedPosterior`, `ResampledPosterior`, `PriorDraws` or `ImportedPosterior` for the other kinds, or
`ParameterDraws` for any of them. With the same seed, a reloaded posterior gives the same summaries, updates and
simulated outcomes as the original, bit for bit. This holds for the same version of the library on the same platform.
The library writes version 2 of the posterior format and reads versions 1 and 2. Package version 0.23.0 reads only
version 1. Newer releases can read files from every earlier stable release.

**Predict without the model.** Start from the fitted values. The file holds the design schema and the group keys, so new
rows get the same columns and each school keeps its own effect:

```csharp
var design = loaded["beta"].Schema!.Transform(newRows);
var slope = loaded["school.slope.effect"];
var varying = slope.EffectSchema!.Transform(newRows);
var schools = ((GroupIndex<string>)slope.Dimension!.Groups!).Map(["B", "C", "B"]);

var next = loaded.BeginUpdate();
var eta = Functions.Dot(design, next.FittedCoefficients("beta"))
    + Functions.ByRow(schools, next.Fitted("school.intercept.effect"))
    + Functions.ByRow(schools, next.Fitted("school.slope.effect")) * Functions.DesignColumn(varying, slope.EffectColumn!);
next.Deterministic("eta", eta);
var predictions = next.PredictExpectedResponse(loaded);
```

`EffectSchema` is the design of the varying block, and `EffectColumn` is the column that the effect multiplies. They
give new rows the training center and scale even if a predictor is only in the varying block.
`Map` accepts the keys in any order. It throws for a missing key and for a key that the fit did not have.

**Predict with the model.** Declare the model again in the same way, and use it with the reloaded draws. This is the
only way to use `PredictGaussianProcess`, because that needs the training data:

```csharp
var model = new Model();
model.ObserveGaussianProcess("y", x, y, model.Parameter("length", new HalfNormal(1)),
    model.Parameter("variance", new HalfNormal(1)), model.Parameter("noise", new HalfNormal(0.5)));
var curve = model.PredictGaussianProcess("y", loaded, [0.25, 3], seed: 5);
```

If you call `Keep` before you save, keep every parameter, every group effect such as `school.slope.effect`, every
latent curve and the coefficients of every approximate curve, such as `trend.coefficients`. Draws in memory need only
the parameters. After a reload the model also needs the others, to check that it matches the file.

`PredictExpectedResponse`, `Simulate`, `PredictExpectedResponseWithNewGroups` and `PredictGaussianProcess` compare
the model with the file. A mismatch in any of the following causes an `ArgumentException`.

- the order, names, lengths, transforms, bounds or dimensions of the parameters
- the columns, centers or scales of a design, including the design of a varying block
- the keys of a group, or their order
- the element names of a parameter, or their order, if both the model and the file have names
- the interval or the number of functions of an approximate curve
- the values of a latent curve or the coefficients of an approximate one, which the model calculates again for every
  draw except those permanently excluded by a log weight of minus infinity

These methods do not compare the element names of a calculation, because the model calculates its values again. If a
calculation has the same elements as a parameter, use one named dimension for both. Another order then gives an error.

If the file holds updated draws, a model that lacks the last parameters gives no error. The file does not say which
parameters the update added.

`PredictGaussianProcess` also calculates the log density again for every draw of the original run. Another value
means that the priors, the likelihood or the training data are not the same. This check needs draws from `Sample` or
`Update`. It is not possible for prior or resampled draws. The log density is one total for the whole model. If two
processes share all their parameters, the check cannot show that their names were swapped.

Both calculations allow for rounding on another processor. The allowance is one part in a million, and more if the
covariance of a process is nearly singular. A small change to such a model can pass the check. So can a small change to
a process in a model with thousands of other rows, because the allowance follows the total log density.
These methods throw `ArithmeticException` if rounding makes the covariance impossible to factor, or if it can explain a
difference that is too large to accept. The second error does not show whether the model is the same. Fit such a model
again with a larger `jitter`.

**Check the training data yourself.** The log density can be the same for other data. It does not change if you add 100
to every training input, because the kernel uses only the distances between inputs. With a mean of zero it also does not
change if you reverse the sign of every response. Both changes pass the check and give wrong predictions.

The other methods do not compare priors, data or formulas, except those of the curves above. Any other changed formula
gives other predictions without an error. Keep the code that declares the model with the file.

**What a file does not hold:**

- **The model and its data.** `Model.LogLikelihood` throws an exception that starts with `TrainingDataRequired`. To use
  LOO or WAIC after a reload, [save the log likelihoods](#save-log-likelihoods-for-loo-and-waic).
- **The original draws of an update.** `OriginalFit` is null after a reload. `Sampler` still gives the settings and
  transitions of the original run.
- **The identities of applied batches.** After loading or importing draws,
  [begin a new batch](#predict-before-and-after-an-update) to predict from them. Add only new evidence. The same
  checks apply to updates made after loading.
- **An open update.** `ResampleAndMove` needs the direct result of the `UpdateModel` that made the draws. Finish that
  step before you save, or repeat the update from its original input draws.

**Privacy.** `TrainingData` says whether a file holds values computed from the training rows. `None` does not mean
anonymous, because group keys and element names can be names of people. The `Values` of a curve count, under any name.
The coefficients of an approximate curve do not, but an interval that you chose from the data shows roughly its range.
The library cannot check your own calculations or a curve from `At`. If one has a value for each training row, leave it
out with `Keep` before you save. `PriorDraws` has no `Keep`, so leave the calculation out of the model that you use for
`SamplePrior`.

`Keep` does not remove the group keys or the element names of a parameter. The file lists every parameter of the model
with its dimension, even one that you did not keep. If the names must stay private, use codes in the model.

### Open saved draws in ArviZ

A Python script opens a saved file in [ArviZ](https://python.arviz.org/), to plot and check the draws. It needs
[uv](https://docs.astral.sh/uv/) and a copy of this repository. Run it from `bayesian/arviz-export`:

```shell
uv run --locked saved_draws.py schools.axiotypic --netcdf schools.nc
```

The tree has the group keys, column names and element names as labels. If you
[save log likelihoods](#save-log-likelihoods-for-loo-and-waic), the script includes them for `az.loo` and `az.compare`.
They can reveal the responses. Use `--no-log-likelihood` to leave them out. The
[guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/arviz-export/README.md) shows how to supply
predictions and observed values in Python for a posterior predictive check and explains differences from .NET.

The script refuses weighted draws, because ArviZ would ignore the weights. Call `Resample()` first and save the result.
The script does not read draws that began with an import from NetMC, even after `Resample()`.

### Save log likelihoods for LOO and WAIC

[LOO and WAIC](#compare-predictive-accuracy) need the log likelihood of each observation, which needs the training data.
Add the values to the draws before you save them:

```csharp
var scored = fit.WithLogLikelihoods(model.LogLikelihood(fit, "y"));
using (var file = File.Create("scored.axiotypic"))
{
    scored.Save(file);
}

using var saved = File.OpenRead("scored.axiotypic");
var score = ParameterDraws.Load<Posterior>(saved).LogLikelihood("y").Loo();
```

The scores are the same as before the save. Add one log likelihood for each response that you need. `ByGroup` also works
after a reload. The draws need no other change, so you can leave variables out with `Keep` first. `Keep` leaves the log
likelihoods out too, so call it before `WithLogLikelihoods`. Updates also leave them out.

**The file does not hold the responses, but it can reveal them.** A reader who knows the model can often work out each
response from its log likelihoods and the parameters. `TrainingData` is therefore `Derived`. If you call `ByGroup` first,
the file holds one total for each group, and the group keys.

**A reloaded score cannot be compared.** `ModelComparison.Compare` and `ModelRanking.Create` check that the models have
the same responses. The file does not hold them, so both throw an exception that starts with `TrainingDataRequired`.
Compare the models before you save. If you know that both files have the same rows in the same order, `Pointwise` gives
the values to compare yourself.

`Save` and `Load` take optional `SavedFileLimits`. Saving copies the draws, so it needs about twice their memory. A
damaged or unknown file throws `FormatException` with a word for the reason. The [file layout][saved-fields] describes
every field.

### Import a fit from NetMC

To convert a program, see the
[guide to moving from NetMC](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Move-from-NetMC.md).
[NetMC](https://github.com/frankbuckley/netmc) saves draws as JSON. `ParameterDraws.Load` rejects such a file, so import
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
[`ResampleAndMove`](#resample-and-move) here, each chain selects from its own draws. The file says less about it:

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

## Run logistic regression from an analysis plan

An [analysis plan](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Modeling/README.md#use-one-plan-in-several-studies)
says what to estimate before anyone sees the data. `BayesianLogit.Plan` adds a logistic regression with a prior to a
plan. `BayesianLogit.Run` samples the posterior of one study with those settings. This uses the `plan`, `data` and
`request` from that section.

```csharp
plan = plan.WithMethod(BayesianLogit.Plan("nuts", CoefficientPrior.IndependentNormal(0, 1),
    new NutsRecipe { Chains = 4, Warmup = 1000, Draws = 2000 }, 0.95, "B-A-at-12"));

var bound = plan.Bind(data, request);
var result = BayesianLogit.Run(bound, "nuts");
var run = bound.StartRun();
run.Record(result.Outcome);
var record = run.Finish();

if (result.Check is { Passed: true })
{
    var effect = record.Effect("nuts", "B-A-at-12");
    Console.WriteLine($"{effect.Estimate} from {effect.Lower} to {effect.Upper}");
}
else
{
    Console.WriteLine(result.Check?.ToString() ?? result.Outcome.Reason);
}
```

```fsharp
let plan =
    plan.WithMethod(
        BayesianLogit.Plan(
            "nuts",
            CoefficientPrior.IndependentNormal(0.0, 1.0),
            NutsRecipe(Chains = 4, Warmup = 1000, Draws = 2000),
            0.95,
            "B-A-at-12"
        )
    )

let bound = plan.Bind(data, request)
let result = BayesianLogit.Run(bound, "nuts")
let run = bound.StartRun()
run.Record result.Outcome
let record = run.Finish()

match Option.ofObj result.Check with
| Some check when check.Passed ->
    let effect = record.Effect("nuts", "B-A-at-12")
    printfn $"{effect.Estimate} from {effect.Lower} to {effect.Upper}"
| Some check -> printfn $"{check}"
| None -> printfn $"{result.Outcome.Reason}"
```

Each estimate is the posterior mean of a log odds ratio. Its interval leaves out the same probability at each end. The
estimates of that example are 0.90, from -0.60 to 2.47. The [exact values][replication-reference] are 0.92, from -0.60
to 2.49. The difference is simulation error.

**A successful method can have draws that you should not use.** If the draws fail
[their check](#check-convergence-and-sampling-precision), the outcome is still `Succeeded` and has the estimates. Its
detail `samplingCheck` is then `failed`, and `samplingProblems` says what was wrong. Look at `Check`, or at that detail
in a saved record, before you use an estimate. The plan holds the limits of the check, which `NutsRecipe.Checks` sets, so
that nobody can choose them after seeing the draws.

**One prior serves every coefficient, and this includes the intercept.** That is rarely what you know. The intercept is
the log odds at the center of each number and the reference of each category. A slope is a change for each unit of its
input, so the same prior says something else about a slope for each month than about one for each year. Choose units and
centers that make one prior reasonable. The details `impliedPriorMean` and `impliedPriorStandardDeviation` say what the
prior of the coefficients means for the estimate. With a standard deviation of 1 for each coefficient, it is √5, or
about 2.2, in this example. To give each column its own prior, build a model with `CoefficientsByColumn`.

**The prior fills in what the study does not say.** A study with no rows in group C can still compare A with B, and
`BayesianLogit` runs where `WaldLogit` refuses the design. The coefficients of C then come from the prior alone. Do not
report them as results of the study.

| `Outcome.Status` | Cause | `Sampling` | `Posterior` and `Check` |
| --- | --- | --- | --- |
| `Succeeded` | The sampler finished. The draws can still fail their check. | The record of the starts and the warm-up | The draws and their check |
| `Failed` | There are no draws, or they are too large to summarize. `Outcome.Reason` says why. | The record, or null if the plan asks for too many draws | Null, unless the draws are too large |
| `Blocked` | The check of the plan blocked the method, for example because an earlier study used the same seed. The sampler never starts. | Null | Null |
| `Canceled` | The caller canceled the token. | Null | Null |

The posterior has the variable `coefficients`, and the variable `estimands` with one element for each estimand of the
method. A saved run holds neither the draws nor the starts. [Save them](#save-and-reload-draws) as files of their own.

Each effect has these details. A number that cannot be calculated is text that says why.

| Detail | Meaning |
| --- | --- |
| `probabilityPositive` | The share of the draws above zero |
| `posteriorStandardDeviation` | How uncertain the quantity is, given the data and the prior |
| `estimateSimulationError`, `lowerSimulationError`, `upperSimulationError`, `probabilitySimulationError` | The Monte Carlo standard error of each reported number. More draws make it smaller. |
| `rHat`, `bulkEss`, `tailEss` | The measures of convergence of the draws of this quantity |
| `impliedPriorMean`, `impliedPriorStandardDeviation` | What the prior says about the quantity before any data |

### Repeat the draws of a plan

The plan and the seed of the request decide the draws. The number of workers does not, so it is a parameter of `Run` and
the plan leaves it out. The draws are the same if `RunRecord.Environment` is the same.

Another processor can round the last digit in another way, and each draw depends on the one before. A chain can then
take another path, and the rest of its draws are new. We fitted the two studies in the [design][replication-design] on
one computer, and let .NET use vectors of 512, 256 and 128 bits and none. Of five fits with different seeds, four hardly
changed. Their means moved by less than 1e-7 and their limits by less than 1e-4. In the fifth, the mean moved by up to
0.010 and the lower limit by up to 0.040. That is what another seed would do.

When you [replay a
run](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Modeling/README.md#replay-a-run) on
another computer, compare each change with the simulation error of that number. Two sets of draws seldom differ by more
than five times that error. The largest of the errors of the estimate and its two limits, times five, is therefore a
reasonable tolerance. It cannot find a fault that is smaller than that. In the same environment the draws must be equal.

### Settings in the plan

The kind of the method is `BayesianLogit.Kind`, and its version is 1. The plan has every setting, also those that you
leave at their defaults. `Run` throws `NotSupportedException` if one is missing or not valid, or if the plan has a
version or a setting that this library does not know.

| Setting | Value |
| --- | --- |
| `level` | The level of each interval, between 0 and 1 |
| `priorMean`, `priorStandardDeviation` | The normal prior of each coefficient |
| `chains`, `warmup`, `draws` | The number of chains, and of transitions in each |
| `start` | How a chain starts. It is always `uniform-minus2-plus2-v1`, which draws each start at random. |
| `adaptMass`, `targetAcceptance`, `maxDepth`, `maxEnergyIncrease` | The settings of [NUTS](#adapt-the-diagonal-mass-and-run-independent-chains) with these names |
| `initialStepSize` | The first step size, left out if the sampler looks for one |
| `maxRHat`, `minEssPerChain`, `minEbfmi`, `maxDivergencesPerChain`, `maxDepthHitsPerChain` | The limits of the check, as in `SamplingCheckOptions` |

[replication-design]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/statistical-replication.md#2-the-worked-study
[replication-reference]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Bayesian.Tests/ReferenceValues/README.md#grouped-binomial-replication

## Compare models by their evidence

How probable is each model after seeing the data? Start with prior model probabilities. Within each model,
integrate the likelihood of the **whole dataset** over its proper joint prior. For a question about accuracy
on held-out observations, use [predictive scores](#compare-predictive-accuracy).

Suppose a measurement of 10 cm has a standard deviation of 3 cm. Two models give the true length different
normal priors. Use the same observation key, units, transformation and conditioning rule in both models.

```csharp
static ModelEvidence Measure(double mean, double deviation, ulong seed)
{
    var model = new Model();
    var length = model.Parameter("length", new Normal(mean, deviation));
    model.Observe("y", new Normal(length, 3), [10.0]);
    model.IdentifyObservations(new("y", ["reading"], "cm", "baseline"));
    return model.Compile().EstimateEvidence(65536, seed, "identity");
}

var first = Measure(8, 1, 82201);
var second = Measure(10, 4, 82202);
double? probability = first.ProbabilityAgainst(second, priorProbability: 0.5);
```

```fsharp
let measure (mean: float) (deviation: float) seed =
    let model = Model()
    let length = model.Parameter("length", Normal(mean, deviation))
    model.Observe("y", Normal(length, 3.), [| 10. |])
    model.IdentifyObservations(ObservationTarget("y", ReadOnlySpan [| "reading" |], "cm", "baseline"))
    model.Compile().EstimateEvidence(65536, seed, "identity")

let first = measure 8. 1. 82201UL
let second = measure 10. 4. 82202UL
let probability = first.ProbabilityAgainst(second, 0.5)
```

The predictive variances are 10 and 25. At equal prior odds the exact probability for the first model is
0.5641803271417954. The programs estimate it using independent prior samples. Inspect `LogEvidence` and
`LogEvidenceStandardError` on each result. They use natural logarithms. For a small likelihood a log estimate
can remain finite even when the likelihood rounds to zero.

### Add a batch without counting earlier observations twice

Declare each batch with its own `Observe` call and identify its rows with keys unique across all batches.
The first entry in `Batches` integrates over the prior. Each later `LogIncrement` conditions on all earlier
batches in declaration order. These increments sum to `LogEvidence`. The calculation sums the log likelihoods
within each draw before combining draws with their normalized log weights. This keeps shared parameters fixed
across observations. With a single Beta(2, 3) rate, the ordered outcomes 1, 0, 1 have probability
`(1/5) × (3/7) = 3/35`. Averaging each trial separately would give 0.096.

The same prior draws contribute to successive estimates. Each `LogIncrementStandardError` accounts for this pairing.
Use the reported error for the full log evidence instead of adding the errors of the increments. These are first-order
Monte Carlo errors.

Inspect each batch's `Weights` for the effective sample size, maximum weight and Pareto tail diagnostic. If any batch
in either model fails the tail check or falls below the requested effective count (100 by default), the probability is
unavailable. The effective count is the reciprocal of the sum of squared normalized weights. For independent prior
draws, a count of at least 100 puts the estimated standard error of the cumulative log evidence at or below 0.1.
Choose `minimumEffectiveSampleSize` for the precision you need.

A narrow likelihood can concentrate almost all weight on one draw. Even a large effective count cannot reveal a
region missed by all draws. Repeat with independent seeds and check the sensitivity to the priors.

Compare the same named batches in the same order, including the data, trial counts, keys, scale, horizon and
conditioning history. The built-in observation laws distinguish densities from probability masses. The
transformation label records what the caller did. It applies no change of variables. To recover the original
log density after whitening with a Cholesky factor, subtract the sum of the logs of its diagonal entries.
Do that separately when reporting densities in the original units.

Use sampleable built-in priors and normalized built-in observation laws with finite log likelihoods on the
draws. The estimator rejects free parameters, custom factors, custom distributions and supplied log likelihoods.
It cannot compare diffuse initializations or use a posterior fitted to the same data as a prior.

## Compare predictive accuracy

Use the fitted Gaussian model above as a reference and vary the coefficient prior.

```csharp
var observed = target.LogLikelihood(fit, "y");
double firstTerm = observed.AsTensorSpan()[0, 0, 0];
var reference = observed.Loo();

var other = new Model();
var otherBeta = other.Coefficients("beta", design.Schema, new Normal(0, 2));
other.Observe("y", spec, otherBeta, standardDeviation: 1);
var otherFit = other.Sample(new NutsOptions(95));
var candidate = other.LogLikelihood(otherFit, "y").Loo();
var comparison = ModelComparison.Compare(reference, candidate);
Console.WriteLine($"ELPD difference {comparison.ElpdDifference:F2}, paired SE {comparison.StandardError:F2}");
if (comparison.HasWarnings)
    Console.WriteLine($"Check Pareto k for {reference.WarningCount} reference and {candidate.WarningCount} candidate units.");
```

`LogLikelihood` evaluates a single named `Observe` factor, including normalizing constants, at each retained NUTS draw.
Use the fitted density and keep every parameter block. You can add predictions after sampling. The tensor excludes
priors, Jacobians, custom log factors, other observations and prediction-only outcomes. Other factors remain in the
conditioning data when one unit of this response is held out. Check that they do not leak that unit's outcome.

`AsTensorSpan()` borrows the stored values in **[chain, draw, observation]** order. `CopyTo(destination)` accepts a
writable view of that shape, including strided storage. The tensor needs eight bytes per value. The posterior's equal
weights remain separate in `Source`. Each continuous value, exact count or count range is one observation. A binomial
or beta-binomial count includes all trials in its row.

To leave out a participant with several visits, score `observed.ByGroup(participantIds).Loo()`. This sums the log
likelihoods within each draw before scoring. Group keys follow first appearance.

- [PSIS-LOO](https://jmlr.org/papers/v25/19-556.html) estimates predictive density with one unit held out. It
  uses the [relative efficiency](https://mc-stan.org/loo/reference/psis.html) of each unit's likelihood and a
  [generalized Pareto fit](https://doi.org/10.1198/tech.2009.08017). Inspect `Pointwise[i].ParetoK` and `HasWarning`.
  A warning means k is at least min(0.7, 1 − 1/log10(S)) for S retained draws across chains. An unestimable tail gives
  positive infinity and an unsmoothed estimate. A constant likelihood gives negative infinity. Check sampler diagnostics
  and refit without influential units when estimates are unreliable.
  For S draws and relative efficiency R, the fit rounds the smaller of S/5 and 3√(S/R) down, as in
  [Appendix H](https://jmlr.org/papers/volume25/19-556/19-556.pdf#page=52). The
  [R package loo 2.10.1](https://github.com/stan-dev/loo/blob/v2.10.1/R/psis.R#L294) rounds up. A different cutoff
  can change the score, Pareto k and the warning. At least five ratios must exceed the cutoff, so fewer than
  25 draws always give a warning for a varying likelihood.
- [WAIC](https://mc-stan.org/loo/reference/waic.html) uses the log posterior mean likelihood minus the sample variance
  of the log likelihood for each unit. Call `observed.Waic()` on each model. Variances above 0.4 trigger a warning.
- Larger expected log predictive density (`Elpd`) is better. `InformationCriterion` is −2 × ELPD.
  A positive difference favors the candidate. The [paired standard error](https://mc-stan.org/loo/reference/loo_compare.html)
  is the sample standard deviation of the unit differences times the square root of the unit count.
  It is undefined for one unit and can be imprecise in very small examples like this one.
- A row [without trials](#fit-counts-with-any-probability) scores 0 with no warning, so it does not change the ELPD. It
  still counts as a unit in the standard errors. To keep it out of them, leave the row out of the data.

Compare the same criterion, response name, observations, trial counts and grouping. The distributions can differ. For
example, you can compare a binomial and a beta-binomial model of the same counts. Both models must give probabilities,
or both must give densities. `Kind` on the log likelihood says which. A comparison of a probability with a density is
refused, because a density depends on the unit of measurement. `Distribution` names the distribution for display. Labels
may differ if they group the same rows together. For example, `[0, 0, 1, 1]` and `[5, 5, 7, 7]` give the same two units.
Each model retains its own keys for display. Keep both data sets in identical unit order. Without observation keys,
the comparison cannot detect swapped units with identical responses and denominators.

### Explain a score difference by unit

Declare an `ObservationTarget` on each model after `Observe` and before fitting. Use one distinct nonblank key per
original row in observation order, even for several measurements on a row. Include the scale, what is known at
prediction time and, for a forecast, the horizon with units. Use the same descriptions on both sides. Comparisons
use ordinal equality. These declarations cannot prove that two fits came from the same study.

In C#, for a response named `y` with three visits, declare the target before sampling either model.

```csharp
var target = new ObservationTarget("y", ["v1", "v2", "v3"], "height in cm", "new participant");
first.IdentifyObservations(target);
second.IdentifyObservations(target);
```

In F#, call the same method on the model returned by `build`.

```fsharp
let keys = [| "v1"; "v2"; "v3" |]
let target = ObservationTarget("y", ReadOnlySpan keys, "height in cm", "new participant")
first.IdentifyObservations target
second.IdentifyObservations target
```

For independent rows, compare the `Loo()` or `Waic()` scores directly. To hold out whole participants, group each
likelihood before scoring. Labels 7 and 34 both refer to visits v1 and v3. Use a model that scores the required
[joint prediction](#score-an-entire-new-group).

```csharp
var reference = first.LogLikelihood(firstFit, "y").ByGroup([7, 9, 7]).Loo();
var candidate = second.LogLikelihood(secondFit, "y").ByGroup([34, 22, 34]).Loo();
var comparison = ModelComparison.Compare(reference, candidate);
var ages = new Dictionary<string, double> { ["v3"] = 12, ["v1"] = 8, ["v2"] = 10 };
foreach (var (pair, age) in comparison.ByUnit(ages, values => values.Min()))
    Console.WriteLine($"{pair.Reference.Unit} {pair.Candidate.Unit} {age} {pair.ElpdDifference}");
```

```fsharp
let reference = first.LogLikelihood(firstFit, "y").ByGroup(ReadOnlySpan [| 7; 9; 7 |]).Loo()
let candidate = second.LogLikelihood(secondFit, "y").ByGroup(ReadOnlySpan [| 34; 22; 34 |]).Loo()
let comparison = ModelComparison.Compare(reference, candidate)
let ages = readOnlyDict [ "v3", 12.; "v1", 8.; "v2", 10. ]
for struct (pair, age) in comparison.ByUnit(ages, fun values -> Seq.min values) do
    printfn "%d %d %g %g" pair.Reference.Unit pair.Candidate.Unit age pair.ElpdDifference
```

`ByUnit()` gives each pair in first-appearance order with its member keys and both `PointwiseScore` values.
The difference is candidate minus reference. The original unit keys identify which score to refit on each side.
Check `IsExactRefit` and `HasWarning` separately. A WAIC warning concerns variance. Only a PSIS estimate has
Pareto k. A single unit has no paired standard error.

A predictor dictionary can be in any order and must contain exactly the observation keys. For several rows in
a unit, choose a summary explicitly. Here it is the earliest age. For one row the original value is used.
Predictors can differ between models. The
[batch examples](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Workflow/README.md)
explain a change in predictive accuracy with a predictor one model ignores.

For terms computed outside the graph, use `PointwiseLogLikelihood.FromValues(fit, kind, target, values, observations)`.
For groups, append their labels. For successes out of known trials, use
`PointwiseLogLikelihood.FromValues(fit, target, values, counts, groups)` with a `BinomialResponse` and an empty
span for ungrouped rows. Bind the keys to the original rows when computing the terms. Both models must supply
keys or neither may. A reloaded file lacks the original observations. Verify the inputs and recompute before pairing.

### Rank several models

`ModelRanking` takes any number of scores and compares each model with the best one. Here three distributions describe
the same 20 waiting times.

```csharp
double[] minutes = [0.4, 0.9, 1.1, 1.3, 1.6, 1.8, 2.0, 2.3, 2.5, 2.9, 3.2, 3.6, 4.1, 4.8, 5.5, 6.3, 7.9, 9.6, 14.2, 21.5];
var scores = new Dictionary<string, PredictiveScore>();
var next = new Dictionary<string, Predictions>();
Fit("exponential", m => new Exponential(m.Parameter("rate", new HalfNormal(1))));
Fit("log-normal", m => new LogNormal(m.Parameter("center", new Normal(1, 1)), m.Parameter("spread", new HalfNormal(1))));
Fit("normal", m => new Normal(m.Parameter("mean", new Normal(5, 5)), m.Parameter("sd", new HalfNormal(5))));

var ranking = ModelRanking.Create(scores);
Console.WriteLine(ranking);

void Fit(string name, Func<Model, RealDistribution> declare)
{
    var model = new Model();
    model.Observe("wait", declare(model), minutes);
    var fit = model.Sample(new NutsOptions(1));
    scores[name] = model.LogLikelihood(fit, "wait").Loo();
    next[name] = model.Simulate(fit, seed: 2);
}
```

```text
Models ranked by PSIS-LOO on 20 units, best first.

Model          ELPD  Difference  Paired SE  Weight  Warnings
-----------  ------  ----------  ---------  ------  --------
log-normal   -52.17        0.00       0.00    0.93         0
exponential  -52.90       -0.73       1.27    0.07         0
normal       -64.30      -12.13       4.48    0.00         1

Warning: The score of 'normal' is unreliable. 1 of 20 units has a Pareto k above the limit. The largest is 1.01.

Note: Not clearly worse than 'log-normal': 'exponential'. Each difference is at most 4 or at most twice its standard error, so it can be due to chance.

Note: The best of several models tends to look better than it is, because luck helps to decide which one comes first.
```

`ToString()` uses the invariant culture. For the culture of the machine, call `ranking.ToString(CultureInfo.CurrentCulture)`.

- **Differences.** `Models` runs from best to worst. The `Comparison` of each model is the result of
  `ModelComparison.Compare` with the best model as the reference, and the same checks apply. If the data of two models
  differ, the exception names both.
- **Clearly worse.** `IsClearlyWorse` needs a difference above 4 and above two standard errors. When two models make
  similar predictions, their difference is small and its standard error is [unreliable](https://doi.org/10.1214/25-BA1569).
  This is a rule of thumb and not a test.
- **Luck.** Each score has some error. The more models you compare, the more likely it is that one of them comes first
  because its error is large. Its score is then [too high](https://doi.org/10.1007/s11222-024-10442-4). If no model is
  clearly best, use the mix below or choose for another reason, such as simplicity.
- **Weights.** [Stacking](https://doi.org/10.1214/17-BA1091) finds the mix of the models that predicts left-out data best.
  A weight is not the probability that a model is true. A close second can have a weight near zero, if the first model
  already predicts everything that it does. Two copies of a model share the weight of one.

To predict with every model at once, mix their predictions by the weights:

```csharp
var mix = ranking.MixPredictions(next, seed: 3);
Console.WriteLine($"Chance of a wait over 10 minutes: {mix["wait"].Probability(wait => wait > 10):P0}");
```

This gives 13%. Each draw of the mix comes whole from one model, and `mix.Models` names it. The mix has as many draws as
the model with the fewest, in random order, so its summaries have no R-hat or effective sample size. Check those for each
model. Predict the same rows in the same order with every model. The mix keeps the variables that all of them predict.
It checks that labels agree across all models that supply them. Check the order of unlabeled rows yourself.

### Score an entire new group

Leaving out one visit predicts another visit for a participant whose other visits are known. Leaving out the whole
participant predicts a new participant. `ByGroup` sums the row terms at each draw, so it still uses the effect fitted
to that participant. If the visits say a lot about the effect, the importance weights can be unreliable.

Instead, integrate over the effect of a new participant at each population draw. Here each participant has two visits,
a shared normal effect with standard deviation 0.6 and independent noise with standard deviation 1. For each new effect,
multiply the two likelihoods, then average those products. Averaging each visit separately would give the visits
independent effects. Work on the log scale and subtract the largest term before exponentiating.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Bayesian;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.RandomNumbers;

double[] y = [-0.8, -0.4, 0.1, 0.5, -0.6, 0.2, 0.9, 0.3, -0.1, 0.3, 0.5, -0.3];
int[] ids = [0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5];
const int groups = 6;
const double tau = 0.6;
var visits = new Model();
var mu = visits.Parameter("mu", new Normal(0, 1));
var z = visits.Parameter("z", new Normal(0, 1), new Dimension("group", groups));
visits.Observe("y", new Normal(mu + tau * Functions.Gather(z, ids), 1), y);
var fit = visits.Sample(new NutsOptions(3513));
var means = fit["mu"].Draws();
var terms = new double[means.Length * groups];
var rng = new Philox(107);
var joint = new double[512];
for (var d = 0; d < means.Length; d++)
{
    for (var g = 0; g < groups; g++)
    {
        for (var j = 0; j < joint.Length; j++)
        {
            var center = means[d] + tau * NormalDistribution.Standard.Sample(rng);
            var a = y[2 * g] - center;
            var b = y[2 * g + 1] - center;
            joint[j] = -Math.Log(2 * Math.PI) - (a * a + b * b) / 2;
        }
        var largest = joint.Max();
        terms[d * groups + g] = largest + Math.Log(joint.Average(x => Math.Exp(x - largest)));
    }
}
var integrated = PointwiseLogLikelihood.FromValues(fit, "y", LikelihoodKind.Density,
    new ReadOnlyTensorSpan<double>(terms, [fit.Chains, fit.Draws, groups]), y, groups: ids);
var loo = integrated.Loo();
var waic = integrated.Waic();
```

`FromValues` copies finite log likelihoods in **[chain, draw, unit]** order, including all constants. Supply the
original responses in row order and, for binomial data, the original `trials`. Use `LikelihoodKind.Probability` for
log probabilities. Omit `groups` for one term per row. Otherwise supply one key per row and one term per distinct key
in first-appearance order. The same comparison checks apply even if every group has just one row.

Check the Pareto diagnostics again and repeat with more draws of the new effects to check integration error. If a
unit still has a warning, fit without it. Supply the log of the mean held-out likelihood under that fit. For example,
we can refit without participant 0 analytically. Each remaining pair has mean with variance `tau² + 1/2` about the
population mean. Updating its standard normal prior gives the following predictive score for the omitted pair.

```csharp
var variance = tau * tau + 0.5;
var posteriorVariance = 1 / (1 + (groups - 1) / variance);
var centerWithoutFirst = posteriorVariance * y.Skip(2).Sum() / (2 * variance);
var sum = y[0] + y[1] - 2 * centerWithoutFirst;
var difference = y[0] - y[1];
var v = 1 + 2 * (tau * tau + posteriorVariance);
var exact = -Math.Log(2 * Math.PI) - 0.5 * Math.Log(v) - (difference * difference + sum * sum / v) / 4;
var revised = loo.WithExactRefits(new Dictionary<int, double> { [0] = exact });
```

Use the reported `Unit` as the key. `WithExactRefits` returns a new score, recalculates totals and standard errors,
and marks each replaced unit with `IsExactRefit`. It clears that unit's warning and Pareto k. Check `ExactRefitCount`
on the score and `HasExactRefits` on a comparison.

### Refit warned LOO units

For one independent scalar response with common distribution inputs, let the model remove each warned row
or group in turn. Start from a checked full fit. Reserve a range of seeds separate from the original fit.

```csharp
var report = model.RefitFlagged(loo, new NutsOptions(7150), workers: 2);
foreach (var attempt in report.Attempts)
    Console.WriteLine($"{attempt.Original.Unit} {attempt.Status} {attempt.Original.Elpd} {attempt.Elpd}");
```

```fsharp
let report = model.RefitFlagged(loo, NutsOptions(7150UL), workers = 2)
for attempt in report.Attempts do
    printfn "%d %O %g %O" attempt.Original.Unit attempt.Status attempt.Original.Elpd attempt.Elpd
```

`Original` keeps every score and Pareto warning. `Score` replaces only units whose training fit passed
`CheckSampling` and gave a finite log predictive density. For a group the calculation sums log likelihoods
within each draw, then takes the log of the mean joint likelihood across draws. A replacement still has Monte
Carlo error. It supplies neither a predictive percentile nor an estimate of a posterior quantity.

Inspect `attempt.Check.Findings` and `attempt.Check.Unavailable` when a check ran, and `attempt.Failure` if
building, fitting or scoring stopped. Cancellation returns completed work. `Canceled` and `NotStarted` identify
unfinished units. Their warnings remain. There are no retries or partial draws. Check `report.IsComplete`
before relying on the revised total.

Each fit runs its chains on one worker. Its seed is the base seed plus the original zero-based score position,
including positions without warnings. The library rejects overflow and overlap with the original fit. Reserve
the range across separate calls yourself. The optional `progress` callback runs synchronously on worker threads,
one call at a time. Completion order does not change the order or streams in `Attempts`.

Use `model.LeaveOut(loo, unit)` to build a training model for a selected unit, even one without a warning.
Pass the original `Unit` key, which can differ from the row index. Automatic deletion requires fixed priors and
inputs independent of the withheld data. It refuses row-dependent inputs, custom likelihoods, `AddLogDensity`,
multiple observation factors, joint Gaussian process observations and scores supplied with `FromValues`.

For learned transformations, use `loo.RefitFlagged(options, rebuild)` or call `rebuild(loo.LeaveOut(unit))`
for one unit. The [C# and F# examples](https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/samples/Refits)
fit a center on `split.Training(x)` and apply it to `split.HeldOut(x)`. Supply columns in original row order.

Build a fresh model with any other training factors and call `split.Prepare(model, trainingLaw, heldOutLaw)`.
It supplies the responses and any corresponding trial counts or reporting ranges. Both laws use the same
parameters. Keep withheld information out of other responses, priors and derived inputs. The library cannot
check how you calculated a scalar constant or aligned an external column. Make parallel builders thread-safe.

### How much does a row change a posterior mean?

A reliable predictive score can accompany an influential observation. Choose the rows by key, including
ones without a warning. Start from the original row-wise LOO score and the posterior that supplied it.
For a common normal mean named `mu`, use the observation target supplied to `model.IdentifyObservations`.

```csharp
var quantity = new InfluenceTarget(observations, "mu", "mean length in cm");
var report = loo.Influence(fit, quantity, ["a", "b"], new NutsOptions(7150), model.LeaveOut);
foreach (var row in report.Rows)
    Console.WriteLine($"{row.RowKey} {row.Attempt.Status} {report.Full.Mean} {row.Omitted?.Mean} {row.Change}");
```

```fsharp
let quantity = InfluenceTarget(observations, "mu", "mean length in cm")
let keys = [| "a"; "b" |]
let report =
    loo.Influence(fit, quantity, System.ReadOnlySpan keys, NutsOptions 7150UL, fun split -> model.LeaveOut split)
for row in report.Rows do
    printfn "%s %O %g %O" row.RowKey row.Attempt.Status report.Full.Mean row.Change
```

`Change` is the omitted mean minus the full mean. Both summaries include Monte Carlo standard errors.
Use the same scalar and scale in both fits. When you center a predictor separately in each fit, the intercepts
refer to different predictor values. Compare predictions at a fixed value instead. The library checks the scalar
name, shape and role. You are responsible for the calculation and its units.

The [batch examples](https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/samples/Workflow)
use an explicit builder for row-dependent inputs. They pass `requiredPopulations` to `InfluenceTarget`
because both processes must remain represented. A deletion that removes the last member of a required
population fails with an explanation. Group labels used for display have no effect on deletion.

The full fit must pass `CheckSampling`. Results follow request order, and seeds follow original row positions.
As with `RefitFlagged`, reserve a fresh seed range for each run. A failed, canceled or unstarted row has no
omitted estimate or change. Read `row.Attempt.Original` for the original score and Pareto warning and
`row.Attempt.Check` and `row.Attempt.Failure` for diagnostics. Influence never supplies a replacement score.

### Predict new participants with grouped cross-validation

Give `CrossValidate` a fold key for each observation in the original order. The model fits once per distinct key,
leaving out every row in that fold. By default it scores each row separately. Supply `units` to score several
rows jointly. A unit must lie entirely within one fold. Display groups have no effect on either choice.

For the six participants above, hold out two participants at a time. Rebuild the participant indices using only
the four training participants. The [C# and F# programs][group-folds] define the visit model and its builder.

```csharp
int[] folds = [10, 10, 10, 10, 20, 20, 20, 20, 30, 30, 30, 30];
var report = visits.CrossValidate("y", folds, new NutsOptions(72100), units: ids, rebuild: Rebuild);
foreach (var unit in report.Pointwise)
    Console.WriteLine($"{unit.Fold} {unit.Unit} {unit.Elpd}");
```

```fsharp
let folds = [| 10; 10; 10; 10; 20; 20; 20; 20; 30; 30; 30; 30 |]
let report =
    visits.CrossValidate("y", System.ReadOnlySpan folds, NutsOptions 72100UL, units = ids, rebuild = rebuild)
for unit in report.Pointwise do
    printfn "%d %d %O" unit.Fold unit.Unit unit.Elpd
```

Automatic deletion has the same restrictions as `LeaveOut`. Use `split.Prepare` for training and held-out
laws that factor by row given the training draw. The score sums the log likelihoods within each unit before
averaging likelihoods over draws. Learn transformations on `split.Training(column)` and reuse them for prediction.

For a new participant, use `split.PrepareJoint` with a continuous training law. Its callback returns one joint
log density per unit and population draw. Here `unit.NormalLogDensity(draw["mu"], 1, 0.6)` integrates one fresh
normal intercept shared by all visits. It requires neither a fitted participant effect nor another random stream.

When visit times differ, the [VisitTrends example][visit-trends] fits a level and a slope. Use the training
center again for prediction. The two means follow `unit.Rows`, which gives original row indices even when visits
from several participants are interleaved. The new participant still gets one shared effect.

```csharp
var level = draw["level"];
var slope = draw["slope"];
double Expected(int row) => level + slope * (day[row] - center);
return unit.NormalLogDensity([Expected(unit.Rows[0]), Expected(unit.Rows[1])], 1, 0.6);
```

```fsharp
let expected row = draw["level"] + draw["slope"] * (day[row] - center)
let means = [| expected unit.Rows[0]; expected unit.Rows[1] |]
unit.NormalLogDensity(System.ReadOnlySpan means, 1., 0.6)
```

Inspect `report.Attempts` for the fold keys, streams, sampling checks and failures. The first fold seen uses
the supplied seed and each subsequent fold adds one, regardless of labels or worker order. Reserve a fresh range
for each run. A failed or interrupted fold contributes no scores. Other successful units remain available, and
`report.Elpd` is available only when every fold succeeds.

[group-folds]: https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/samples/GroupFolds
[visit-trends]: https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/samples/VisitTrends

### Validate a forecast against later observations

Put one observation per period in time order. Use `IdentifyObservations` to declare unique keys, the response
scale and what will be known at each origin. The following model has a common mean and known noise. It can
use the automatic builder. For a regression with a learned center, see the
[C# and F# forecast examples](https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/samples/ForecastOrigins).

```csharp
double[] readings = [-0.3, 0.4, 1.2, 0.2, 0.7, 1.2, 1.2, 1.5, 3.4, 1.8, 2.1];
var keys = Enumerable.Range(1, readings.Length).Select(i => $"week{i}").ToArray();
var model = new Model();
var mu = model.Parameter("mu", new Normal(0, 1));
model.Observe("y", new Normal(mu, 1), readings);
model.IdentifyObservations(new ObservationTarget("y", keys, "reading", "past weeks", "two weeks"));
var report = model.ValidateForecasts("y", horizon: 2, origins: 4, new NutsOptions(72200));
foreach (var attempt in report.Attempts)
    Console.WriteLine($"{attempt.Origin} {attempt.Status} {attempt.Elpd} {attempt.RefitReason}");
```

```fsharp
let readings = [| -0.3; 0.4; 1.2; 0.2; 0.7; 1.2; 1.2; 1.5; 3.4; 1.8; 2.1 |]
let keys = Array.init readings.Length (fun i -> $"week{i + 1}")
let model = Model()
let mu = model.Parameter("mu", Normal(0., 1.))
model.Observe("y", Normal(mu, 1.), System.ReadOnlySpan readings)
model.IdentifyObservations(ObservationTarget("y", System.ReadOnlySpan keys, "reading", "past weeks", "two weeks"))
let report = model.ValidateForecasts("y", 2, 4, NutsOptions 72200UL)
for attempt in report.Attempts do
    printfn "%s %O %O %O" attempt.Origin attempt.Status attempt.Elpd attempt.RefitReason
```

The schedule follows [Forecasting][forecast-backtest]. The first origin is week 6. Its exclusive
`TrainingCutoff` is 6, so the fit uses rows 0 through 5 and predicts rows 6 and 7. Each origin adds one
training row. `Keys` identifies the next two weeks, `Predictions` gives their means when available and `Elpd`
scores the two responses jointly. Later observations never enter an earlier fit.

For changing inputs, pass a builder to `ValidateForecasts`. Use `split.Prepare` and fit each transformation on
`split.Training(column)`. Keep rows in time order and limit predictors to information available at the origin.
Future calendar dates can be known then. Later outcomes cannot.

The first origin uses a full fit. Later origins reweight the last checked fit by the ratio of the two
training densities at each draw. This accounts for changes to earlier factors when a transform changes.
Check `Weights` for the Pareto tail diagnostic and effective sample size. A failed tail check, too little
effective sample size, incompatible coordinates or a non-finite ratio triggers a full refit. Inspect
`RefitReason`, `Check` and `IsReplacement` together. Use `refitEveryOrigin` to check against full fits.

A failed or canceled origin keeps its key and stream reservation. The total requires every window to
succeed. `ElpdDifference` checks the observations, cutoffs, horizons and conditioning rules before subtracting
two totals. Only two of these four windows can be chosen without sharing an outcome. Even those windows share
training history, so `StandardError` is unavailable.

### Replay forecasts at specified cutoffs

Use [BatchForecasts][batch-forecasts] to replay decisions at selected times. Each cutoff counts the
rows available for training. The next two rows form the forecast window. For example, cutoff 5 uses
rows 0 through 4 and scores rows 5 and 6. The schedule below stays fixed when later rows arrive.

```csharp
var replay = model.ValidateForecastsAt("passes", 2, [4, 5, 8], new NutsOptions(72220));
```

```fsharp
let cutoffs = [| 4; 5; 8 |]
let replay = model.ValidateForecastsAt("passes", 2, System.ReadOnlySpan cutoffs, NutsOptions 72220UL)
```

Supply strictly increasing positive cutoffs. Every window must fit in the series. A gap skips forecast
origins only. All earlier observations still enter the next training fit. The report keeps the target
through the last forecast window, here batch 10. To compare two reports, every cutoff must agree.

[batch-forecasts]: https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/samples/BatchForecasts
[forecast-backtest]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Forecasting/README.md#test-a-method-on-past-data

### Check calibration with LOO

For each observation, simulate a response at every posterior draw. Use the row likelihoods and keep the predictions in
the same order. The leave-one-out probability integral transform (LOO-PIT) estimates where the observed value falls
among predictions made without that observation.

```csharp
var rows = visits.LogLikelihood(fit, "y");
var predictions = new TensorSpan<double>(new double[fit.Chains * fit.Draws * y.Length],
    [fit.Chains, fit.Draws, y.Length]);
visits.Simulate(fit, seed: 37)["y"].CopyDrawsTo(predictions);
var pit = rows.LooPit(predictions);
foreach (var row in pit)
    Console.WriteLine($"Row {row.Unit}, PIT {row.Value:F3}, Pareto k {row.ParetoK:F3}, warning {row.HasWarning}");
```

For continuous data the value is the weighted fraction of predictions at or below the observation. For counts, pass
one independent uniform draw per row as the second argument. The result is the weighted fraction strictly below the
observation plus that draw times the fraction tied. For a reported count range, the tied fraction includes both
endpoints and every count between them. This [randomization](https://doi.org/10.1080/10618600.1996.10474708) fills
each step of the distribution. [ArviZ Stats 1.4.0][arviz-pit] also randomizes ties for continuous predictions,
so its result can differ when a prediction equals the observation.

Well-calibrated values should look roughly uniform. Many values near 0 and 1 can indicate predictions that are too
narrow. Inspect `HasWarning` before interpreting a value. LOO-PIT uses the same Pareto fit as `Loo`. Draws with equal
likelihood share their combined weight equally, even if their predictions differ. LOO-PIT needs the observed values.
A refitted log score alone cannot correct a percentile.

To check the PIT values together, pass the total number of simulated responses **per observation**. For continuous
data, give a fresh seed for the [finite simulation correction](#read-the-calibration-report).

```csharp
var report = pit.CheckCalibration(fit.Chains * fit.Draws, seed: 38);
Console.WriteLine(report);
```

```fsharp
let report = pit.CheckCalibration(fit.Chains * fit.Draws, 38UL)
printfn "%O" report
```

For counts, call `pit.CheckCalibration(fit.Chains * fit.Draws, uniforms)` with the same uniforms you passed to
`LooPit`. The report preserves every row with a Pareto k warning in `ParetoWarnings`, including rows outside the
leading three. Check these warnings even when the test does not reject. To repair a suspect percentile, use actual
predictions for the omitted observation from the refitted model.

[arviz-pit]: https://github.com/arviz-devs/arviz-stats/blob/v1.4.0/src/arviz_stats/base/diagnostics.py#L508-L553

## Random streams

[InferenceStreams][streams] constructs a fresh Numerics Philox generator for each logical
stream. Record the scheme `philox4x64-10-v1` and the four fields below. Bits are numbered from the
least significant bit. Pack the fields numerically, independent of machine byte order.

| Field | Location | Meaning |
| --- | --- | --- |
| Seed | Bits 0–63 | Unsigned 64-bit user seed |
| Update | Bits 64–95 | Zero for the original fit, then the cumulative update number |
| Operation | Bits 96–127 | Fit 1, update 2, move 3, prior 4, prediction 5, resample 6, update prediction 7, new groups 8, new group observations 9, Gaussian process prediction 10 |
| Stream | Philox child index | Unsigned 32-bit zero-based chain or joint draw index |

A chain's fit stream, operation 1, supplies its random starting point before its warm-up. Each try takes one
64-bit word u per unconstrained coordinate, in position order, and gives 4(u >> 11)/2⁵³ − 2. A rejected point uses up
its words. Chains with given `initialPositions` take no words for a start, so warm-up begins at the first word.
Record the library version, or the commit if you build from source, with the scheme and the seed. The scheme does not
identify the rule for starting points, and a change to that rule changes the draws.

Prior draws and the new parameters of an update take their words in declaration order, then element order. A normal,
half-normal or log-normal element takes one normal value. A `Uniform` element takes one uniform value, redrawing zero.

A beta element takes one gamma value for α and then one for β. A Student t or half-Student t element takes a normal
value and then a gamma value of shape ν/2. An exponential element takes a gamma value of shape one.

Each gamma value uses [Marsaglia and Tsang's method](https://doi.org/10.1145/358407.358414). Every try takes a normal
value and then a uniform one. A shape below 1 takes one more uniform value after the accepted try. A uniform value of 0
is drawn again.

A correlation prior draws one logit per partial correlation in element order. Each logit takes two uniform values per
try and one more for its sign after the accepted try. A continuous outcome uses the same draws per row as its prior.
A beta-binomial outcome takes a beta draw and then a binomial count for each row. A negative binomial outcome with a
positive mean takes a gamma draw and then a Poisson count. A multivariate normal row takes one normal value per
measurement, in column order. A Dirichlet-multinomial row takes one beta-binomial draw for each category except the
last, with the trials that are left. A custom distribution takes the values that its draw function reads.

`ResampleAndMove` gives the recorded sweeps of chain c the child index c of operation 3. Tuning uses the next index,
which is the number of chains. It takes one value to pick its starts, then the values of its transitions.

Global resampling uses child zero of operation 6. For moves, chain c uses child c. `MixPredictions` uses child zero of
operation 6 with update zero, which no resampling uses. Update prediction uses the declaring batch's update number. For
`OutcomeWithNewGroups`, operations 8 and 9 use a separate stream per joint draw, with child index
`chain * drawsPerChain + draw`. Allocate deviations in outcome declaration order, then block order, first occurrence of
the new key and local column order. Matching keys in the same block reuse the original slots. Operation 8 supplies only
new deviations. Operation 9 supplies observation noise for all rows of these outcomes, including fitted keys.

For `PredictGaussianProcess`, operation 10 uses the same joint draw index. Advance the Philox counter by the zero-based
observation declaration index times 2¹²⁸ blocks before drawing the curve and its observation noise. This separates
processes under a common seed and makes predictions independent of call order.

Generate once per stream and pass the generator through successive samples. Creating it again with the
same tuple replays the words from the start. Reject unknown operations and indices outside the unsigned
32-bit range. For exact replay of runs made with NetMC's xoshiro256++ generator, use
[NetMC and its saved-fit examples](https://github.com/frankbuckley/netmc/tree/main/test/NetMC.Tests/Migration).

## Evidence

The [tests][tests] compare densities with separate calculations, gradients with finite differences, and the sampler with
exact and published posteriors. The [validation page][validation] says what these checks can and cannot find.

[modeling]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Modeling/README.md
[fsharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian.FSharp/README.md
[fsharp-globe]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian.FSharp/README.md#predict-the-next-nine-tosses
[globe-tests]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Bayesian.Tests/GlobeTests.cs
[quickstart-csharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/QuickStart/QuickStart.cs
[unequal-spread]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Bayesian.Tests/RankDiagnosticsTests.cs
[group-prediction]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/QuickStart/GroupPrediction.cs
[reference-population]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/QuickStart/ReferencePopulation.cs
[reference-population-fsharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/QuickStart/ReferencePopulation.fs
[prior-sensitivity]: #how-much-does-the-prior-matter
[held-out-group]: #score-an-entire-new-group
[brms-groups]: https://github.com/paul-buerkner/brms/blob/79e84a3b592f01d541d4f735d11228fadf7f002a/man/prepare_predictions.Rd#L44-L63
[stan-mixed]: https://github.com/stan-dev/docs/blob/5c77548f13f4c97610b6824ffac8ff12a3ffd6c6/src/stan-users-guide/posterior-predictive-checks.qmd#L425-L469
[quickstart-fsharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/QuickStart/QuickStart.fsx
[growth-curve-csharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/GrowthCurve/GrowthCurve.cs
[growth-curve-fsharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/GrowthCurve/GrowthCurve.fsx
[updating-csharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Updating/Updating.cs
[updating-fsharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Updating/Updating.fsx
[mediation-csharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Mediation/Mediation.cs
[mediation-fsharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Mediation/Mediation.fsx
[custom-sample]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/CustomDistribution/README.md
[custom-csharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/CustomDistribution/CustomDistribution.cs
[custom-fsharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/CustomDistribution/CustomDistribution.fsx
[mediation-scenario]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Mediation/Scenario.cs
[mediation-tests]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Bayesian.Tests/MediationTests.cs
[conditioning]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/gaussian-processes.md#exact-conditioning
[curve-tests]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Bayesian.Tests/GaussianProcessTests.cs
[basis]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Numerics.GaussianProcesses/HilbertSpaceBasis.cs
[lkj]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/multiple-varying-slopes.md#implement-the-lkj-prior
[design-graph]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/design-graph.fsx
[hierarchical-tests]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Bayesian.Tests/HierarchicalTests.cs
[fsharp-tests]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Bayesian.FSharp.Tests/BayesTests.fs
[leapfrog]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/Sampling/LeapfrogIntegrator.cs
[log-density]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/Sampling/ILogDensity.cs
[trajectory]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/Sampling/NutsTrajectory.cs
[warmup]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/Sampling/NutsWarmup.cs
[sample]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/Sampling/NutsChain.cs
[sampler]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/Sampling/NutsSampler.cs
[posterior]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/Posterior.cs
[chain-diagnostics]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/ChainDiagnostics.cs
[rank-diagnostics]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/RankDiagnostics.cs
[expr]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/Expr.cs
[functions]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/Functions.cs
[compiled-model]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/CompiledModel.cs
[row-blocks]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/CompiledModel.RowBlocks.cs
[row-block-timings]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/benchmarks/Row-blocks-performance.md
[saved-fields]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/saved-files.md#the-fields-of-a-posterior
[saved-errors]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/saved-files.md#errors
[streams]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/InferenceStreams.cs
[tests]: https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/test/Axiotypic.Bayesian.Tests
[validation]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/numerical-validation.md
