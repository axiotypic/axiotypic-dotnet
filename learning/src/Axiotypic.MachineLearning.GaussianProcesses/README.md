# Axiotypic.MachineLearning.GaussianProcesses

Gaussian process regression predicts a number from one or more features, and says how uncertain each prediction is. You
choose a kernel, which says how strongly the values at two inputs vary together. Each prediction is a weighted sum of the
training responses, and the kernel sets the weights. With most kernels, the uncertainty grows as the new input moves away
from the training rows.

This package fits the exact model on the CPU with .NET 11. Kernels come from
[Axiotypic.Statistics.GaussianProcesses](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.GaussianProcesses/README.md).
The model works in the pipelines and the cross-validation of
[Axiotypic.MachineLearning](https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning/README.md).
NuGet installs both with this package. If you also reference them yourself, use the [same
version](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/versioning.md#one-version) for every Axiotypic
package.

It works in trimmed programs and with Native AOT.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

**A fitted model keeps its training data, and it cannot be saved yet.** [Training data and saving](#training-data-and-saving)
says what that means for you.

## Fit and predict in C#

Run [GaussianProcess](https://github.com/axiotypic/axiotypic-dotnet/tree/main/learning/samples/GaussianProcess)
to check the mean and both variances.

```csharp
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Statistics.GaussianProcesses;
using System.Numerics.Tensors;

var x = Tensor.Create(new double[] { -1, 0, 1 }, [3, 1]);
double[] y = [1, 4, 4];
var query = Tensor.Create(new double[] { 2 }, [1, 1]);

var kernel = Kernels.Constant(variance: 1) + Kernels.Linear(variance: 1);
var model = GaussianProcessRegressors.Exact(kernel, noiseVariance: 1).Fit(x, y);

double mean = model.Predict(query)[0];                          // 4.25
double latent = model.PredictLatent(query).Variance[0];         // 19/12, about 1.583
double observed = model.PredictObservations(query).Variance[0]; // 31/12, about 2.583
```

## Fit and predict in F#

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning.GaussianProcesses
open Axiotypic.Statistics.GaussianProcesses

let column (data: double[]) =
    Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

let x = column [| -1.; 0.; 1. |]
let y = [| 1.; 4.; 4. |]
let query = column [| 2. |]

let kernel = Kernels.Constant(variance = 1.) + Kernels.Linear(variance = 1.)
let model = GaussianProcessRegressors.Exact(kernel, noiseVariance = 1.).Fit(x, y)

let mean = model.Predict(query)[0] // 4.25
let latent = model.PredictLatent(query).Variance[0] // 19/12, about 1.583
let observed = model.PredictObservations(query).Variance[0] // 31/12, about 2.583
```

## Choose a prediction

| Method | Returns for each query row |
| --- | --- |
| `Predict`, `PredictInto` | The mean only. This is the fastest. |
| `PredictLatent` | The mean, and the variance of the underlying curve |
| `PredictObservations` | The mean, and the variance of a new measurement: the curve and its noise |
| `PredictLatentInto`, `PredictObservationsInto` | The same means and variances, written into your own buffers |
| `PredictJointLatent` | The mean, and the covariance of the curve between every pair of queries |

Use `PredictLatent` to ask where the curve is, and `PredictObservations` to ask what the next measurement could be. Use
`PredictJointLatent` for a difference, a sum or an average over several inputs, because the errors at nearby inputs are
related. It needs memory for the square of the number of queries.

The `Into` methods suit many small batches, because you can use the same two buffers again. They also accept one part of
a larger matrix. Give each buffer one element per query row, and keep it apart from the features and the other buffer.
The methods return the number of variances that rounding took just below zero. Those become zero.

```csharp
double[] means = new double[1];
double[] variances = new double[1];
model.PredictLatentInto(query, means, variances); // 4.25 and 19/12
```

In F#, pass the address of a view of the features. Create the view inside a function, because F# does not allow one at
the top level.

```fsharp
let means = Array.zeroCreate<float> 1
let variances = Array.zeroCreate<float> 1

let predictInto () =
    let view = query.AsReadOnlyTensorSpan()
    model.PredictLatentInto(&view, means, variances)

predictInto () |> ignore // 4.25 and 19/12
```

Every variance is a variance, not a standard deviation. Take the square root for a standard deviation. Also square a
standard deviation before you pass it as `noiseVariance`.

## Add an uncertain trend

A Gaussian process returns to its prior mean away from the data. If the responses follow a line, describe the line with
a `LinearTrend`. You give a prior mean and a prior variance for the intercept and for one slope per feature. The kernel
then describes only what is left around the line. The fit updates the coefficients, and every variance includes what is
still unknown about them.

This example has three measurements at 10, 20 and 30 and little prior knowledge of the line. It predicts at 10.1, close
to a measurement, and at 15, halfway between two.

```csharp
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Statistics.GaussianProcesses;
using System.Numerics.Tensors;

var sites = Tensor.Create(new double[] { 10, 20, 30 }, [3, 1]);
double[] readings = [6.09, 8.81, 10.66];
var newSites = Tensor.Create(new double[] { 10.1, 15 }, [2, 1]);

// The intercept comes first. A variance of 10,000 is a standard deviation of 100.
var trend = LinearTrend.Independent(means: [0, 0], variances: [10_000, 10_000]);
var around = Kernels.Exponential(variance: 3, lengthScale: 10);
var line = GaussianProcessRegressors.Exact(around, noiseVariance: 0, trend).Fit(sites, readings);

var values = line.PredictLatent(newSites);
// Means 6.117 and 7.437. Variances 0.0593 and 1.410.
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning.GaussianProcesses
open Axiotypic.Statistics.GaussianProcesses

let column (data: double[]) =
    Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

let sites = column [| 10.; 20.; 30. |]
let readings = [| 6.09; 8.81; 10.66 |]
let newSites = column [| 10.1; 15. |]

// The intercept comes first. A variance of 10,000 is a standard deviation of 100.
let priorMeans = [| 0.; 0. |]
let priorVariances = [| 10_000.; 10_000. |]
let trend = LinearTrend.Independent(priorMeans, priorVariances)
let around = Kernels.Exponential(variance = 3., lengthScale = 10.)

let line =
    GaussianProcessRegressors.Exact(around, noiseVariance = 0., trend = trend).Fit(sites, readings)

let values = line.PredictLatent(newSites)
// Means 6.117 and 7.437. Variances 0.0593 and 1.410.
```

- **A known mean.** Give a coefficient the variance zero. `LinearTrend.Independent([2, 0, 0], [0, 0, 0])` is a constant
  mean of 2 for rows with two features.
- **Correlated coefficients.** Use `LinearTrend.Correlated` with a covariance matrix, for example the result of an
  earlier analysis.
- **Finite variances only.** The prior must be a proper distribution. A very large variance has almost the same effect
  as no prior knowledge. The likelihood still depends on it, so do not use the likelihood to compare models whose trends
  have different priors.
- **Units.** The coefficients refer to the features that the model is fitted to. After `Transforms.Standardize`, a slope
  is the change for one standard deviation of its feature.

`model.Kernel` stays the kernel that you passed, and `model.Trend` holds the prior.

## Use different kernels for space and time

Multiply a kernel in space by one in time, and give each its own columns with `OnColumns`. A measurement then informs
another only if the two are close in both. The curve may be measured at any places and times. It does not need a complete
grid.

This example has three wells. One was not measured on day 2. It predicts that missing value, and the same well on day 4.

```csharp
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Statistics.GaussianProcesses;
using System.Numerics.Tensors;

// The order of the columns in every matrix.
string[] order = ["east", "north", "day"];
var spaceTime = Kernels.Exponential(variance: 2, lengthScale: 5).OnColumns(["east", "north"], order)
    * Kernels.Exponential(variance: 1, lengthScale: 3).OnColumns(["day"], order);

var visits = Tensor.Create(new double[] { 0, 0, 1, 3, 4, 1, 6, 0, 1, 0, 0, 2, 6, 0, 2 }, [5, 3]);
double[] levels = [1.2, 0.4, -0.3, 1.5, 0.1];
var wanted = Tensor.Create(new double[] { 3, 4, 2, 3, 4, 4 }, [2, 3]);

var wells = GaussianProcessRegressors.Exact(spaceTime, noiseVariance: 0.1).Fit(visits, levels);
var level = wells.PredictLatent(wanted);
// Means 0.527 and 0.271. Variances 0.840 and 1.694, because day 4 is further from the data.
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning.GaussianProcesses
open Axiotypic.Statistics.GaussianProcesses

let rowsOf (data: double[]) =
    Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length / 3n; 3n |]))

