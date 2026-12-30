# Fit curves with Gaussian processes

A Gaussian process is a prior on a whole curve. Nearby inputs get similar values, and a length scale says how near. The
time for an [exact process](#fit-exact-gaussian-processes) grows with the cube of the number of inputs. For many inputs,
use an [approximate curve](#fit-an-approximate-curve). The [design page](../docs/gaussian-processes.md) explains the calculations.

## Fit exact Gaussian processes

Use one-dimensional finite inputs. The default kernel is squared exponential. `GaussianProcessKernel` in
`Axiotypic.Statistics.GaussianProcesses` also has `Exponential`, `Matern32` and `Matern52`. They all use a positive
length scale and a positive **variance**. The Gaussian observation noise is also a variance. Square an amplitude or
standard deviation once when translating a model.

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
Prior draws have no fitted density. [Reloaded draws](Saved-draws.md) use the checks described below.

### Sample a latent curve

To sample the curve itself, declare all its inputs up front. This works for both Gaussian and non-Gaussian likelihoods.
The curve uses one standard normal coordinate per distinct point in first-appearance order. The result retains the
coordinates as `trend.z` and the curve values as `trend`.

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
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.GaussianProcesses;

double[] age = [0, 2, 2, 4, 5, 7, 9, 10];
var recovered = Response.Binomial([1, 2, 3, 6, 7, 8, 6, 5], 10);

var model = new Model();
var level = model.Parameter("level", new Normal(0, 1.5));
var length = model.Parameter("length", new InverseGamma(shape: 17, scale: 65));
var sd = model.Parameter("sd", new HalfNormal(1));
var basis = HilbertSpaceBasis.ForLengthScales(smallestInput: 0, largestInput: 10,
    shortestLengthScale: 2.5, longestLengthScale: 6.5);
var trend = model.ApproximateGaussianProcess("trend", age, basis, lengthScale: length, variance: sd * sd);
model.Observe("recovered", new Binomial(Functions.Logistic(level + trend.Values)), recovered);
model.Deterministic("grid", trend.At([0, 2.5, 5, 7.5, 10]));
var fit = model.Sample(new NutsOptions(17));
```

```fsharp
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.GaussianProcesses

let age = [| 0.; 2.; 2.; 4.; 5.; 7.; 9.; 10. |]
let recovered = Response.Binomial([| 1; 2; 3; 6; 7; 8; 6; 5 |], 10)
let basis =
    HilbertSpaceBasis.ForLengthScales(
        smallestInput = 0.,
        largestInput = 10.,
        shortestLengthScale = 2.5,
        longestLengthScale = 6.5
    )

let model =
    build (
        bayes {
            let! level = parameter "level" (Normal(0., 1.5))
            let! length = parameter "length" (InverseGamma(shape = 17., scale = 65.))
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
- **The prior for the length scale.** An inverse gamma prior makes a length scale near zero very unlikely, and allows a
  long one. When the length scale is much shorter than the gaps between distinct inputs, the data tell us little about
  how short it is. Use the prior to express which short scales are plausible. Here about 95% of the prior lies
  [between 2.5 and 6.5](Priors.md#use-an-inverse-gamma-prior-for-a-length-scale).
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

The length scale is usually unknown. `HilbertSpaceBasis.ForLengthScales` takes the half-width for the longest plausible
value and the count for the shortest. It uses the bound. For the stricter one, pass `HilbertSpaceAccuracy.Strict` as
`accuracy`. Give it the smallest and largest input, including those of later predictions.

In the example, r is 5 and the length scale is probably between 2.5 and 6.5. The method takes L = 5 + 2 × 6.5 = 18. Then
2 × 18 / 2.5 = 14.4, so m is 15. Each function adds a parameter, so the method throws `ArgumentOutOfRangeException` if it
needs more than 1,000. Set `maximumCount` to change that limit.

After the fit, check the draws of the length scale against the basis. `GetLengthScaleRange` gives the length scales at
which the error is at most 0.5% of the variance: from 2 L / m to (L − r) / 2. In the example that is 2.4 to 6.5. It also
works for a basis that you made with the constructor, and it takes the same `accuracy`.

```csharp
var (shortest, longest) = basis.GetLengthScaleRange(smallestInput: 0, largestInput: 10);
var outside = fit["length"].Probability(value => value < shortest || value > longest);
```

```fsharp
let struct (shortest, longest) = basis.GetLengthScaleRange(smallestInput = 0., largestInput = 10.)
let outside = fit["length"].Probability(fun value -> value < shortest || value > longest)
```

`outside` is the posterior probability of a length scale outside that range. A fit does not check it, because the model
does not know the inputs of later predictions, and the length scale can be a calculation. The prior alone puts about 5%
outside, so data that say little about the length scale leave a similar amount. If the probability is more than you
accept, choose the basis again with a wider range of length scales, and fit again.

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
[any update](Updates.md). Retain `trend.coefficients` to use the curve after the update.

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

To [predict with the model](Saved-draws.md) instead, declare it again with the same basis, and keep `trend.z`,
`trend.coefficients` and the other parameters. The model calculates the coefficients again and compares them with the
file. That finds a changed formula, such as a standard deviation in place of the variance. The inputs can differ,
because the coefficients do not depend on them.

[conditioning]: ../docs/gaussian-processes.md#exact-conditioning
[curve-tests]: test/Axiotypic.Statistics.Bayesian.Tests/GaussianProcessTests.cs
[basis]: ../numerics/src/Axiotypic.Statistics.GaussianProcesses/HilbertSpaceBasis.cs
