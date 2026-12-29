# Update a Gaussian vector after an observation

`GaussianConditioning`, in `Axiotypic.Numerics.Conditioning`, answers one question. Several uncertain quantities have a
joint normal (Gaussian) distribution, and you observe something that depends on them. What do you now know about each
one? This step is called conditioning. Kalman filters, linear regressions with normal priors and Gaussian processes all
use it.

For example, the temperature at two sites differs from its forecast by unknown amounts. Before any reading, both have
mean 0. Their variances are 4 and 2, and their covariance is 1, because warm days tend to be warm at both. A
thermometer at the first site then reads 5 degrees above the forecast. Its error has variance 1.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Numerics.Conditioning;

double[] mean = [0, 0];
var covariance = new ReadOnlyTensorSpan<double>([4, 1, 1, 2], [2, 2]);
var design = new ReadOnlyTensorSpan<double>([1, 0], [1, 2]); // one reading, at the first site
var error = new ReadOnlyTensorSpan<double>([1], [1, 1]);

var result = GaussianConditioning.Linear(mean, covariance, design, offset: [0], error, observation: [5]);
if (!result.Succeeded)
{
    throw new InvalidOperationException($"The reading could not be used ({result.Status}).");
}

var second = result.Mean[1]; // 1, although nobody measured the second site
var variance = result.Covariance[1, 1]; // 1.8, down from 2
```

```fsharp
open System
open Axiotypic.Numerics.Conditioning
open Axiotypic.Numerics.LinearAlgebra

let observeFirstSite (reading: float) =
    let covariance = NumericMatrix([| [| 4.; 1. |]; [| 1.; 2. |] |]).AsReadOnlyTensorSpan()
    let design = NumericMatrix([| [| 1.; 0. |] |]).AsReadOnlyTensorSpan()
    let error = NumericMatrix([| [| 1. |] |]).AsReadOnlyTensorSpan()
    let mean = ReadOnlySpan [| 0.; 0. |]
    GaussianConditioning.Linear(mean, &covariance, &design, ReadOnlySpan [| 0. |], &error, ReadOnlySpan [| reading |])

let result = observeFirstSite 5.
let second = result.Mean[1] // 1, although nobody measured the second site
let variance = result.Covariance[ReadOnlySpan [| 1n; 1n |]] // 1.8, down from 2
```

The estimate for the first site moves from 0 to 4 and not all the way to 5, because the thermometer has an error. The
second site moves to 1, because the two go together. In F#, bind each matrix view to a local name and pass its address.
An F# caller gives the indexes of a covariance in a span.

`Residual` is the observation minus the value predicted for it, here 5. `LogDensity` is the natural log of the
probability density that the prediction gave to the observation. To compare two models of the same readings, compare
the sums of their log densities.

## Choose how to describe the observation

| You know | Call |
| --- | --- |
| How the observation follows from the vector, y = Hx + b + e, with an independent error e | `Linear` |
| The covariance of the vector with the observation, and the covariance of the observation | `Joint` |

H is the design. It has a row for each observed number and a column for each entry of the vector. The offset b is
known. Use zeros if there is none.

Both calls give the same answer when they describe the same relation, but prefer `Linear` if you have a choice. It
receives the error variance on its own. `Joint` receives a total, and adding a small error variance to a large one can
round the error away. If the vector has variance 10¹⁶ and the error has variance 1, `Linear` finds that variance 1 is
left. In double precision 10¹⁶ + 1 is 10¹⁶, so `Joint` sees an observation without error and finds that no variance is
left.

## Find the covariance before there is a reading

The covariance afterward depends on what you measure and how accurately, but not on the values. `LinearCovariance` and
`JointCovariance` take only the covariances. Use them to choose where to measure next, for example by comparing the
variances that each choice would leave.

## Handle a failure

An input with the wrong shape, an entry that is not finite or a covariance that is not symmetric throws a
`NumericsArgumentException`, which names the argument. Both triangles of a covariance must agree exactly. A missing
reading is not a number to pass in. With `Linear`, leave out its entry of the observation and the offset, its row of
the design, and its row and column of the error covariance. For readings that arrive over time, the
[Kalman filter](src/Axiotypic.Statistics.Forecasting/README.md#track-several-quantities-at-once) does this in each
period.

Other failures depend on the values, so they are a `Status`.

| Status | Meaning | What to do |
| --- | --- | --- |
| `InvalidCovariance` | No random vector can have these covariances. For `Joint`, this covers the vector and the observation together. | Check how the covariances were made. |
| `SingularInnovation` | Part of the observation was certain before it was seen, such as a second exact reading of the same quantity. | Leave out the repeated part, or give it an error variance. |
| `LossOfPrecision` | The inputs are valid, but double precision cannot give a reliable result. | Leave out readings that are almost copies of each other. If the numbers are extremely large, use larger units. |

A failed result holds no numbers. Reading its mean, covariance, residual or log density throws an
`InvalidOperationException` that gives the reason. The calculation never adjusts an input to make it succeed.

## Units

The mean and the covariance keep the units they had. The residual has the units of the observation. The log density is
per unit of the observation, so it changes with those units. If you record d readings in units a hundred times smaller,
each number is a hundred times larger, and the log density falls by d log 100. Compare log densities only between
models of the same readings in the same units.

## Fit a line

A linear regression with normal priors on its coefficients and a known error variance is a single call. The vector
holds the intercept and the slope, and each row of the design is `[1, x]`. This example gives the coefficients
independent priors with mean 0 and variance 10,000, and the errors variance 3.

```csharp
double[] y = [6.09, 8.81, 10.66]; // at x = 10, 20 and 30
var line = GaussianConditioning.Linear([0, 0], new([10_000, 0, 0, 10_000], [2, 2]),
    new([1, 10, 1, 20, 1, 30], [3, 2]), offset: [0, 0, 0], new([3, 0, 0, 0, 3, 0, 0, 0, 3], [3, 3]), y);
var intercept = line.Mean[0]; // 3.94724
var slope = line.Mean[1]; // 0.228618
```

[Least squares](Least-squares.md) has no prior and gives 3.95 and 0.2285. The prior pulls the intercept slightly
toward zero.

## Cost

The calculation keeps its intermediate sums exact, so the time rises steeply with the number of values observed
together. With two unknowns, one update took 0.006 ms for a single reading, 0.3 ms for 10 and 430 ms for 80 on one
machine. If the errors are independent, pass a few readings at a time. Use each mean and covariance as the start of the
next call, and add the log densities. The result is the same apart from rounding.
