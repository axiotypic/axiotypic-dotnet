# Axiotypic.MachineLearning.GaussianProcesses

Gaussian process regression predicts a number from one or more features and estimates the uncertainty in that
prediction. Imagine measuring a curve with a noisy instrument. You might want to know the height of the curve,
the next reading on the instrument, or how much the curve rises between two points. These questions call for
different measures of uncertainty.

A Gaussian process models the unknown function behind the measurements. Its values at any finite set of inputs
have a joint normal distribution. A **kernel** gives the covariance between two function values before fitting.
Covariance describes how the values tend to vary together. The kernel, training inputs and noise variance
determine how much weight each training response gets in a prediction.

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

## Fit a straight line

The examples use three measurements, one per row. The feature matrix has three rows and one column, and the
response at index `i` belongs to row `i`. The two kernel terms describe a line `f(x) = a + b x`. The constant term
gives the intercept `a` a variance of 1 and the linear term gives the slope `b` a variance of 1. Before fitting,
both have mean zero and are independent. Each measurement adds independent noise with mean zero and variance 1.

At `x = 2` the fitted line has mean 4.25. The **latent** variance describes how uncertain we are about the
height of the line. A new measurement has the same expected value and one extra unit of variance from the
instrument. Run [GaussianProcess](https://github.com/axiotypic/axiotypic-dotnet/tree/main/learning/samples/GaussianProcess)
to check all three numbers.

### Fit and predict in C#

```csharp
using System;
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Statistics.GaussianProcesses;

var x = Tensor.Create(new double[] { -1, 0, 1 }, [3, 1]);
double[] y = [1, 4, 4];
var query = Tensor.Create(new double[] { 2 }, [1, 1]);

var kernel = Kernels.Constant(variance: 1) + Kernels.Linear(variance: 1);
var model = GaussianProcessRegressors.Exact(kernel, noiseVariance: 1).Fit(x, y);

double mean = model.Predict(query)[0];                          // 4.25
double latent = model.PredictLatent(query).Variance[0];         // 19/12, about 1.583
double observed = model.PredictObservations(query).Variance[0]; // 31/12, about 2.583
```

### Fit and predict in F#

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

| Question | Method | Result |
| --- | --- | --- |
| What value do I expect? | `Predict` | One mean per row |
| How uncertain is the function? | `PredictLatent` | Mean and variance of the function at each input |
| What might I measure next? | `PredictObservations` | Mean and variance including fresh measurement noise |
| How do the function values vary together? | `PredictJointLatent` | All means and the covariance of every pair of function values |

Use the same feature columns, order and units as in training. The results follow query order. Take the square root
of a variance to get a standard deviation in the original units. For the line at 2, the standard deviation is about
1.26 for the function and 1.61 for another measurement.

### How uncertain is the change?

The code below continues the examples above. To estimate the rise from 1 to 2, subtract the two predicted means.
The intercept cancels, leaving just the slope. Adding the two variances would count uncertainty about the
intercept twice and miss the fact that both heights depend on the same slope.

`PredictJointLatent` gives a matrix `C`. Its diagonal entries are the individual variances. Entry `C[0, 1]` is
the covariance between the two function values. Subtract twice that covariance to find the variance of the change.

```csharp
var pair = Tensor.Create(new double[] { 1, 2 }, [2, 1]);
var joint = model.PredictJointLatent(pair);
var c = joint.Covariance;
double change = joint.Mean[1] - joint.Mean[0];           // 1
double changeVariance = c[0, 0] + c[1, 1] - 2 * c[0, 1]; // 1/3
```

```fsharp
let pair = column [| 1.; 2. |]
let joint = model.PredictJointLatent(pair)
let change = joint.Mean[1] - joint.Mean[0] // 1

let varianceOfChange () =
    let c = joint.Covariance
    c[[| 0n; 0n |]] + c[[| 1n; 1n |]] - 2. * c[[| 0n; 1n |]]

let changeVariance = varianceOfChange () // 1/3
```

Here the calculation is `7/12 + 19/12 − 2 × 11/12 = 1/3`. For a difference between two **new measurements**,
the two independent errors add two more units of variance. The variance of that difference is `7/3`.

### Reuse output buffers

For repeated predictions, `PredictInto` writes just the means to one buffer and returns `void`.
`PredictLatentInto` and `PredictObservationsInto` each fill two buffers. Sometimes rounding produces a slightly
negative function variance. The model sets it to zero before adding any new measurement noise. Both methods
return the number of these corrections. The result objects from `PredictLatent`, `PredictObservations` and
`PredictJointLatent` report this count in `ClampedVarianceCount`.

You can pass a view of part of a larger input matrix. Give each buffer exactly one element per query row and
keep it separate from the input and the other buffer.

```csharp
double[] means = new double[1];
double[] variances = new double[1];
int corrected = model.PredictLatentInto(query, means, variances);
// means[0] is 4.25, variances[0] is 19/12 and corrected is 0.
```

In F#, pass the address of a view of the features. Create the view inside a function, because F# does not allow one at
the top level.

```fsharp
let means = Array.zeroCreate<float> 1
let variances = Array.zeroCreate<float> 1

let predictInto () =
    let view = query.AsReadOnlyTensorSpan()
    model.PredictLatentInto(&view, means, variances)

let corrected = predictInto ()
// means[0] is 4.25, variances[0] is 19/12 and corrected is 0.
```

If the input or buffer is invalid, the call throws `ArgumentException` without writing results. If a calculation
fails after prediction starts, discard the partial results.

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

Pass a `CancellationToken` as the last argument to a prediction method on the fitted `ExactGaussianProcessModel` or
`UnknownScaleGaussianProcessModel`. The base `RegressionModel` and a pipeline do not expose these overloads. The call
runs on the calling thread. In C#, request cancellation after two seconds.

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

predictWithTimeout () |> ignore
```

Each exact fit checks the token between blocks of queries, between pairs in a joint prediction and during the
high-precision corrections that even one query can need. A kernel call or a linear solve in progress can finish
before the next check. The timeout requests cancellation. It does not set a strict time limit.

With an unknown scale, `PredictJointLatent` and `PredictJointObservations` also check after each kernel and before
allocating or copying a covariance matrix. A copy in progress can finish. The model checks every 64 diagonal entries
when adding observation noise, every 64 means and every 64 pairs when combining covariances. It counts pairs across
rows, including the diagonal, so even a long row has checks. Both methods check again before returning, even with
two or fewer degrees of freedom. Cancellation yields no partial prediction and leaves earlier predictions usable.

When a check detects cancellation, the call throws `OperationCanceledException` with your token. If the token
was already canceled on entry, the buffers stay unchanged. Once work starts, an `Into` method can write part of
any buffer. Discard its contents and fill it again before reading it. Other calls can still use the fitted model,
and a retry can reuse training covariances that the canceled call finished computing.

## What the model assumes

- **Fixed parameters.** You choose the kernel and the noise variance. For a noise standard deviation of 0.5,
  pass `noiseVariance: 0.25`. An exact fit keeps these settings fixed, and its variances assume you know them.
  [UnknownScale](#average-over-an-unknown-variance-and-length-scale) includes the uncertainty about the overall
  variance and a short list of kernels.
- **A prior mean of zero, unless you add a trend.** Before seeing data, the expected function value is zero. With a
  squared exponential or exponential kernel alone, predictions tend back toward zero far from all training rows.
  [Add a trend](#add-an-uncertain-trend) for a known baseline or an uncertain line. A constant kernel models an
  uncertain offset with prior mean zero, as in the line example.
- **Independent Gaussian noise.** Errors have mean zero and the same variance in every row. With zero noise, the
  function must pass through the training points. Some data and kernels make such a fit impossible.
- **Feature units.** Each squared exponential or exponential term uses one length scale across the columns that it
  uses. A feature with a much wider range can dominate distances. A pipeline can standardize the columns before
  fitting, or you can [give each kernel its own columns](#use-different-kernels-for-space-and-time).

### Standardize the inputs

The pipeline transforms raw inputs for `Predict`. To get variances from its fitted model, use the pipeline's
fitted standardizer on the query first. These examples reuse the training data and kernel from the straight line.

```csharp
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

## How fitting and prediction work

An **exact** fit uses the full covariance matrix of the training responses. For n rows, let `K[i, j]` be
the kernel evaluated at rows i and j. Add the noise variance to every diagonal entry to get the matrix `A`.
Noise contributes only to the diagonal because the errors in different measurements are independent.

The fit solves `Aα = y` for coefficients `α`, where `y` holds the responses. At a new input x, let `b` be the vector of
kernel values between x and the training rows. The predicted mean is the dot product `bᵀα`. To get the function
variance, subtract `bᵀA⁻¹b` from the prior variance `k(x, x)`. The amount subtracted measures the reduction
in uncertainty from seeing the data. The model reuses a triangular factor of A to solve these systems.

Take one measurement of 3 with prior variance 2 and noise variance 1. At that input, `A = 2 + 1 = 3` and `b = 2`.
The mean is `2 × 3 / 3 = 2`, partway from the prior mean of zero to the measurement. The function variance
is `2 − 2² / 3 = 2/3`. A new measurement has variance `2/3 + 1 = 5/3`.

A trend changes two things. The kernel values include the covariance from its uncertain coefficients. The vector `y`
holds the responses less the prior mean, and the prediction adds the prior mean at x back.

`LogMarginalLikelihood` measures how well the chosen settings explain the training responses. The model averages
their joint probability density over possible function values, then takes the natural logarithm. Larger values
indicate higher density. Compare settings on the same data in the same units. For the derivation, see chapter 2
of [Gaussian Processes for Machine Learning](https://gaussianprocess.org/gpml/chapters/RW2.pdf) by Rasmussen and Williams.

## Size, time and errors

For a fixed number of features, factoring the full matrix takes time proportional to n³ and storage proportional
to n². At 10,000 rows, one matrix of doubles takes about 763 MiB, and a fit needs two.
`GaussianProcessRegressors.EstimateExactFitBytes` estimates the main arrays, excluding temporary calculations
and the caller's data. A joint prediction for q queries needs a q × q covariance matrix and a q × n workspace.

With little noise and nearly identical rows, small rounding errors can have a large effect. Fitting and
prediction can then require extra work at higher precision. The model can reuse high-precision training
covariances across calls with a cache budget of 64 MiB. The [guide][conditioning] explains the checks, and
the [benchmarks][timings] show how much the first and later predictions can cost.

`Fit` adds only the supplied noise variance to the diagonal. It throws `InvalidOperationException` if the
matrix is singular to working precision, for example with a repeated row and no noise. It also rejects
positive noise too small to resolve relative to any training diagonal entry. With a linear kernel, those
entries depend on the squared feature values, so changing units can affect the check.

A result outside the range of a `double` throws `OverflowException`. Methods that report uncertainty need the
prior variances or covariances too. These can overflow even when the final answers are finite and a call to
`Predict` alone succeeds.

Several threads can predict from one model at the same time.

[conditioning]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/gaussian-processes.md#exact-conditioning
[timings]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/benchmarks/Learning-performance.md#little-noise
