# Axiotypic.Statistics.GaussianProcesses

A Gaussian process is a model for an unknown function. Pick any finite set of inputs and the function values there
have a joint normal distribution. A mean function gives the expected value at each input. A **kernel** gives the
covariance between the function values at each pair of inputs.

For example, imagine a curve of temperature over time. If the temperature at noon is above its expected value, the
temperature five minutes later is likely to be above its own expected value too. That is positive covariance. At a
single time, the covariance of the temperature with itself is its variance.

This package computes covariances before you observe any data. It also provides sine waves and weights for
approximating a random curve.

To fit a Gaussian process, use one of these libraries, which build on this one.

- [Axiotypic.MachineLearning.GaussianProcesses](https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.GaussianProcesses/README.md)
  predicts from one or more features, with kernel parameters that you choose. It can estimate one length scale.
- [Axiotypic.Statistics.Bayesian](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Curves.md#fit-exact-gaussian-processes)
  fits a curve over one input, and can estimate the kernel parameters.

Reference every Axiotypic package at the [same
version](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/versioning.md#one-version).

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Choose a kernel type

There are two ways to describe a kernel. They are separate types, and neither converts to the other.

| | `Kernels`, which returns a `Kernel` | `StationaryCovariance` |
| --- | --- | --- |
| Library that accepts it | `Axiotypic.MachineLearning.GaussianProcesses` | None |
| Input | Rows of one or more features | One number for each point |
| Kernels | Constant, linear, squared exponential, Matérn 5/2, Matérn 3/2 and exponential, their sums and products, and any of these on chosen columns | Squared exponential, Matérn 5/2, Matérn 3/2 and exponential |
| Variance parameter | Finite and nonnegative | Finite and positive |
| Parameters | Cannot be read back | `LengthScale`, `Variance` and `Kernel` |
| Matrix output | A span in row-major order | A two-dimensional tensor span |

`Axiotypic.Statistics.Bayesian` does not accept a `StationaryCovariance`. Pass it the length scale, the variance and a
`GaussianProcessKernel`. `GaussianProcess.Condition` returns a result whose `Covariance` is a `StationaryCovariance`.

If you use this package alone, choose by the kernel and the inputs that you need. Use `Kernels` for several features or
to combine kernels. Use `StationaryCovariance` to read the parameters later.

## Name the variance and length scale

Squared exponential, Matérn and exponential kernels depend only on the distance between two inputs. Their variance is the
same at every input. Square a standard deviation or an amplitude before you pass it. The length scale controls how
quickly covariance falls as points move apart. If time is in hours and temperature in degrees, the length scale is in
hours and the variance is in degrees squared.

The four distance kernels in `Kernels` take the variance first, and `StationaryCovariance` takes the length scale first.
Name both arguments to get the same kernel for one feature.

```csharp
using Axiotypic.Statistics.GaussianProcesses;

var smooth = Kernels.SquaredExponential(variance: 2, lengthScale: 3);
var stationary = new StationaryCovariance(lengthScale: 3, variance: 2);
```

```fsharp
open Axiotypic.Statistics.GaussianProcesses

let smooth = Kernels.SquaredExponential(variance = 2., lengthScale = 3.)
let stationary = StationaryCovariance(lengthScale = 3., variance = 2.)
```

Both give covariance 2 at equal points and about 1.21306 at distance 3. The
[guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/gaussian-processes.md#name-the-variance-and-length-scale)
shows how to check both values. With zero variance, the methods of `Kernels` give zero for every pair.
`StationaryCovariance` requires a positive variance.

## Choose how smooth the curves are

Four kernels depend on the distance between two inputs. They differ in how smooth their random curves are. With several
features, read "slope" below as the slope in any one direction. The last column gives the correlation between two points
that are one length scale apart.

| Kernel | Choose it when | Random curves | Correlation |
| --- | --- | --- | --- |
| `SquaredExponential` | The quantity has no sudden changes of any kind | Have a slope, a curvature and every further derivative | 0.61 |
| `Matern52` | The quantity is smooth, but you do not want to assume as much as that | Have a slope and a curvature, and both are continuous | 0.52 |
| `Matern32` | The quantity has a slope, and the slope can change quickly | Have a continuous slope but no curvature | 0.48 |
| `Exponential` | The quantity itself changes abruptly over short distances | Are continuous but have no slope | 0.37 |

If you have no reason to prefer one, try Matérn 5/2 first, then compare it with the others on your data. The
[learning library](https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.GaussianProcesses/README.md#compare-kernels)
shows one way. The same length scale gives each kernel a different correlation, so choose it again when you change the
kernel.

These two settings of a machine differ by 3 in one feature and by 4 in the other, so they are 5 apart.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Statistics.GaussianProcesses;

double[] settings = [0, 0, 3, 4];
var pair = new ReadOnlyTensorSpan<double>(settings, [2, 2]);
var steady = new double[4];
var changeable = new double[4];
Kernels.Matern52(variance: 2, lengthScale: 2.5).Symmetric(pair, steady);
Kernels.Matern32(variance: 2, lengthScale: 2.5).Symmetric(pair, changeable);
// steady[0] and changeable[0] are 2, the variance.
// steady[1] is about 0.27732, and changeable[1] is about 0.27946.
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Statistics.GaussianProcesses

let fillPair (kernel: Kernel) =
    let pair = ReadOnlyTensorSpan<float>([| 0.; 0.; 3.; 4. |], ReadOnlySpan [| 2n; 2n |])
    let result = Array.zeroCreate<float> 4
    kernel.Symmetric(&pair, result)
    result

let steady = fillPair (Kernels.Matern52(variance = 2., lengthScale = 2.5))
let changeable = fillPair (Kernels.Matern32(variance = 2., lengthScale = 2.5))
// steady[0] and changeable[0] are 2, the variance.
// steady[1] is about 0.27732, and changeable[1] is about 0.27946.
```

## Give nearby sites similar values

An exponential kernel suits a quantity that changes abruptly over short distances, such as a soil property across a
field. These two sites are 5 apart, because they differ by 3 in one coordinate and by 4 in the other.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Statistics.GaussianProcesses;

double[] sites = [0, 3, 4, 0];
var spatial = Kernels.Exponential(variance: 1.47, lengthScale: 1.9115);
var between = new double[4];
spatial.Symmetric(new ReadOnlyTensorSpan<double>(sites, [2, 2]), between);
// between[0] is 1.47, and between[1] is about 0.107.

var inTime = new StationaryCovariance(lengthScale: 1.9115, variance: 1.47, kernel: GaussianProcessKernel.Exponential);
var apart = inTime.Evaluate(0, 5); // about 0.107 too
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Statistics.GaussianProcesses

let spatial = Kernels.Exponential(variance = 1.47, lengthScale = 1.9115)

let between =
    let sites = ReadOnlyTensorSpan<float>([| 0.; 3.; 4.; 0. |], ReadOnlySpan [| 2n; 2n |])
    let result = Array.zeroCreate<float> 4
    spatial.Symmetric(&sites, result)
    result
// between[0] is 1.47, and between[1] is about 0.107.

let inTime =
    StationaryCovariance(lengthScale = 1.9115, variance = 1.47, kernel = GaussianProcessKernel.Exponential)

let apart = inTime.Evaluate(0., 5.) // about 0.107 too
```

For a small distance d, the covariance drops by about variance × d / ℓ. With positive variance it has a cusp where
the inputs coincide. A sample curve is continuous but has no slope anywhere, with probability one. At equally spaced
times the deviations from the mean follow a first-order autoregression. Each deviation is the previous one times
exp(−spacing / ℓ), plus independent noise.

## Fill a matrix from rows of features

This example has three rows of two features. The kernel adds three independent contributions to a random function.
The constant term gives a shared random offset, the linear term gives a random slope for each feature and the squared
exponential term allows smooth departures from that trend.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Statistics.GaussianProcesses;

double[] values = [0, 0, 1, 0, 1, 2];
var rows = new ReadOnlyTensorSpan<double>(values, [3, 2]);
var kernel = Kernels.Constant(variance: 2) + Kernels.Linear(variance: 0.5)
    + Kernels.SquaredExponential(variance: 2, lengthScale: 3);

var covariance = new double[9];
kernel.Symmetric(rows, covariance);
// covariance[1] is the covariance of the first two rows, about 3.892.
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Statistics.GaussianProcesses

let values = [| 0.; 0.; 1.; 0.; 1.; 2. |]
let kernel =
    Kernels.Constant(variance = 2.) + Kernels.Linear(variance = 0.5)
    + Kernels.SquaredExponential(variance = 2., lengthScale = 3.)

let fill () =
    let rows = ReadOnlyTensorSpan<float>(values, ReadOnlySpan [| 3n; 2n |])
    let covariance = Array.zeroCreate<float> 9
    kernel.Symmetric(&rows, covariance)
    covariance

let covariance = fill ()
```

The result holds the three rows of the covariance matrix one after another. For example, `covariance[1]` and
`covariance[3]` both pair the first row with the second. The rows have dot product zero and are one unit apart,
so both entries are 2 + 0.5 × 0 + 2 × exp(−1/18), about 3.892.

To compare two sets of rows, call `Cross(x, y, destination)`. With m rows in x and n rows in y, the result has m × n
entries. The covariance between row i of x and row j of y goes at index `i * n + j`, counting from zero. To get just
the variance at each row of x, call `Diagonal(x, destination)` with m entries.

Each destination must have exactly the required length and must not overlap the inputs. If a covariance overflows a
`double`, these methods throw `OverflowException` and can leave the destination partly written.

For rows x and y at Euclidean distance d, the kernels use variance parameter v and length scale ℓ as follows.

- **Constant** gives v for every pair, including different rows.
- **Linear** gives v times the dot product of x and y. Multiply matching features and add the products, without
  subtracting the column means. Here v is the variance of each slope. At a single row, the variance of the linear
  term is v times the sum of the squared features.
- **Squared exponential** gives v exp(−d² / (2ℓ²)). To get d², sum the squared differences between matching features.
- **Matérn 5/2** gives v (1 + t + t² / 3) exp(−t), where t = √5 d / ℓ.
- **Matérn 3/2** gives v (1 + t) exp(−t), where t = √3 d / ℓ.
- **Exponential** gives v exp(−d / ℓ). This is Matérn 1/2.

One length scale applies to every feature that a kernel uses. Put features with different units on a common scale first,
or give each its own kernel as the next section shows. You cannot write your own `Kernel` class.

## Give each feature its own kernel

`OnColumns` applies a kernel to selected columns. `*` multiplies the covariances for each pair of rows. With a distance
kernel in space and another in time, two observations have high correlation only if they are close in both.

These rows hold a position in kilometers and a day. Name the columns once, in the order of the matrix, and each kernel
then finds its own.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Statistics.GaussianProcesses;

string[] order = ["east", "north", "day"];
var inSpace = Kernels.Exponential(variance: 2, lengthScale: 5).OnColumns(["east", "north"], order);
var overTime = Kernels.Exponential(variance: 1, lengthScale: 3).OnColumns(["day"], order);
var spaceTime = inSpace * overTime;
Console.WriteLine(string.Join(", ", spaceTime.FeatureNames)); // east, north, day

double[] visits = [0, 0, 1, 3, 4, 1, 3, 4, 4];
var related = new double[9];
spaceTime.Symmetric(new ReadOnlyTensorSpan<double>(visits, [3, 3]), related);
// related[1] is 2 exp(-1), about 0.736: another place on the same day.
// related[2] is 2 exp(-1) exp(-1), about 0.271: another place three days later.
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Statistics.GaussianProcesses

let order = [| "east"; "north"; "day" |]
let position = [| "east"; "north" |]
let day = [| "day" |]
let inSpace = Kernels.Exponential(variance = 2., lengthScale = 5.).OnColumns(position, order)
let overTime = Kernels.Exponential(variance = 1., lengthScale = 3.).OnColumns(day, order)
let spaceTime = inSpace * overTime
printfn "%s" (String.Join(", ", spaceTime.FeatureNames)) // east, north, day

let related =
    let visits = [| 0.; 0.; 1.; 3.; 4.; 1.; 3.; 4.; 4. |]
    let rows = ReadOnlyTensorSpan<float>(visits, ReadOnlySpan [| 3n; 3n |])
    let result = Array.zeroCreate<float> 9
    spaceTime.Symmetric(&rows, result)
    result
// related[1] is 2 exp(-1), about 0.736: another place on the same day.
// related[2] is 2 exp(-1) exp(-1), about 0.271: another place three days later.
```

- **Positions.** `OnColumns([0, 1])` uses the first two columns. A position below zero or equal to `int.MaxValue`
  throws `ArgumentOutOfRangeException`.
- **Names.** The kernel copies the names. Supply matrix columns in the order given by `FeatureNames`. The library can
  check the column count alone because the matrix carries no names. Error messages shorten long names and lists
  and escape control characters. Use names that are safe to include in logs.
- **Compatibility.** An unknown name, a repeated column or a missing column throws `ArgumentException`. So does a sum
  or product if the kernels require different names, a different order or incompatible column counts.
- **Variances multiply.** For distance kernels, set all but one variance to 1 to let the other set the overall variance.
  For a linear kernel, the variance also depends on the row. Two negative covariances give a positive product.
- **Grouping.** Changing the parentheses in a sum or a product leaves its value unchanged. Keep the terms in the
  same order.
- **Cost.** Large or deeply nested kernels build an evaluation plan on first use. If you reuse the same kernel,
  the plan computes its value once per column selection for each pair of rows and each precision. More distinct
  column selections require more storage. When large terms nearly cancel, the plan may need more precision.

## Fill a matrix from single inputs

Stationary means that moving both inputs by the same amount leaves the covariance unchanged. For example,
`Evaluate(0, 1)` and `Evaluate(2, 3)` give the same value because both pairs are one unit apart.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Statistics.GaussianProcesses;

double[] inputs = [0, 1, 3];
var matern = new StationaryCovariance(lengthScale: 2, variance: 3, kernel: GaussianProcessKernel.Matern52);

var one = matern.Evaluate(0, 1); // about 2.486
var matrix = new double[9];
matern.Fill(inputs, new TensorSpan<double>(matrix, [3, 3]));
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Statistics.GaussianProcesses

let inputs = [| 0.; 1.; 3. |]
let matern = StationaryCovariance(lengthScale = 2., variance = 3., kernel = GaussianProcessKernel.Matern52)

let one = matern.Evaluate(0., 1.) // about 2.486
let matrix = Array.zeroCreate<float> 9
matern.Fill(inputs, TensorSpan<float>(matrix, ReadOnlySpan [| 3n; 3n |]))
```

`Fill` writes one row and column per input. The three diagonal entries are all 3, the variance. `Cross` takes two sets
of inputs and writes a tensor with one row per input in the first set and one column per input in the second.
`Diagonal` writes one copy of the variance per input and leaves any extra elements in the destination unchanged.

`GaussianProcessKernel` names the same four kernels that depend on distance, with [the same
formulas](#fill-a-matrix-from-rows-of-features). Choose one by [the smoothness that you
expect](#choose-how-smooth-the-curves-are). The formulas are in chapter 4 of [Gaussian Processes for Machine Learning](https://gaussianprocess.org/gpml/chapters/RW4.pdf)
by Rasmussen and Williams (2006).

These kernels describe the underlying function. Independent measurement errors add their variance only to the
diagonal of the observation covariance matrix. A constant kernel would add it to every entry.

## Approximate a curve over many inputs

`HilbertSpaceBasis` approximates a squared exponential Gaussian process on an interval. `Evaluate` fills a matrix
with one row per input and one column per sine wave. `Weights` gives the standard deviation of each wave's random
coefficient. To draw a curve, multiply each weight by an independent standard normal draw, then use the same
coefficients at every input. With n inputs and m waves, evaluating the curve takes work proportional to n × m.

All the waves are zero at the ends, so extend the interval beyond the inputs you want to predict. Include enough
waves to capture changes on the shortest length scale you expect. `ForLengthScales` chooses both from the range of the
inputs and the range of length scales. It keeps the covariance error below 0.5% of the variance. `GetLengthScaleRange`
gives the length scales that a basis covers.

```csharp
var basis = HilbertSpaceBasis.ForLengthScales(smallestInput: 0, largestInput: 10,
    shortestLengthScale: 2.5, longestLengthScale: 6.5);
// The center is 5, the half-width 18 and the count 15.
```

```fsharp
let basis =
    HilbertSpaceBasis.ForLengthScales(
        smallestInput = 0.,
        largestInput = 10.,
        shortestLengthScale = 2.5,
        longestLengthScale = 6.5
    )
// The center is 5, the half-width 18 and the count 15.
```

The guide
[says how to choose the interval and the number of
functions](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/gaussian-processes.md#basis-functions-for-a-curve),
and has examples in C# and F#.