// The order of the columns in every matrix.
let order = [| "east"; "north"; "day" |]
let position = [| "east"; "north" |]
let day = [| "day" |]

let spaceTime =
    Kernels.Exponential(variance = 2., lengthScale = 5.).OnColumns(position, order)
    * Kernels.Exponential(variance = 1., lengthScale = 3.).OnColumns(day, order)

let visits = rowsOf [| 0.; 0.; 1.; 3.; 4.; 1.; 6.; 0.; 1.; 0.; 0.; 2.; 6.; 0.; 2. |]
let levels = [| 1.2; 0.4; -0.3; 1.5; 0.1 |]
let wanted = rowsOf [| 3.; 4.; 2.; 3.; 4.; 4. |]

let wells = GaussianProcessRegressors.Exact(spaceTime, noiseVariance = 0.1).Fit(visits, levels)
let level = wells.PredictLatent(wanted)
// Means 0.527 and 0.271. Variances 0.840 and 1.694, because day 4 is further from the data.
```

The [kernel package](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.GaussianProcesses/README.md#give-each-feature-its-own-kernel)
says which columns it rejects. A product assumes that the pattern in time has the same shape at every place. It cannot
describe something that moves from one place to the next.

[Emulator](https://github.com/axiotypic/axiotypic-dotnet/tree/main/learning/samples/Emulator) uses such a product to stand
in for a slow simulator. It checks the predictions at new settings and at new times, and then learns a growth rate from
measurements.

## Average over an unknown variance and length scale

`GaussianProcessRegressors.Exact` treats its variances and length scale as known, so its intervals are too narrow when
you had to guess them. `GaussianProcessRegressors.UnknownScale` allows for two unknowns:

- **One overall variance.** You give the kernel and the noise as multiples of it, and a prior for it. The model averages
  over every value of that variance exactly. The predictions become Student t distributions, which have wider tails than
  the normal distribution.
- **A choice between kernels.** You list a few, for example one per length scale, with a prior probability for each. The
  training data then weight them. This is an average, not a search for the best one.

This example has six measurements, as differences from a known average. It predicts at 4, between two measurements, and
at 12, beyond the last one.

```csharp
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.GaussianProcesses;
using System.Numerics.Tensors;

