# Axiotypic.Statistics.GaussianProcesses

A Gaussian process describes an unknown curve by how strongly its values at any two inputs vary together. A covariance
function, or kernel, gives that covariance for each pair of inputs. This package provides kernels and fills covariance
matrices from them. It also has a basis that approximates a curve. It does not fit a model.

To fit a Gaussian process, use one of these libraries, which build on this one.

- [Axiotypic.MachineLearning.GaussianProcesses](https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.GaussianProcesses/README.md)
  predicts from one or more features, with kernel parameters that you choose.
- [Axiotypic.Statistics.Bayesian](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Curves.md#fit-exact-gaussian-processes)
  fits a curve over one input, and can estimate the kernel parameters. It has no package yet.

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
| Kernels | Constant, linear, squared exponential and their sums | Squared exponential, Matérn 3/2 and Matérn 5/2 |
| Variance | Zero or more | More than zero |
| Parameters | Cannot be read back | `LengthScale`, `Variance` and `Kernel` |
| Output | A row-major span | A two-dimensional tensor span |

`Axiotypic.Statistics.Bayesian` does not accept a `StationaryCovariance`. Pass it the length scale, the variance and a
`GaussianProcessKernel`. `GaussianProcess.Condition` returns a result whose `Covariance` is a `StationaryCovariance`.

If you use this package alone, choose by the kernel and the inputs that you need. Use `Kernels` for several features or
a sum of kernels. Use `StationaryCovariance` for a Matérn kernel, or to read the parameters later.

## Name the variance and length scale

For a squared exponential kernel, the variance is the covariance of a point with itself. Square a standard deviation or
an amplitude before you pass it. The length scale controls how quickly covariance falls as points move apart.

`Kernels.SquaredExponential` takes the variance first, and `StationaryCovariance` takes the length scale first. Name
both arguments to get the same squared exponential kernel for one feature.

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
shows how to check both values. With zero variance, `Kernels.SquaredExponential` gives zero for every pair.
`StationaryCovariance` requires a positive variance.

## Fill a matrix from rows of features

This example has three rows of two features. Its kernel adds a constant, a linear and a squared exponential term.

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

`Cross` fills the covariances between two sets of rows. `Diagonal` writes only the variance of each row. The destination
must have exactly the required length and must not overlap the inputs. If a covariance is outside the range of a
`double`, these methods throw `OverflowException` and can leave the destination partly written.

For rows x and y at distance d, with variance v and length scale ℓ, the kernels are:

- **Constant:** v
- **Linear:** v times the dot product of x and y, without centering
- **Squared exponential:** v exp(−d² / (2ℓ²))

One length scale applies to every feature, so put features with different units on a common scale first. You cannot
write your own `Kernel` class.

## Fill a matrix from single inputs

```csharp
double[] inputs = [0, 1, 3];
var matern = new StationaryCovariance(lengthScale: 2, variance: 3, kernel: GaussianProcessKernel.Matern52);

var one = matern.Evaluate(0, 1); // about 2.486
var matrix = new double[9];
matern.Fill(inputs, new TensorSpan<double>(matrix, [3, 3]));
```

```fsharp
let inputs = [| 0.; 1.; 3. |]
let matern = StationaryCovariance(lengthScale = 2., variance = 3., kernel = GaussianProcessKernel.Matern52)

let one = matern.Evaluate(0., 1.) // about 2.486
let matrix = Array.zeroCreate<float> 9
matern.Fill(inputs, TensorSpan<float>(matrix, ReadOnlySpan [| 3n; 3n |]))
```

`Cross` and `Diagonal` work as they do for rows, except that `Cross` takes a tensor span for its destination and
`Diagonal` accepts a longer span and leaves the rest of it unchanged.

For two inputs at distance d, with variance v and length scale ℓ, the kernels are:

- **Squared exponential:** v exp(−d² / (2ℓ²)). Its curves are very smooth.
- **Matérn 3/2:** v (1 + t) exp(−t), where t = √3 d / ℓ. Its curves are the roughest of the three.
- **Matérn 5/2:** v (1 + t + t² / 3) exp(−t), where t = √5 d / ℓ. Its curves are between the other two.

The formulas are in chapter 4 of [Gaussian Processes for Machine Learning](https://gaussianprocess.org/gpml/chapters/RW4.pdf)
by Rasmussen and Williams (2006).

No kernel here adds observation noise. The libraries that fit a model add it to the diagonal.

## Approximate a curve over many inputs

`HilbertSpaceBasis` writes a smooth curve over one input as a weighted sum of sine waves, for the squared exponential
kernel. The work then grows with the number of functions and not with the cube of the number of inputs. The guide
[says how to choose the interval and the number of
functions](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/gaussian-processes.md#basis-functions-for-a-curve),
and has examples in C# and F#.
