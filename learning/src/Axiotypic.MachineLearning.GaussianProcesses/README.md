# Axiotypic.MachineLearning.GaussianProcesses

Gaussian process regression predicts a number from one or more features and estimates the uncertainty in that
prediction. Imagine measuring a curve with a noisy instrument. You might want to know the height of the curve, the next
reading on the instrument, or how much the curve rises between two points. These questions call for different measures
of uncertainty. A **query** is a row of feature values where you want a prediction. A **prior** describes what you
assume before seeing the training responses. A **posterior** updates that description using the responses.

A Gaussian process models the unknown function behind the measurements. For a fixed model, its values at any
finite set of inputs have a joint normal distribution. A **kernel** gives the covariance between two function values
before fitting. Positive covariance means that when one value is above its mean, the other tends to be above its
own mean too. An uncertain trend can add further covariance.

| What do you know before fitting? | Where to start |
| --- | --- |
| A kernel and the measurement noise variance | [Fit with fixed settings](#fit-a-straight-line) |
| A baseline or a slope, possibly uncertain | [Specify a trend](#add-an-uncertain-trend) |
| Everything except the length scale | [Estimate the length scale](#estimate-the-length-scale) |
| Variance ratios only | [Average over the scale](#average-over-an-unknown-variance-and-length-scale) |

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

### Check the line by hand

The training inputs sum to zero and the two coefficients have independent priors. In this example we can
update them separately. For the intercept, the prior mean of zero has the weight of one response. The posterior mean is
`(0 + 1 + 4 + 4) / (1 + 3) = 2.25` and the variance is `1 / (1 + 3) = 1/4`.

For the slope, multiply each input by its response and sum the products. Divide by the prior weight of one plus
the sum of the squared inputs. This gives `(−1 × 1 + 0 × 4 + 1 × 4) / (1 + 1 + 0 + 1) = 1`. The variance is
`1 / 3`. These weights use the unit prior and noise variances in this example.

At 2, the mean is `2.25 + 2 × 1 = 4.25`. Multiplying the slope by 2 multiplies its variance by 4. The intercept
and slope are independent here, so the variance of the height is `1/4 + 4 × 1/3 = 19/12`.

## Choose a prediction

| Question | Method | Result |
| --- | --- | --- |
| What value do I expect? | `Predict` | One mean per row |
| How uncertain is the function? | `PredictLatent` | Mean and variance of the function at each input |
| What might I measure next? | `PredictObservations` | Mean and variance including fresh measurement noise |
| How do the function values vary together? | `PredictJointLatent` | The joint distribution across the query rows |

These methods work with either model. `UnknownScale` also offers `PredictJointObservations` for new noisy readings.
Use the same feature columns, order and units as in training. The results follow query order. Take the square root
of a variance to get a standard deviation in the original units. For the line at 2, the standard deviation is about
1.26 for the function and 1.61 for another measurement.

### Find an interval for a new reading

Continue the straight-line example in your language. For a normal distribution, about 95% of the probability
lies within 1.96 standard deviations of the mean. Use the observation variance to predict a reading, or the
latent variance for the underlying height.

```csharp
double halfWidth = 1.96 * Math.Sqrt(observed);
Console.WriteLine($"{mean - halfWidth:F2} to {mean + halfWidth:F2}"); // 1.10 to 7.40
```

```fsharp
let halfWidth = 1.96 * sqrt observed
printfn "%.2f to %.2f" (mean - halfWidth) (mean + halfWidth) // 1.10 to 7.40
```

This probability is for one reading at one input, given the data and fixed settings. Separate intervals at many
inputs do not give the same guarantee for a whole curve. For the Student t predictions from `UnknownScale`, use
`GetInterval` as shown [below](#read-a-predictive-interval).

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

For repeated predictions, `PredictInto` writes just the means to one buffer and returns `void`. The fixed model
also has `PredictLatentInto` and `PredictObservationsInto`, which each fill two buffers. Rounding can produce a
slightly negative function variance. The model sets it to zero before adding any new measurement noise. Both methods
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

With an exponential kernel alone, the covariance with every training row tends to zero far from the data.
Predictions then approach the prior mean. A constant or linear kernel can carry information much farther. The
straight-line model above keeps following the fitted line, even outside the training range.

Use `LinearTrend` to describe a baseline and one slope per feature. The kernel then describes the variation around
the trend. Predictions account for what the data tell you about the coefficients and what remains uncertain.

Start a new example with three measurements at 10, 20 and 30 and little prior knowledge of the line. Predict at
10.1, close to a measurement, and at 15, halfway between two.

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
- **Finite variances only.** Choose variances that reflect plausible coefficient sizes. A very large variance
  allows a wide range of coefficients and can make the fit numerically unstable. The marginal likelihood depends
  on the entire prior, even when changing the variance barely affects a prediction.
- **Units.** The coefficients refer to the features that the model is fitted to. After `Transforms.Standardize`, a slope
  is the change in the trend for a one-standard-deviation increase in that feature.

`model.Kernel` stays the kernel that you passed, and `model.Trend` holds the prior.

## Use different kernels for space and time

Multiply a spatial kernel by a time kernel and give each its own columns with `OnColumns`. In the example below,
the covariance falls as either distance or elapsed time grows. Neither exponential has a sharp cutoff. You can
use observations at irregular places and times.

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
explains the column rules. Here a distance of 5 and a time difference of 3 each multiply covariance by
`exp(−1)`. Together they give `2 × exp(−2) ≈ 0.271`. The product assumes the same pattern of correlation over
time at every location. It has no parameter for a time lag that changes with direction or distance.

[Emulator](https://github.com/axiotypic/axiotypic-dotnet/tree/main/learning/samples/Emulator) uses such a product to stand
in for a slow simulator. It checks the predictions at new settings and at new times, and then learns a growth rate from
measurements.

## Estimate the length scale

A length scale says how far apart two rows can be before their function values have little to do with each other. If you
do not know it, `GaussianProcessRegressors.EstimatedLengthScale` chooses one from the training data. It looks for the
length scale with the highest [log marginal likelihood](#how-fitting-and-prediction-work). You still choose the variance
of the kernel, the noise variance and any trend, and the fit leaves them alone.

Pass one squared exponential, Matérn or exponential kernel. The search starts at its length scale. In this example, the
readings follow a sine wave and the search moves from 1 hour to about 1.8 hours.

```csharp
using System;
using System.Linq;
using System.Numerics.Tensors;
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Statistics.GaussianProcesses;

double[] hours = [0, 1, 2, 3, 4, 5, 6, 7];
var times = Tensor.Create(hours, [8, 1]);
double[] readings = [.. hours.Select(Math.Sin)];

var start = Kernels.SquaredExponential(variance: 1, lengthScale: 1);
var wave = GaussianProcessRegressors.EstimatedLengthScale(start, noiseVariance: 0.01).Fit(times, readings);

var estimate = wave.LengthScaleEstimate!;
Console.WriteLine(estimate.Converged);                    // True
Console.WriteLine(estimate.LengthScale);                  // About 1.80 hours
Console.WriteLine(estimate.InitialLogMarginalLikelihood); // About -6.74
Console.WriteLine(estimate.LogMarginalLikelihood);        // About -3.90
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning.GaussianProcesses
open Axiotypic.Statistics.GaussianProcesses

let hours = [| 0. .. 7. |]
let times = Tensor.Create(hours, ReadOnlySpan [| 8n; 1n |])
let readings = Array.map sin hours

let start = Kernels.SquaredExponential(variance = 1., lengthScale = 1.)

let wave =
    GaussianProcessRegressors
        .EstimatedLengthScale(start, noiseVariance = 0.01)
        .Fit(times, readings)

let estimate = nonNull wave.LengthScaleEstimate
Console.WriteLine(estimate.Converged)                    // True
Console.WriteLine(estimate.LengthScale)                  // About 1.80 hours
Console.WriteLine(estimate.InitialLogMarginalLikelihood) // About -6.74
Console.WriteLine(estimate.LogMarginalLikelihood)        // About -3.90
```

The result is an ordinary fitted model. It gives the same predictions as `GaussianProcessRegressors.Exact` with the
length scale that the search found. For a model from `Exact`, `LengthScaleEstimate` is null.

### Check the search

`LengthScaleEstimate` reports what the search did.

| Property | Meaning |
| --- | --- |
| `InitialLengthScale`, `LengthScale` | The start and the result, in the units of the features |
| `InitialLogMarginalLikelihood`, `LogMarginalLikelihood` | The value at each of them |
| `GradientNorm` | The size of the slope at the result, as the change in the log marginal likelihood per unit of the natural logarithm of the length scale |
| `Converged`, `Status` | Whether the slope met the tolerance, and why the search stopped |
| `Iterations` | The number of steps that the search accepted |
| `Factorizations` | The number of covariance matrices that the fit factored or tried to, including rejected trials. A second factorization of the same matrix at higher precision does not count |

**A search that fails does not throw.** The fit returns the model for the last length scale that it accepted, so check
`Converged`. To limit the work, pass `LbfgsOptions` with a smaller `MaxEvaluations` or a larger `GradientTolerance`.
With little or no noise, rounding can keep a search from meeting the default tolerance, even next to the peak. If
`GradientNorm` is small enough for your purpose, you can use the model.

**`Converged` only means that the slope is close to zero.** It does not say that you have the best length scale.

- The likelihood can have several peaks, and the search stops at one of them. Try more than one start, then keep the
  model with the highest `LogMarginalLikelihood`.
- The likelihood is flat where the length scale is far shorter or far longer than every distance between rows. A search
  that starts there stops at once, with zero `Iterations`. Start near the typical distance between rows, and compare the
  result with those distances.
- The best length scale can be extremely short or long. Equal responses favor an ever longer one. Responses with no
  pattern can favor a length scale so short that every row is independent.

**The intervals leave out the uncertainty about the length scale.** They treat the estimate as if you had known it, so
they can be too narrow with few rows. To include that uncertainty for a list of length scales, [average over
them](#average-over-an-unknown-variance-and-length-scale).

In a pipeline, the length scale is in the units that the earlier steps produce. After `Transforms.Standardize`, those are
standard deviations. In cross-validation each fold estimates its own length scale. To check every fold, call
`Validation.CrossValidateWithModels` and read `LengthScaleEstimate` from each of its `FoldModels`.

### Compare kernels

The [kernel guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.GaussianProcesses/README.md#choose-how-smooth-the-curves-are)
says when to choose each kernel. If that leaves you with several, estimate a length scale for each one and compare the
highest log marginal likelihoods. Use the same training data, kernel variance, noise variance and trend every time. This
example uses `times` and `readings` from above.

```csharp
(string Name, Kernel Start)[] choices =
[
    ("Squared exponential", Kernels.SquaredExponential(variance: 1, lengthScale: 1)),
    ("Matérn 5/2", Kernels.Matern52(variance: 1, lengthScale: 1)),
    ("Matérn 3/2", Kernels.Matern32(variance: 1, lengthScale: 1)),
    ("Exponential", Kernels.Exponential(variance: 1, lengthScale: 1)),
];
foreach (var choice in choices)
{
    var found = GaussianProcessRegressors.EstimatedLengthScale(choice.Start, noiseVariance: 0.01)
        .Fit(times, readings).LengthScaleEstimate!;
    Console.WriteLine($"{choice.Name}: {found.LengthScale:F2} hours, {found.LogMarginalLikelihood:F2}");
}
// Squared exponential: 1.80 hours, -3.90
// Matérn 5/2: 2.19 hours, -5.50
// Matérn 3/2: 2.37 hours, -6.31
// Exponential: 3.11 hours, -7.83
```

```fsharp
let choices =
    [ "Squared exponential", Kernels.SquaredExponential(variance = 1., lengthScale = 1.)
      "Matérn 5/2", Kernels.Matern52(variance = 1., lengthScale = 1.)
      "Matérn 3/2", Kernels.Matern32(variance = 1., lengthScale = 1.)
      "Exponential", Kernels.Exponential(variance = 1., lengthScale = 1.) ]

for name, kernel in choices do
    let model =
        GaussianProcessRegressors
            .EstimatedLengthScale(kernel, noiseVariance = 0.01)
            .Fit(times, readings)

    let found = nonNull model.LengthScaleEstimate
    printfn $"{name}: {found.LengthScale:F2} hours, {found.LogMarginalLikelihood:F2}"
// Squared exponential: 1.80 hours, -3.90
// Matérn 5/2: 2.19 hours, -5.50
// Matérn 3/2: 2.37 hours, -6.31
// Exponential: 3.11 hours, -7.83
```

The readings follow a sine wave, which is as smooth as the squared exponential kernel assumes, so that kernel has the
highest value. Each kernel has its own best length scale, because the same length scale means a different correlation in
each.

Check `Converged` for each one. Small differences do not settle the choice. With few rows, or rows far apart, the data
say little about smoothness. Use what you know about the quantity, and check predictions on rows that you left out.

## Average over an unknown variance and length scale

Intervals from `GaussianProcessRegressors.Exact` assume the kernel and noise settings you supplied. If you
estimated these settings from a small sample, the intervals leave out that source of uncertainty.
`GaussianProcessRegressors.UnknownScale` lets you describe two kinds of uncertainty.

- **One overall variance.** Supply a prior for a positive multiplier common to the kernel, the noise and any trend
  covariance. Averaging over the multiplier gives Student t predictions for each kernel. Compared with a normal
  distribution of the same location and scale, a Student t distribution puts more probability in the tails.
- **A choice of kernels.** Supply one or more kernels, for example one per length scale. Give each a positive
  weight. The fit updates the probabilities using the training responses and averages the predictions.

This example has six measurements, as differences from a known average. It predicts at 4, between two measurements, and
at 12, beyond the last one.

```csharp
using System;
using System.Linq;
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

### Read a predictive interval

In the preceding example, the 90% interval at 4 runs from the 5th to the 95th percentile. About 5% of the
predictive probability lies below the lower endpoint and 5% above the upper endpoint. Continue that example to
find the median and the probability of a positive value at 4. Index 0 selects the first query.

```csharp
double median = curve.Quantile(query: 0, probability: 0.5);
double aboveZero = curve.UpperProbability(query: 0, value: 0);
Console.WriteLine($"Median {median:F3}, probability above zero {aboveZero:P1}");
```

```fsharp
let median = curve.Quantile(query = 0, probability = 0.5)
let aboveZero = curve.UpperProbability(query = 0, value = 0.)
printfn "Median %.3f, probability above zero %.1f%%" median (100. * aboveZero)
```

The median is about −0.302. The probability of a value above zero is about 30.4%. `CumulativeProbability`
includes equality, and `UpperProbability` gives the probability of a strictly larger value. Both methods
average probabilities using the updated kernel weights. The median is the first value where the average from
`CumulativeProbability` reaches at least one half. Averaging the separate medians can give a different answer.

### Find the probability of a very large value

Use `UpperProbability` for a small chance of exceeding a threshold. When the cumulative probability rounds to one,
subtracting it from one gives zero. This example has one reading of 0 and predicts the next one at the same place.

```csharp
var origin = Tensor.Create(new double[] { 0 }, [1, 1]);
var reading = GaussianProcessRegressors
    .UnknownScale([Kernels.Constant(1)], priorMasses: [1], relativeNoiseVariance: 1, new VarianceScalePrior(4, 1))
    .Fit(origin, [0.0])
    .PredictObservations(origin);
double subtracted = 1 - reading.CumulativeProbability(query: 0, value: 10_000); // 0
double direct = reading.UpperProbability(query: 0, value: 10_000);              // About 1.497e-19
```

```fsharp
let origin = column [| 0. |]

let reading =
    GaussianProcessRegressors
        .UnknownScale(
            [| Kernels.Constant 1. |],
            ReadOnlySpan [| 1. |],
            relativeNoiseVariance = 1.,
            scale = VarianceScalePrior(4., 1.)
        )
        .Fit(origin, [| 0. |])
        .PredictObservations(origin)

let subtracted = 1. - reading.CumulativeProbability(query = 0, value = 10_000.) // 0
let direct = reading.UpperProbability(query = 0, value = 10_000.) // About 1.497e-19
```

With one kernel, the prediction is a Student t distribution with `DegreesOfFreedom` d. For d > 2 its scale is
`sqrt(Variance × (d − 2) / d)`, which is less than the standard deviation. Here d is 5 and the scale is `sqrt(1.2)`.
SciPy and R give the same tail:

| Program | Call |
| --- | --- |
| [SciPy][scipy-t] | `scipy.stats.t.sf(10000, df=5, loc=0, scale=math.sqrt(1.2))` |
| [R][r-t] | `pt((10000 - 0) / sqrt(1.2), df = 5, lower.tail = FALSE)` |

SciPy calls it the survival function. In R, `lower.tail = FALSE` selects P(X > x), and `pt` takes no location or scale.
With several kernels, add these tails with the weights in `PosteriorMass`. If a kernel knows the value exactly, its tail
is one below that value, and zero at or above it.

### What scales together

Write `v` for the common variance. At an input where the kernel diagonal is 1, the process around the trend
has variance `v`. Then `relativeNoiseVariance: 0.1` gives noise variance `0.1 × v`, a tenth as much.
If the diagonal is 2, the same noise is only one twentieth of the process variance. A linear kernel's diagonal
can even vary with the input. The covariance of the trend coefficients also scales by `v`. Their means stay fixed.

In `new VarianceScalePrior(4, 1)`, the 4 controls the weight of the prior and the 1 is its scale in variance units.
For degrees of freedom `d > 2`, the prior mean of `v` is `scale × d / (d − 2)`, which here gives 2. Each training
row adds one degree of freedom. The example therefore uses `4 + 6 = 10` degrees of freedom for each kernel.

### Check the sensitivity to the prior

This table changes the prior in the example, keeping the same six measurements. The mean at 4 changes little
compared with the width of the 90% interval.

| Prior degrees of freedom | Prior scale | Mean at 4 | 90% interval width at 4 | Probability of length scale 10 |
| ---: | ---: | ---: | ---: | ---: |
| 4 | 0.25 | -0.293 | 1.81 | 0.065 |
| 4 | 1 | -0.299 | 2.18 | 0.192 |
| 4 | 4 | -0.294 | 2.94 | 0.491 |
| 1 | 1 | -0.297 | 2.14 | 0.181 |
| 100 | 1 | -0.302 | 2.23 | 0.201 |

Run your own model with a few priors before you rely on an interval. Also check the list of kernels. The average covers
only the kernels that you list, and each additional kernel costs one more exact fit.

### Keep queries together in a draw

For a change between two places, take both values from the same draw. In the example, `draws.Draw(i)[1]` and
`draws.Draw(i)[0]` share the kernel at `averaged.Candidates[draws.Candidates[i]]` and the sampled variance
`draws.VarianceScales[i]`. Pairing values from different draws would lose that dependence. The share of draws
with a rise estimates its probability. With 10,000 independent draws and a share near 0.62, the standard error
of that estimate is about `sqrt(0.62 × 0.38 / 10000) ≈ 0.005`, or half a percentage point. More draws reduce
this simulation error. They leave the model's predictive uncertainty unchanged.

Use `PredictJointObservations` for new measurements. Given the common variance, the measurement errors are
independent. They share that variance with the underlying curve. Two readings at the same place can differ
even though they share the same function value.

### When a variance is infinite

With two or fewer updated degrees of freedom, a Student t component with positive spread has infinite variance.
If even one such component has positive posterior probability, the marginal `Variance` reports positive infinity.
You can still use quantiles and draws. The joint prediction exposes `Covariance` only above two degrees of freedom.
Check `HasCovariance` first, because `Covariance` throws `InvalidOperationException` when it is false.

This example has one noisy reading of 2 at `x = 1`, for a line through the origin. The prior has one degree of freedom,
so the prediction has two. Draws still describe how much the line rises from 1 to 2.

```csharp
using System;
using System.Linq;
using System.Numerics.Tensors;
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.GaussianProcesses;

var reading = Tensor.Create(new double[] { 1 }, [1, 1]);
var ends = Tensor.Create(new double[] { 1, 2 }, [2, 1]);
var prior = new VarianceScalePrior(degreesOfFreedom: 1, scale: 1);
var line = GaussianProcessRegressors
    .UnknownScale([Kernels.Linear(1)], priorMasses: [1], relativeNoiseVariance: 1, prior)
    .Fit(reading, [2.0]);

var joint = line.PredictJointLatent(ends);
if (joint.HasCovariance)
{
    var c = joint.Covariance;
    Console.WriteLine($"Variance of the rise {c[0, 0] + c[1, 1] - 2 * c[0, 1]:F3}");
}
else
{
    var draws = joint.Sample(count: 10_000, new Philox(1));
    double up = Enumerable.Range(0, draws.Count).Average(i => draws.Draw(i)[1] > draws.Draw(i)[0] ? 1.0 : 0.0);
    Console.WriteLine($"Probability that the line rises {up:F2}"); // 0.81
}
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning.GaussianProcesses
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.GaussianProcesses

let column (data: double[]) =
    Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

let prior = VarianceScalePrior(degreesOfFreedom = 1., scale = 1.)
let kernels = [| Kernels.Linear(1.) |]
let weights = [| 1. |]

let line =
    GaussianProcessRegressors
        .UnknownScale(kernels, weights, relativeNoiseVariance = 1., scale = prior)
        .Fit(column [| 1. |], [| 2. |])

let joint = line.PredictJointLatent(column [| 1.; 2. |])

if joint.HasCovariance then
    let c = joint.Covariance
    let rise = c[[| 0n; 0n |]] + c[[| 1n; 1n |]] - 2. * c[[| 0n; 1n |]]
    printfn "Variance of the rise %.3f" rise
else
    let draws = joint.Sample(10_000, Philox(1UL))

    let up =
        Seq.init draws.Count (fun i -> if draws.Draw(i)[1] > draws.Draw(i)[0] then 1. else 0.)
        |> Seq.average

    printfn "Probability that the line rises %.2f" up // 0.81
```

The rise is the slope of the line. It has a Student t distribution with two degrees of freedom, center 1 and squared
scale 0.75, so the exact probability is `1/2 + 1/√10`, or about 0.816. For a single query, `GetInterval` and `Quantile`
on the result of `PredictLatent` or `PredictObservations` need no draws. Do not replace the covariance with one
calculated from the draws. When a variance is infinite, the sample variance does not settle as you draw more.

When `HasCovariance` is false, the covariance is unavailable, which differs from zero. With a prior of three degrees of
freedom the prediction has four, so its covariance is available. The line is known to be 0 at `x = 0`, so a latent
prediction there has zeros in its row and column of the matrix. With two degrees of freedom the line is still known at
`x = 0`, and its marginal variance is still zero, but the joint prediction gives no matrix.

Suppose you have one noiseless reading of 2 at `x = 1` and a prior with 0.5 degrees of freedom. The updated
degrees of freedom are 1.5. At the training input, the function value is known. Its variance is zero and
every central latent interval is `[2, 2]`.

If each kernel predicts a single value at a query, `Variance` measures how much those values differ, weighted
by their posterior probabilities. Give `Kernels.Constant(1)` and `Kernels.Linear(1)` equal weight in the noiseless
example. Both kernels fit the reading equally well. At `x = 2`, the constant function must still be 2, while the
line through the origin must reach 4. Each value has probability one half. The mean is 3 and the variance is
`0.5 × (2 − 3)² + 0.5 × (4 − 3)² = 1`. The 90% interval is `[2, 4]`.

## Cancel a prediction

The fixed model accepts a `CancellationToken` for means, marginal predictions, joint predictions and calls that
write to buffers. On the unknown-scale model, only `PredictLatent`, `PredictObservations`, `PredictJointLatent`
and `PredictJointObservations` accept a token. The inherited `Predict` and `PredictInto` methods and the pipeline
prediction methods have no token parameter.

Return to the straight-line example and its buffers. The call runs on the calling thread. The following code
requests cancellation after two seconds.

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

Each exact model checks the token between blocks of queries, between pairs in a joint prediction and during the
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

- **Kernel and noise settings.** For a fixed model, choose a kernel and a noise variance. For a noise standard
  deviation of 0.5, pass `noiseVariance: 0.25`. The variances assume you know these settings, even if you
  [estimated the length scale](#estimate-the-length-scale).
  [UnknownScale](#average-over-an-unknown-variance-and-length-scale) includes the uncertainty about the overall
  variance and a short list of kernels.
- **A prior mean of zero, unless you add a trend.** Before seeing data, the expected function value is zero. With a
  squared exponential, Matérn or exponential kernel alone, predictions tend back toward zero far from all training rows.
  [Add a trend](#add-an-uncertain-trend) for a known baseline or an uncertain line. A constant kernel models an
  uncertain offset with prior mean zero, as in the line example.
- **Gaussian noise.** Given the variance, errors are independent with mean zero and the same variance in every row.
  With zero noise, the function must pass through the training points. Some data and kernels make this impossible.
- **Feature units.** Each squared exponential, Matérn or exponential term uses one length scale across the columns that
  it uses. A feature with a much wider range can dominate distances. A pipeline can standardize the columns before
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

A fitted model keeps the training features and responses for as long as the model lives. With a trend it stores
the responses after subtracting the prior mean. An unknown-scale model keeps one fit per kernel. Treat a fitted
model as you treat the training data.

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
and the caller's data. A fixed model needs a q × q covariance matrix and a q × n workspace for q joint queries.
An unknown-scale joint prediction keeps a q × q matrix per kernel. Sampling can add a factor of the same size
for each kernel selected by a draw.

A search for the length scale factors one matrix for each length scale that it tries, often about ten. It also inverts
each one, so a trial takes about three times as long as a fit with fixed settings. It uses three n × n matrices at a time,
and those of earlier trials can add to the peak until the garbage collector runs. The fitted model is no larger than one
with fixed settings. The [measurements][length-scale] give the time and memory at several sizes.

With little noise and nearly identical rows, small rounding errors can have a large effect. Fitting and prediction can
then require extra work at higher precision. Every trial of a search for the length scale repeats that work. The model
can reuse high-precision training covariances across calls with a cache budget of 64 MiB. The [guide][conditioning]
explains the checks, and the [benchmarks][timings] show how much the first and later predictions can cost.

**A mean close to zero can take seconds, even with ordinary noise.** This happens when large terms nearly cancel, so
that rounding could change the leading digits of the mean. If the mean is below a threshold that depends on the query,
the model calculates it again at higher precision. In one test with 500 rows, such a prediction took 9.5 seconds, and an
ordinary one took 0.04 milliseconds. The next slow one took 0.3 seconds, because the model had kept the training
covariances. A query far from every training row also has a mean near zero. Its terms are tiny themselves, so it usually
needs no extra work.

This is rare with ordinary noise and more common with little noise. For a model with 500 rows and a kernel variance of
1, we drew random queries and counted those that took more than 0.1 seconds:

| Noise variance | Slow predictions | Queries |
| ---: | ---: | ---: |
| 0.04 | 1 | 400,000 |
| 0.0025 | 41 | 400,000 |
| 0.0001 | 104 | 40,041 |

You cannot turn this off. To limit the wait, [pass a cancellation token](#cancel-a-prediction) to the fitted model. The
prediction methods of a pipeline do not take one. Reuse the fitted model, so that later predictions can reuse the
training covariances that fit in its cache. The cache holds every pair of about 750 rows with one squared exponential
kernel. The model evaluates the other pairs again for each slow prediction. A query that needs still higher precision
replaces the whole cache, which can cost as much as the first. The [benchmark][near-zero] has more timings.

`Fit` adds only the supplied noise variance to the diagonal. It throws `InvalidOperationException` if the
matrix is singular to working precision, for example with a repeated row and no noise. It also rejects
positive noise too small to resolve relative to any training diagonal entry. With a linear kernel, those
entries depend on the squared feature values, so changing units can affect the check.

An exact prediction outside the range of a `double` throws `OverflowException`. Methods that report uncertainty need the
prior variances or covariances too. These can overflow even when the final answers are finite and a call to
`Predict` alone succeeds.

Several threads can predict from one model at the same time.

### Predict from many locations

The time for a fit grows with the cube of the number of rows. In one test, a fit took 1.5 seconds with 3,000 rows and 23
seconds with 10,000. For locations, divide the rows into groups of neighbors with [k-means][k-means] and fit one model
to each group. A new place gets its prediction from the model of the nearest group.

```csharp
using System.Linq;
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Statistics.GaussianProcesses;

// The height in meters at 900 places, 1 km apart.
double[][] places = [.. from east in Enumerable.Range(0, 30)
                        from north in Enumerable.Range(0, 30)
                        select new double[] { east, north }];
double[] heights = [.. places.Select(place => 50 + 20 * Math.Sin(place[0] / 4) + 10 * Math.Cos(place[1] / 3))];
var mean = heights.Average();

var groups = Clusterers.KMeans(clusters: 6).Fit(Matrix(places), new FitOptions { Seed = 1 });
var local = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(variance: 200, lengthScale: 5), noiseVariance: 0.01);

int[] numbers = groups.Assign(Matrix(places));
var models = new ExactGaussianProcessModel[6];
for (var group = 0; group < models.Length; group++)
{
    int[] rows = [.. Enumerable.Range(0, places.Length).Where(row => numbers[row] == group)];
    models[group] = local.Fit(Matrix([.. rows.Select(row => places[row])]), [.. rows.Select(row => heights[row] - mean)]);
}

Console.WriteLine(PredictHeight([2.5, 7.5]));   // About 53.7
Console.WriteLine(PredictHeight([20.5, 18.5])); // About 41.6

double PredictHeight(double[] place)
{
    var query = Matrix([place]);
    return mean + models[groups.Assign(query)[0]].Predict(query)[0];
}

static Tensor<double> Matrix(double[][] rows) => Tensor.Create(rows.SelectMany(row => row).ToArray(), [rows.Length, 2]);
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.GaussianProcesses
open Axiotypic.Statistics.GaussianProcesses

let matrix (rows: float[][]) =
    Tensor.Create(Array.concat rows, ReadOnlySpan [| nativeint rows.Length; 2n |])

// The height in meters at 900 places, 1 km apart.
let places = [| for east in 0. .. 29. do for north in 0. .. 29. -> [| east; north |] |]
let heights = [| for place in places -> 50. + 20. * sin (place[0] / 4.) + 10. * cos (place[1] / 3.) |]
let mean = Array.average heights

let groups = Clusterers.KMeans(clusters = 6).Fit(matrix places, FitOptions(Seed = 1UL))
let kernel = Kernels.SquaredExponential(variance = 200., lengthScale = 5.)
let local = GaussianProcessRegressors.Exact(kernel, noiseVariance = 0.01)

let numbers = groups.Assign(matrix places)

let models =
    [|
        for group in 0 .. 5 do
            let rows = [| for row in 0 .. places.Length - 1 do if numbers[row] = group then row |]
            let features = matrix [| for row in rows -> places[row] |]
            local.Fit(features, [| for row in rows -> heights[row] - mean |])
    |]

let predictHeight place =
    let query = matrix [| place |]
    mean + models[groups.Assign(query)[0]].Predict(query)[0]

let first = predictHeight [| 2.5; 7.5 |]    // About 53.7
let second = predictHeight [| 20.5; 18.5 |] // About 41.6
```

The true heights are 53.69 and 41.61. Nine hundred rows would also fit in one model. The example is small so that it
runs quickly.

- **Start with about 500 rows in each group,** as in the test below. Then 60 small fits replace one with 30,000 rows,
  which would need about 13 GiB. K-means does not make groups of equal size, so check the largest one.
- **Scale the columns first.** K-means and the kernel both use distances. [Standardize](#standardize-the-inputs) columns
  with different units. Learn the scales, the mean and the groups from the training rows only.
- **Expect small jumps.** Two places on either side of a border between groups use different models. Each model also
  knows nothing about the rows of the other groups, so its variance near a border is larger than one model of all rows
  would give.

In a test with 30,000 heights along [roads in Denmark][roads], whole roads were held out. The error was 4.17 m for a
model in each group. It was 4.98 m for the average of the nearest training rows, 5.85 m for boosted trees and 7.42 m for
one model of 3,000 of the rows.

[conditioning]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/gaussian-processes.md#exact-conditioning
[k-means]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning/README.md#divide-rows-into-clusters
[length-scale]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/benchmarks/LengthScale.md
[near-zero]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/benchmarks/Learning-performance.md#means-near-zero
[roads]: https://archive.ics.uci.edu/dataset/246/3d+road+network+north+jutland+denmark
[timings]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/benchmarks/Learning-performance.md#little-noise
[scipy-t]: https://docs.scipy.org/doc/scipy/reference/generated/scipy.stats.t.html
[r-t]: https://stat.ethz.ch/R-manual/R-devel/library/stats/html/TDist.html