var places = Tensor.Create(new double[] { 1, 2, 3, 5, 8, 9 }, [6, 1]);
double[] differences = [0.8, 1.1, 0.3, -1.2, -0.4, 0.2];
var newPlaces = Tensor.Create(new double[] { 4, 12 }, [2, 1]);

// Each kernel has variance 1, so the overall variance is the variance of the curve. The noise has a tenth of it.
double[] lengthScales = [1, 3, 10];
Kernel[] candidates = [.. lengthScales.Select(length => Kernels.Exponential(variance: 1, lengthScale: length))];

// About as much knowledge as four earlier residuals with a mean square of 1.
var prior = new VarianceScalePrior(degreesOfFreedom: 4, scale: 1);
var averaged = GaussianProcessRegressors
    .UnknownScale(candidates, priorMasses: [1, 1, 1], relativeNoiseVariance: 0.1, prior)
    .Fit(places, differences);

double[] masses = [.. averaged.Candidates.Select(candidate => candidate.PosteriorMass)];
// 0.381, 0.427 and 0.192

var curve = averaged.PredictLatent(newPlaces);
var (lower, upper) = curve.GetInterval(query: 0, level: 0.9);
// The mean is -0.299, and the interval runs from -1.384 to 0.798.

// Each draw gives one value per place, with one kernel and one variance for both.
var draws = averaged.PredictJointLatent(newPlaces).Sample(count: 10_000, new Philox(1));
double share = Enumerable.Range(0, draws.Count).Average(i => draws.Draw(i)[1] > draws.Draw(i)[0] ? 1.0 : 0.0);
// About 0.62, the probability that the value at 12 is above the value at 4.
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning.GaussianProcesses
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.GaussianProcesses

