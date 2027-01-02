# Axiotypic.Numerics

Linear algebra, optimization, integration, interpolation, differential equations, signal processing and random numbers.
For descriptive statistics, tests and distributions, use
[Axiotypic.Statistics](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics/README.md).
For series and data frames, use
[Axiotypic.DataFrames](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md).

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because comparisons such as `GreaterThan` can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

```csharp
using Axiotypic.Numerics.LinearAlgebra;

var covariances = new NumericMatrix<double>([4, 2, 2, 5], 2, 2);
var cholesky = CholeskyFactorization.Create(covariances.AsReadOnlyTensorSpan());
NumericMatrix<double> lower = cholesky.GetL(); // rows [2, 0] and [1, 2]
```

```fsharp
open Axiotypic.Numerics.LinearAlgebra

let covariances = NumericMatrix [| [| 4.0; 2.0 |]; [| 2.0; 5.0 |] |]

let cholesky =
    let view = covariances.AsReadOnlyTensorSpan()
    CholeskyFactorization.Create &view

let lower = cholesky.GetL() // rows [2, 0] and [1, 2]
```

A factorization reads a matrix through its view, so it needs no copy of your own. In F#, bind the view to a local name
and pass its address, as above.

`SpanPrimitives` compares spans for element-wise equality by operator. For element-wise math over spans, call
`TensorPrimitives` directly.

## Namespaces