let column (data: double[]) =
    Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

let places = column [| 1.; 2.; 3.; 5.; 8.; 9. |]
let differences = [| 0.8; 1.1; 0.3; -1.2; -0.4; 0.2 |]
let newPlaces = column [| 4.; 12. |]

// Each kernel has variance 1, so the overall variance is the variance of the curve. The noise has a tenth of it.
let candidates =
    [| 1.; 3.; 10. |]
    |> Array.map (fun length -> Kernels.Exponential(variance = 1., lengthScale = length))

// About as much knowledge as four earlier residuals with a mean square of 1.
let prior = VarianceScalePrior(degreesOfFreedom = 4., scale = 1.)
let equal = [| 1.; 1.; 1. |]

let averaged =
    GaussianProcessRegressors
        .UnknownScale(candidates, equal, relativeNoiseVariance = 0.1, scale = prior)
        .Fit(places, differences)

let masses = averaged.Candidates |> Seq.map _.PosteriorMass |> Seq.toArray
// 0.381, 0.427 and 0.192

let curve = averaged.PredictLatent(newPlaces)
let struct (lower, upper) = curve.GetInterval(query = 0, level = 0.9)
// The mean is -0.299, and the interval runs from -1.384 to 0.798.

// Each draw gives one value per place, with one kernel and one variance for both.
let draws = averaged.PredictJointLatent(newPlaces).Sample(10_000, Philox(1UL))

let share =
    Seq.init draws.Count (fun i -> if draws.Draw(i)[1] > draws.Draw(i)[0] then 1. else 0.)
    |> Seq.average
// About 0.62, the probability that the value at 12 is above the value at 4.
```

**What scales together.** The overall variance multiplies the kernel, the noise and the covariance of a trend's
coefficients. So `relativeNoiseVariance: 0.1` always means noise with a tenth of the curve's variance, whatever that
turns out to be. The prior mean of a trend does not scale. If you know the noise variance itself, this model does not
suit it.

**The prior matters with few data.** This table changes the prior in the example, which has six measurements. The mean
at 4 stays between -0.302 and -0.293. The width of the 90% interval changes much more.

| Prior degrees of freedom | Prior scale | Width of the interval at 4 | Probability of length scale 10 |
| ---: | ---: | ---: | ---: |
| 4 | 0.25 | 1.81 | 0.07 |
| 4 | 1 | 2.18 | 0.19 |
| 4 | 4 | 2.94 | 0.49 |
| 1 | 1 | 2.14 | 0.18 |
| 100 | 1 | 2.23 | 0.20 |

Run your own model with a few priors before you rely on an interval. Also check the list of kernels. The average covers
only the kernels that you list, and a longer list costs one exact fit each.

**Choose what to read.** `PredictLatent` and `PredictObservations` return a distribution for each query, with `Mean`,
`Variance`, `CumulativeProbability`, `Quantile` and `GetInterval`. `PredictJointLatent` and `PredictJointObservations`
return the covariance between queries and whole draws. Use a joint draw for any quantity that combines queries. For new
measurements, call `PredictJointObservations` instead of adding noise to latent draws, because the noise shares the
unknown variance.

**Without a variance.** The degrees of freedom are the prior's plus the number of training rows. With two or fewer, a
Student t distribution has no finite variance. `Variance` is then infinite and `Covariance` throws
`InvalidOperationException`. Quantiles and draws still work.

## Cancel a prediction

Pass a `CancellationToken` as the last argument to any of the prediction methods above. Use the fitted
`ExactGaussianProcessModel` directly. The base `RegressionModel` and a pipeline do not expose these overloads.
The call runs on the calling thread. For example, to stop a prediction after a timeout in C#:

```csharp
using var stop = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(2));
var prediction = model.PredictLatent(query, cancellationToken: stop.Token);
```

In F#, you can pass the token to a method that writes into your buffers.

```fsharp
let predictWithTimeout () =
    use stop = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(2.))
    let view = query.AsReadOnlyTensorSpan()
    model.PredictLatentInto(&view, means, variances, stop.Token)