| Namespace | Contents |
| --- | --- |
| `Axiotypic.Numerics` | [Interpolation and smoothing](#interpolation-and-smoothing), [special functions](#special-functions), and numbers that [can be missing](#missing-values) |
| `Axiotypic.Numerics.LinearAlgebra` | [Matrices and factorizations](#dense-linear-algebra), [sparse matrices](#sparse-matrices) and [least squares](#least-squares) |
| `Axiotypic.Numerics.Conditioning` | [Updates of a Gaussian vector](#gaussian-conditioning) after an observation |
| `Axiotypic.Numerics.RandomNumbers` | [Random number generators and their streams](#random-numbers-and-sampling) |
| `Axiotypic.Numerics.Optimization` | [Optimization and root finding](#optimization-and-root-finding) |
| `Axiotypic.Numerics.Integration` | [Numerical integration](#numerical-integration) |
| `Axiotypic.Numerics.DifferentialEquations` | [Ordinary differential equations](#ordinary-differential-equations) |
| `Axiotypic.Numerics.SignalProcessing` | [Fourier transforms, convolution and correlation](#fourier-transforms-convolution-and-correlation) |
| `Axiotypic.Numerics.Serialization` | JSON converters for numbers that can be missing |

## Dense linear algebra

### Create a matrix

`Matrix.Wrap` shares an array with the caller. `Matrix.Copy` makes an independent copy of an array, a span or a list of
rows. Both read the values by row and throw an `ArgumentException` unless there is exactly one value for each cell.

```csharp
using Axiotypic.Numerics.LinearAlgebra;

double[] values = [1, 2, 3, 4, 5, 6];
var shared = Matrix.Wrap(values, 2, 3); // rows [1, 2, 3], [4, 5, 6]
var copy = Matrix.Copy(values, 2, 3);
var fromRows = Matrix.Copy<double>([[1, 2, 3], [4, 5, 6]]);
values[5] = 60; // shared[1, 2] is 60. Both copies still hold 6.
```

```fsharp
open Axiotypic.Numerics.LinearAlgebra

let values = [| 1.; 2.; 3.; 4.; 5.; 6. |]
let shared = Matrix.Wrap(values, 2, 3)
let copy = Matrix.Copy(values, 2, 3)
let fromRows = Matrix.Copy [| [| 1.; 2.; 3. |]; [| 4.; 5.; 6. |] |]
values[5] <- 60.
```

`Matrix.Create` is less strict. It fills missing cells with zero, and it fits every row in a list to the length of the
first. The guide [compares the calls](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md#create-a-matrix).

### Products and factorizations

Use `Matrix.Multiply` and `Matrix.MultiplyVector` for matrix products with optional
scaling and transposition. `Matrix.Gram` and `Matrix.SymmetricRankK` compute a symmetric
product once per pair and mirror the result. Supply a destination for each operation.

`Matrix.Multiply` is the matrix product, like `@` in NumPy and `%*%` in R. For the element-wise product, which is `*` in
both, call `a.MultiplyElementwise(b)`. `AddElementwise` and `MultiplyElementwise` accept read-only matrices. The guide
[compares the two products](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md#multiply-matrices-or-their-elements)
in C# and F#.

Use Householder QR for a square system or a least-squares fit with full column rank.
Optional column pivoting selects the largest remaining column norm at each step.

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using System.Numerics.Tensors;

double[] data = [1, 0, 1, 1, 1, 2, 1, 3];
var design = new ReadOnlyTensorSpan<double>(data, [4, 2]);
var qr = QrFactorization.Create(design, pivotColumns: true);
double[] coefficients = qr.Solve([1, 3, 5, 7]); // approximately [1, 2] in original column order
```

`ApplyQ` multiplies a vector by Q or its transpose using the stored reflectors.
`GetQ()` and `GetR()` return the reduced factors as new matrices. Pass `full: true` for the full
factors. QR can factor wide and rank-deficient matrices, but `Solve` rejects them. The guide shows how to
[work with a factor](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md#work-with-a-factor).

For square systems use `LuFactorization.Create(matrix)` with partial row pivoting or
`CholeskyFactorization.Create(matrix)` for symmetric positive definite input. Each factorization owns a double-precision
copy and supports repeated `Solve(rhs, destination)` calls. Both have `EstimateReciprocalConditionNumber()`, which
warns of most nearly singular matrices with a value near 0. `Solve` does not check it, so check it yourself where the
input can be
[nearly singular](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md#nearly-singular-systems).
`CholeskyFactorization.TryCreate(matrix, out var factor)` returns false for a matrix that is not positive definite,
where `Create` throws. Cholesky rejects a matrix whose triangles differ at all after conversion to `double`. If rounding
can make them differ, use `CholeskyFactorization.Create(matrix, Triangle.Lower)`, which reads
[one triangle](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md#symmetric-input). On a
Cholesky factor, `GetLDiagonal(i)` reads one diagonal entry directly. Use `factor.SolveScaled(rhs).Dot(vector)` when a
solution entry can underflow or overflow before multiplication by the corresponding vector entry.
`CholeskyFactorization.CreatePivoted(matrix, relativeTolerance)` uses scaled diagonal pivoting. It returns a factor and
a permutation. Its solves expect the right-hand side and produce the solution in permutation order. For triangular
systems, `Triangular.Solve(matrix, rhs, destination, Triangle.Lower)` reads only the selected triangle and supports
transpose and unit-diagonal options.

To read entries of an inverse, such as the variances in the inverse of an information matrix, call `GetInverse()` on an
LU or Cholesky factorization. To solve a system, `Solve` is faster and safer. The guide explains
[when to use an inverse](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md#inverse-of-a-matrix).

Use `SolveMany` to solve several columns at once with QR, LU, Cholesky or a
triangular matrix. Cholesky also provides `SolveLower`, `SolveLowerMany` and
`LogDeterminant()` without copying the lower factor. See
[matrix products and batched solves](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md#matrix-products)
for the scaling, shape and overlap rules.

### Sparse matrices

Use `SparseMatrix<T>` for a matrix whose entries are mostly zero, such as word counts. It stores only some entries and
works with `Matrix.MultiplyVector` and `Matrix.Multiply`.

```csharp
using Axiotypic.Numerics.LinearAlgebra;

// Two documents and four words. Document 0 contains word 3 twice, so its two entries are added.
var counts = SparseMatrix.FromCoordinates<double>(2, 4, [0, 1, 0, 0], [3, 1, 0, 3], [1, 2, 5, 1]);
var scores = new double[2];
Matrix.MultiplyVector(counts, [1, 10, 100, 1000], scores); // [2005, 20]
```

See [sparse matrices](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Sparse-matrices.md)
for other ways to create one, how zeros and NaN behave, and when a dense matrix is faster.

### Singular values and symmetric eigenproblems

Use `SvdFactorization` for wide, rank-deficient or ill-conditioned systems.

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using System.Numerics.Tensors;

var a = new ReadOnlyTensorSpan<double>([1, 0, 1, 0, 1, 1], [2, 3]);
var svd = SvdFactorization.Create(a);
double[] x = svd.Solve([3, 3]); // approximately [1, 1, 2], the shortest solution
NumericMatrix<double> inverse = svd.GetPseudoInverse(); // 3 by 2
var symmetric = new ReadOnlyTensorSpan<int>([2, 1, 1, 2], [2, 2]);
var eigen = SymmetricEigenDecomposition.Create(symmetric);
NumericMatrix<double> q = eigen.GetEigenvectors(); // columns correspond to eigenvalues 1 and 3
```

`SingularValues` is descending. `GetU()` and `GetVT()` return thin factors. Pass `full: true` for complete
orthonormal bases. `Eigenvalues` is ascending. The two triangles of a symmetric matrix must agree, unless you name
[one triangle](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md#symmetric-input) to
read, as in `SymmetricEigenDecomposition.Create(symmetric, Triangle.Lower)`. When only values are needed, use
`SvdFactorization.ComputeSingularValues(a)` or `SymmetricEigenDecomposition.ComputeEigenvalues(symmetric)`.

### Least squares

Use `LeastSquares.Solve(design, response)` for a complete design matrix. Include a column of ones yourself if required.
To reuse the same pivoted Householder QR decomposition for several responses, call `LeastSquares.Create(design)`
once and `Solve(response)` on it for each response. Results include `Coefficients`, `FittedValues`, `Residuals`,
`ResidualNorm`, `ResidualSumOfSquares`, `Rank` and residual `DegreesOfFreedom`.

`LeastSquares.SolveMinimumNorm(design, response)` uses SVD and accepts wide and rank-deficient designs. It reports the
rank retained after truncation. The optional `relativeTolerance` defaults to the larger matrix dimension times 2⁻⁵².
Singular values at or below this fraction of the largest are discarded. The same cutoff applies to `svd.GetRank()`,
`svd.Solve()` and `svd.GetPseudoInverse()`.

### Tensor views

`Matrix.Create` copies a rank-two tensor, taking its dimensions from the view. `AsTensorSpan()` and
`AsReadOnlyTensorSpan()` expose a matrix without copying. They throw an `InvalidOperationException` if its rows are not
contiguous, as in part of a larger matrix. `TryAsTensorSpan` and `TryAsReadOnlyTensorSpan` return false instead. The
read-only matrix exposes only the read-only view.

To compare contiguous and strided views with the span equivalents, run from the repository root.

```shell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- --filter "*TensorSpanBenchmarks*"
```

## Gaussian conditioning

Use `GaussianConditioning` when several uncertain quantities have a joint normal distribution and you observe something
that depends on them. It returns their mean and covariance afterward, and the log density of the observation. Here the
temperature at two sites differs from its forecast by unknown amounts, and a thermometer at the first site reads 5
degrees above.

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

Use `Joint` instead if you have the covariance of the quantities with the observation. `LinearCovariance` and
`JointCovariance` need no reading. See
[how to choose between them, handle a failure and fit a line](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Gaussian-conditioning.md).

## Interpolation and smoothing

Use `Interpolation.Linear` for straight segments, `Interpolation.CubicSpline` for a twice continuously differentiable
curve, or `Interpolation.Pchip` to preserve monotone intervals and plateaus. `Interpolation.Step` holds each value until
the next knot. `Interpolation.Akima` limits the influence of an outlier to nearby intervals. Use
`Interpolation.CubicHermite` if you know the slope at each knot. Supply at least two finite pairs with strictly
increasing knots. Each curve owns its samples and accepts queries in any order.

```csharp
using Axiotypic.Numerics;

var curve = Interpolation.Pchip([0, 1, 3, 4, 6], [1, 2, 5, 5, 7]);
double plateau = curve.Evaluate(3.5); // 5
double[] estimates = curve.Evaluate([3.5, 0, 7], Extrapolation.Clamp); // [5, 1, 7]
double slope = curve.Derivative(3.5); // 0
double area = curve.Integral(3, 4); // 5
double start = curve.Solve(2)[0].Start; // 1, where the curve reaches 2
```

The default result outside the samples is NaN. Use `Extrapolation.Extend` to continue the end polynomial,
`Extrapolation.Clamp` to hold the nearest endpoint or `Extrapolation.Tangent` to follow the slope there.
`Start` and `End` give the first and last knots. Cubic splines use
not-a-knot conditions by default. Pass `SplineBoundaryCondition.Natural` for zero curvature at both ends, or two numbers
for the slopes there. For data that repeat, such as those by time of day, use `SplineBoundaryCondition.Periodic` with
`Extrapolation.Periodic`. `Solve` lists each range of points where the curve has a value.

For equally spaced data, choose a moving average or fit a polynomial in a sliding window.

```csharp
double[] samples = [0, 1, 4, 9, 16, 25, 36];
double[] means = MovingAverage.Simple(samples, 3); // five complete windows
double[] recursive = MovingAverage.Exponential(samples, alpha: 0.25);
double[] smooth = SavitzkyGolay.Filter(samples, windowLength: 5, polynomialOrder: 2);
var slope = SavitzkyGolay.Create(5, 2, derivative: 1, delta: 0.5);
double[] rates = slope.Filter(samples); // approximately [0, 4, 8, 12, 16, 20, 24]
```

`delta` is the positive spacing between samples. The Savitzky–Golay filter accepts finite samples and returns one result
per sample. By default it fits the first and last complete windows to estimate the ends. Padding options include mirror,
nearest, wrap and constant. Odd windows center on the current sample. Even windows center half a step to the right,
with interpolated ends at the original positions. Reuse a filter across signals and pass a destination span to avoid
allocating an output array. For a series, pass `series.AsReadOnlySpan()`.

## Special functions

`SpecialFunctions.LogGamma` returns the natural logarithm of the gamma function, and `SpecialFunctions.Digamma` returns
its derivative. Use them for a density of your own whose shape is unknown. This example finds the log density of a gamma
distribution at 1.5, and how fast it changes with the shape.

```csharp
using Axiotypic.Numerics;

double shape = 2.5, rate = 2, x = 1.5;
double logDensity = (shape * Math.Log(rate)) - SpecialFunctions.LogGamma(shape)
    + ((shape - 1) * Math.Log(x)) - (rate * x);                         // -0.94362
double slope = Math.Log(rate) - SpecialFunctions.Digamma(shape) + Math.Log(x); // 0.39546
```

```fsharp
open Axiotypic.Numerics

let shape, rate, x = 2.5, 2.0, 1.5

let logDensity =
    shape * log rate - SpecialFunctions.LogGamma shape + (shape - 1.0) * log x - rate * x // -0.94362

let slope = log rate - SpecialFunctions.Digamma shape + log x // 0.39546
```

Both accept every positive finite number and return NaN for any other. `LogGamma` keeps its digits next to 1 and 2, where
it is zero. `Digamma` is zero near 1.4616, and next to that point only its absolute error is small.

The distributions in
[Axiotypic.Statistics](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics/README.md)
give other common functions. Import `Axiotypic.Statistics.Distributions` for these calls, which are the same in F#.

| Function | Call |
| --- | --- |
| Regularized lower incomplete gamma, P(a, x) | `new GammaDistribution(a, 1).CumulativeProbability(x)` |
| Regularized upper incomplete gamma, Q(a, x) | `new GammaDistribution(a, 1).UpperProbability(x)` |
| Regularized incomplete beta, Iₓ(a, b) | `new BetaDistribution(a, b).CumulativeProbability(x)` |
| Error function, erf(x) for x ≥ 0 | `2 * new NormalDistribution(0, 1).ProbabilityBetween(0, x * Math.Sqrt(2))` |
| Complementary error function, erfc(x) | `2 * new NormalDistribution(0, 1).UpperProbability(x * Math.Sqrt(2))` |

## Fourier transforms, convolution and correlation

Use `Axiotypic.Numerics.SignalProcessing` for one-dimensional transforms, filtering
and lag statistics. The real transform stores only the nonnegative frequency bins.
Pass the original length when inverting so both odd and even signals round-trip.

```csharp
using Axiotypic.Numerics.SignalProcessing;

double[] samples = [1, 0, -1, 0, 1, 0, -1, 0];
var spectrum = Fourier.RealForward(samples);
var hertz = Fourier.RealFrequencies(samples.Length, spacing: 0.125);
// Bin 2 is 2 Hz and has magnitude 4.
var restored = Fourier.RealInverse(spectrum, samples.Length);
var smooth = Signal.Convolve(samples, [0.25, 0.5, 0.25], ConvolutionMode.Valid);
var acf = Signal.Autocorrelation(samples, maxLag: 3);
```

Reuse `FourierPlan` or `RealFourierPlan` and pass destination spans for repeated
transforms. See [transform conventions, lag alignment and examples](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Signal-processing.md).

## Ordinary differential equations

Use `Axiotypic.Numerics.DifferentialEquations` for scalar and coupled non-stiff initial-value
problems. The default adaptive RK45 method estimates local error and adjusts its step size.
RK23, fixed-step Euler, midpoint and RK4 are also available.

```csharp
using Axiotypic.Numerics.DifferentialEquations;

var result = Ode.Solve((t, y) => -0.5 * y, 0, 1, 10);
if (!result.Succeeded)
{
    throw new InvalidOperationException($"Integration stopped at {result.FinalTime} with {result.Status}.");
}

var halfway = result.Evaluate(5); // approximately exp(-2.5)
```

Use `DenseOutput = false` to retain only the endpoints and detected events. See
[ordinary differential equations](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Differential-equations.md)
for systems, error control, event detection and F# examples.

## Numerical integration

Use `Axiotypic.Numerics.Integration` for double-precision integrals. For samples, supply the observed values first and
either a constant spacing or the coordinates. For a function, `GaussLegendre` uses a fixed number of evaluations and
`GaussKronrod` refines the intervals with the largest estimated errors. The adaptive rule also accepts infinite limits.
`GaussHermite` averages a function over a normal distribution.

```csharp
using Axiotypic.Numerics.Integration;

double[] y = [0, 1, 4, 9, 16];
var area = Integrate.Simpson(y, dx: 1);
var running = Integrate.CumulativeTrapezoid(y);
Span<double> callerStorage = stackalloc double[y.Length];
Integrate.WriteCumulativeTrapezoid(y, callerStorage);
var fixedOrder = Integrate.GaussLegendre(Math.Sin, 0, Math.PI, order: 16);
var average = Integrate.GaussHermite(Math.Exp, mean: 1, standardDeviation: 0.5); // exp(1.125)
var result = Integrate.GaussKronrod(Math.Log, 0, 1);
if (!result.Converged)
{
    throw new InvalidOperationException($"Integration stopped with {result.Status}.");
}
```

Check `EstimatedAbsoluteError` alongside `Value`. Narrow peaks can escape sampling. If you know where a peak, a jump or
a singularity lies, give its position in `IntegrationOptions.Breakpoints`.
See [integration methods, error estimates and examples](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Integration.md).

## Random numbers and sampling

Use `Pcg64Dxsm` for general simulation. Pass the same `IRandomSource` through the calculation to continue its stream.
For secrets, use `System.Security.Cryptography.RandomNumberGenerator`.

`PhiloxStreams.Create(seed, operation, run, job)` constructs a replayable generator for one indexed job. Bayesian
inference, machine learning, regression and
[resampling from a seed](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics/README.md#bootstrap-jackknife-and-permutation-tests)
use separate `RandomStreamOperation` values. Record `PhiloxStreams.Scheme` and the four arguments to reproduce the raw
words. To repeat a simulation, also record the library version and repeat the sampler calls in order.

The following examples use `Axiotypic.Statistics` for the normal distribution and bootstrap.

```csharp
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;

var rng = new Pcg64Dxsm(seed: 12345);
var normal = new NormalDistribution(100, 15);
double value = normal.Sample(rng);
double[] sample = normal.Sample(1000, rng);
double[] means = Bootstrap.Mean(sample, iterations: 10_000, rng: rng);
```

`Bootstrap.Mean` returns one mean per replicate. It draws the original sample size with
replacement. A replicate containing a missing value produces NaN and still consumes all
its draws. You can supply a numeric span, a rank-one tensor or a series.

For parallel simulations, assign a stable child index to each replicate. Workers can then
run in any order. Each generator is mutable and should be used by one caller at a time.

```csharp
var results = new double[1000];
Parallel.For(0, results.Length, i =>
{
    var child = new Philox(seed: 12345, stream: (uint)i);
    results[i] = NormalDistribution.Standard.Sample(child);
});
```

Both generators accept a non-negative integer seed up to 128 bits. With no arguments they choose a fresh 128-bit seed.
Save the generator type, `Seed` and `Stream`, then replay the same calls on a new instance. A null stream selects the
root. Child zero is a separate stream.

For an existing `System.Random`, use `RandomSource.FromRandom(random)`. Keep the same adapter to preserve any saved
32-bit half. Replay depends on the supplied implementation and runtime.

| Operation | Result |
| --- | --- |
| `NextUInt64()`, `NextUInt32()` | A full unsigned word |
| `NextBinomial(trials, probability)` | Success count in independent trials, including zero trials |
| `NextPoisson(mean)` | Event count for a non-negative mean up to `int.MaxValue`. An unrepresentable draw throws. |
| `NextDouble()`, `NextSingle()` | Uniform in [0, 1), with 53 or 24 random bits |
| `NextInt32(min, max)`, `NextInt64(min, max)` | Uniform in [min, max), with min defaulting to zero |
| `NextUInt32(max)`, `NextUInt64(max)` | Uniform in [0, max) |
| `Fill(destination)` | Consecutive words or uniforms in a span or tensor span of `ulong`, `uint`, `double` or `float` |
| `Shuffle(span)` | In-place Fisher–Yates shuffle |
| `distribution.Sample(destination, rng)` | Consecutive samples in a span or tensor span of `double` for continuous distributions or `int` for counts |

### Reproducing a stream

The streams follow NumPy's [PCG64DXSM](https://numpy.org/doc/stable/reference/random/bit_generators/pcg64dxsm.html)
and [Philox4x64-10](https://numpy.org/doc/stable/reference/random/bit_generators/philox.html).
For a child stream, the equivalent NumPy seed is `np.random.SeedSequence(seed, spawn_key=(stream,))`.
The raw words, uniform draws, bounded integers and one-dimensional shuffle have exact reference
vectors. The 32-bit stream consumes the low half first and saves the upper half across 64-bit
calls. Bounded integers use rejection sampling, so the number of words consumed can vary.

`Pcg64Dxsm.Advance(n)` skips 64-bit words. `Philox.AdvanceBlocks(n)` finishes the current
four-word block by discarding any unused words, then skips n blocks. Both discard any saved
32-bit half. Calling either method with zero still discards buffered values.

Sampling from a continuous distribution applies `Quantile` to uniform draws, redrawing zero. Scalar, array, span and
tensor calls consume the same sequence. Tensors fill in row-major order, even when the storage is strided. If a source
throws, a span or tensor keeps the preceding draws.

NumPy's specialized distribution samplers can consume different draws. To compare in Python, apply SciPy's `ppf` to
the same uniforms. Floating-point quantiles can differ slightly across platforms.

The NumPy sequence checks do not cover `NextBinomial` or `NextPoisson`. Both can consume a variable number of words.
Zero trials, probabilities of zero or one and a Poisson mean of zero consume none.

### Halton points

Use `HaltonSequence` to sample a box for integration or simulation. It gives the same point order as
[SciPy's Halton sequence](https://docs.scipy.org/doc/scipy/reference/generated/scipy.stats.qmc.Halton.html) with
`scramble=False`. Point zero is the origin. Each coordinate reads the index in a different prime base (2, 3, 5, …)
and reverses its digits after the radix point. For instance, 3 in base 3 is 10, so the second coordinate of point 3
is 0.01 in base 3, or 1/9.

Each row holds one point. To map a coordinate `u` to an interval, use `lower + (upper - lower) * u`. These examples
draw four points, then map the next point to the rectangle [−1, 1) × [2, 5). To estimate an integral over this
rectangle, average the function values at the mapped points and multiply by the area, 6.

```csharp
using Axiotypic.Numerics.RandomNumbers;

var sequence = new HaltonSequence(dimension: 2);
var rows = new double[4 * sequence.Dimension];
sequence.Fill(rows);
Span<double> point = stackalloc double[2];
sequence.Fill(point);
var x = -1 + 2 * point[0];
var y = 2 + 3 * point[1];
```

```fsharp
open System
open Axiotypic.Numerics.RandomNumbers

let sequence = HaltonSequence(2)
let rows = Array.zeroCreate<float>(4 * sequence.Dimension)
sequence.Fill(Span<float>(rows))
let point = Array.zeroCreate<float> 2
sequence.Fill(Span<float>(point))
let x = -1.0 + 2.0 * point[0]
let y = 2.0 + 3.0 * point[1]
```

Choose 1 to 64 dimensions. Each `Fill` takes a whole number of rows and continues where the previous call stopped.
To resume later, pass the saved `NextIndex` as `startIndex` to a new sequence of the same dimension. After index
`long.MaxValue`, `NextIndex` is null. A batch that would pass the end fails before writing any points.

Coordinates round to the nearest `double` in [0, 1). Large indices can give the same rounded value. Scaling to a box
can round a result up to the upper bound. In higher dimensions pairs of coordinates can form stripes. For example,
while the index is smaller than both bases, both coordinates are proportional to it. Check projections that matter
to your calculation. The points are dependent, so the usual standard error for independent draws does not apply.

### Sobol points for integration and simulation

Use `SobolSequence` to spread points over a unit cube of 1 to 64 dimensions. For example, estimate the integral of
`x * y` over the unit square by averaging its values at 1,024 points. The estimate is about 0.249516. The exact integral
is 1/4.

```csharp
using Axiotypic.Numerics.RandomNumbers;

var sequence = new SobolSequence(2);
var points = new double[1024 * sequence.Dimension];
sequence.FillBlock(points);

double sum = 0;
for (var row = 0; row < 1024; row++)
{
    sum += points[2 * row] * points[2 * row + 1];
}

double estimate = sum / 1024;
```

```fsharp
open System
open Axiotypic.Numerics.RandomNumbers

let sequence = SobolSequence(2)
let points = Array.zeroCreate<float>(1024 * sequence.Dimension)
sequence.FillBlock(Span<float>(points))

let estimate =
    seq { 0 .. 1023 }
    |> Seq.averageBy (fun row -> points[2 * row] * points[2 * row + 1])
```

Each row is one point. Row `i`, coordinate `j` is at `i * Dimension + j`, counting both from zero. `Fill` accepts any
number of complete rows, including one point at a time. Both calls continue at `NextIndex`. To resume elsewhere, pass
that index as `startIndex` to a new sequence of the same dimension.

`FillBlock` requires a power of two rows and a starting index divisible by that row count. For example, blocks of
1,024 points can start at 0, 1,024 or 2,048. In each coordinate, exactly one point falls in each of the 1,024 equal
half-open intervals of [0, 1). This samples the full range of each variable, which can reduce integration error. Keep
the origin and all intermediate points to preserve balance. The points are deterministic, so the usual standard error
for independent draws does not apply.

The sequence starts at the origin in Gray code order and uses 53 bits per coordinate. All values are exact multiples
of 2⁻⁵³ below one. Indices run from 0 through 2⁵³ − 1. A request past the end throws `InvalidOperationException` before
writing any points. At exhaustion, `NextIndex` equals `SobolSequence.PointCount`.

The coordinates match the first 64 dimensions of unscrambled
[SciPy Sobol](https://docs.scipy.org/doc/scipy/reference/generated/scipy.stats.qmc.Sobol.html) with `bits=53`.
Both use [Joe and Kuo's direction numbers](https://web.maths.unsw.edu.au/~fkuo/sobol/) from `new-joe-kuo-6.21201`.
The package includes the authors' BSD license in `THIRD-PARTY-NOTICES.txt`.

## Optimization and root finding

Use `Axiotypic.Numerics.Optimization` for double-precision searches. `Lbfgs.Minimize` seeks a local minimum of a smooth
function. Supply a callback that returns the loss and fills a gradient span. For lower or upper bounds on
individual parameters, pass the same callback to `LbfgsB.Minimize`. Equal bounds fix a parameter.

`LevenbergMarquardt.Minimize` fits a nonlinear model by minimizing half the sum of squared residuals. Supply the
residuals and their row-major Jacobian, or supply just the residuals and let the solver estimate derivatives by finite
differences. Use `LevenbergMarquardt.MinimizeBounded` to keep every evaluation within parameter limits. The result
identifies which bounds the fit reached. To let a caller stop either fit, pass options (or `null` for the defaults) and
a `CancellationToken` as the last two arguments.

`ScalarMinimization.Brent` minimizes a unimodal function on a closed interval.
`RootFinding.Brent` and `RootFinding.Bisection` find a zero of a continuous function.
Choose an interval where the function has opposite signs at the endpoints or is zero at one of them.

```csharp
using Axiotypic.Numerics.Optimization;

var root = RootFinding.Brent(x => Math.Cos(x) - x, 0, 1);
var minimum = ScalarMinimization.Brent(x => x + 2 / x, 0.1, 10);
```

Check `Converged` and `Status` before using the estimate. Each result includes the iteration
count and number of evaluations. Scalar results also report the final interval.
See [solver examples and tolerances](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Optimization.md).

[Batch losses](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Optimization.md#batch-losses)
compute half-squared error or binary and multiclass cross-entropy from logits. They return
the mean or sum and write derivatives with respect to scores into a reusable buffer.
For [mini-batch training](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Optimization.md#stochastic-gradient-updates),
create a rule with `Optimizers.Sgd` or `Optimizers.Adam`. Call `Start` with the initial
`float` or `double` parameters, then pass each gradient to `Step`. The state supports
frozen blocks, global norm clipping, per-step learning rates and independent copies for replay.

The losses and `Start` accept only `float` and `double`. In generic code, check `Losses.IsSupported<T>()` and
`StochasticOptimizer.IsSupported<T>()` before you allocate a gradient. See
[how to choose a precision](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Optimization.md#choose-a-precision-in-generic-code)
in C# and F#.

## Missing values

`NaInt<T>`, `NaFloat<T>` and `NaValue<T>` hold a value or NA. `NaFloat<T>` uses NaN for NA. `NaValue<T>` stores a
separate flag, so a
[decimal series](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md#series-storage)
can use the full decimal range. It also works for types such as `string` and `bool`. `NaValue<T>`, `Trilean` and
`DateTime64` come from
[Axiotypic.Core](https://github.com/axiotypic/axiotypic-dotnet/blob/main/core/src/Axiotypic.Core/README.md), in the
`Axiotypic` namespace.

`NaInt<T>` reserves `T.MaxValue` for NA. The constructor, `FromValue`, `Parse` and both implicit inputs (`T` and
`T?`) reject that integer with `ArgumentOutOfRangeException`. A nullable input with no value becomes NA. Use
`TryFromValue` to check an integer before storing it. If the maximum is real data, choose a representation that can
hold it, such as `NaInt<long>` for an `int`.

```csharp
using Axiotypic.Numerics;

bool accepted = NaInt<int>.TryFromValue(int.MaxValue, out var value); // false
int? input = null;
NaInt<int> missing = input; // NA
```

```fsharp
open Axiotypic.Numerics

let accepted, value = NaInt<int>.TryFromValue System.Int32.MaxValue // false
let missing: NaInt<int> = NaInt<int>.op_Implicit (System.Nullable<int>()) // NA
```

Arithmetic or a checked conversion that reaches the reserved integer throws `OverflowException`. A saturating or
truncating conversion gives `T.MaxValue - 1` instead. Division and remainder by zero give NA.

`default` is 0 for `NaInt<T>` and `NaFloat<T>`, and NA for `NaValue<T>`.

`CopySign` returns NA when the value or the sign is NA. With a plain `double`, it copies the sign bit of a NaN.

`==` is false when either side is NA, but `Equals` treats two NA values as equal. `<` and `>` are also false for NA in
`NaInt<T>` and `NaFloat<T>`, while `NaValue<T>` orders NA before every other value.