```

The model checks the token between blocks of queries, between pairs in a joint prediction and during the
high-precision corrections that even one query can need. A kernel call or a linear solve in progress can finish
before the next check. The timeout requests cancellation. It does not set a strict time limit.

When a check detects cancellation, the call throws `OperationCanceledException` with your token. If the token
was already canceled on entry, the buffers stay unchanged. Once work starts, an `Into` method can write part of
any buffer. Discard its contents and fill it again before reading it. Other calls can still use the fitted model,
and a retry can reuse training covariances that the canceled call finished computing.

## What the model assumes

- **Fixed parameters.** You supply the kernel variances, the length scale and the noise variance. The package does not
  estimate them. `LogMarginalLikelihood` is the log probability density of the training responses, so you can compare
  settings on the same rows. The variances of an exact fit do not include any uncertainty about the settings.
  [UnknownScale](#average-over-an-unknown-variance-and-length-scale) includes it for the overall variance and a short
  list of kernels.
- **A prior mean of zero, unless you add a trend.** Far from the training rows, a squared exponential or exponential
  kernel predicts zero. [Add a trend](#add-an-uncertain-trend) to change that. With one intercept variance and the same
  variance for each slope, a constant plus a linear kernel gives the same model.
- **Equal, independent noise.** Every observation has the same noise variance. Zero asks for a curve through every point.
- **Feature scaling.** Each distance-based kernel uses one length scale across its features. Put features on a common
  scale first, for example with a pipeline, or [give each kernel its own
  columns](#use-different-kernels-for-space-and-time).

```csharp
using Axiotypic.MachineLearning;

var pipeline = Pipeline.Start(Transforms.Standardize())
    .Then(GaussianProcessRegressors.Exact(kernel, noiseVariance: 1))
    .Fit(x, y);
double fromPipeline = pipeline.Predict(query)[0];

// The model inside a pipeline takes standardized rows.
var standardized = pipeline.Standardizer.Transform(query);
double variance = pipeline.Model.PredictLatent(standardized).Variance[0];
```

```fsharp
open Axiotypic.MachineLearning

let pipeline =
    Pipeline
        .Start(Transforms.Standardize())
        .Then(GaussianProcessRegressors.Exact(kernel, noiseVariance = 1.))
        .Fit(x, y)

let fromPipeline = pipeline.Predict(query)[0]

// The model inside a pipeline takes standardized rows.
let standardized = pipeline.Standardizer.Transform(query)
let variance = pipeline.Model.PredictLatent(standardized).Variance[0]
```

## Training data and saving

A fitted model holds a copy of every training row and response for as long as the model lives. It needs them to predict.
Treat a model in memory as you treat the data that it was fitted to.

No file format covers the model yet. `Save` on a pipeline that holds one throws `NotSupportedException` and writes
nothing. To predict in another program, keep the training data and the parameters there, and fit again.

## Size, time and errors

For n training rows, a fit takes time in proportion to n³ and memory in proportion to n². At 10,000 rows, one matrix
of doubles takes about 763 MiB, and a fit needs two. `GaussianProcessRegressors.EstimateExactFitBytes` estimates the
memory before you start.

Little noise makes the matrix close to singular, which means that rounding errors grow. The model then recalculates the
affected results at higher precision. With noise below about 10⁻⁸ of the kernel variance, the fit needs this too. In one
test, such a fit took 2.5 seconds with 300 rows and 32 seconds with 1,000. The model keeps up to 64 MiB of intermediate
values, so later predictions can take less time. The [guide][conditioning] says when this happens, and the
[measurements][timings] show the cost.

`Fit` adds nothing to the diagonal except your noise. It throws `InvalidOperationException` if the matrix is singular to
working precision, for example with a repeated row and no noise. It also throws if positive noise is too small relative
to any diagonal entry of the training covariance. With a linear kernel, those entries grow with the square of the
features, so a change of units can matter. The "Noise" paragraph of the [guide][conditioning] gives the threshold.

A result outside the range of a `double` throws `OverflowException`. `PredictLatent`, `PredictObservations` and
`PredictJointLatent` calculate the prior variance of each query row first. They can throw where the prediction itself is
finite and `Predict` succeeds.

Several threads can predict from one model at the same time.

[conditioning]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/gaussian-processes.md#exact-conditioning
[timings]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/benchmarks/Learning-performance.md#little-noise
