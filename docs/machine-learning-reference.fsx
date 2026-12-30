// Check the arithmetic behind the MachineLearning examples using the numerical libraries directly.
// From the repository root, build the project that supplies the Release assemblies and run this file.
// dotnet build numerics/test/Axiotypic.Statistics.Tests/Axiotypic.Statistics.Tests.csproj -c Release
// dotnet fsi --warnaserror+ --exec docs/machine-learning-reference.fsx
#I "../numerics/test/Axiotypic.Statistics.Tests/bin/Release/net11.0"
#r "System.Numerics.Tensors.dll"
#r "Axiotypic.Collections.dll"
#r "Axiotypic.Numerics.dll"
#r "Axiotypic.DataFrames.dll"
#r "Axiotypic.Statistics.dll"

open System
open System.Numerics.Tensors
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Numerics.LinearAlgebra

let check label expected actual =
    if not (Double.IsFinite actual) || abs (actual - expected) > 1e-12 then
        failwithf "%s expected %.15g, got %.15g" label expected actual
    printfn "%s = %.12g" label actual

// One input per row. The three targets have mean 3. The query is a new row outside the training range.
let x = [| -1.; 0.; 1. |]
let y = [| 1.; 4.; 4. |]
let query = 2.

// Read pairs of values in row order. QR rewrites the least squares problem as a triangular system.
// The solution has two entries in the original column order, the intercept and the slope.
let solve (rows: int) (values: double[]) (targets: double[]) =
    let matrix = ReadOnlyTensorSpan<double>(values, ReadOnlySpan<nativeint>([| nativeint rows; 2n |]))
    let qr = QrFactorization.Create(&matrix, pivotColumns = true)
    qr.Solve(ReadOnlySpan<double>(targets))

let predict (beta: double[]) z = beta[0] + beta[1] * z

// The row [1, x] gives a prediction of intercept + slope × x. The inputs sum to zero, so the intercept
// is the target mean. The slope is the sum of x × y divided by the sum of x², or 3/2.
let design =
    [|
        for v in x do
            yield! [| 1.; v |]
    |]
let ols = solve 3 design y
check "Least squares" 6. (predict ols query)

// Ridge adds a cost for a large slope. First put the inputs in units of their population standard
// deviation. The squared inputs now sum to 3. A penalty of 3 doubles the denominator for the slope,
// so in the original units the slope falls from 1.5 to 0.75. At 2 the prediction is 3 + 2 × 0.75.
let standardizedRidge () =
    let features = Tensor.Create(x, ReadOnlySpan<nativeint>([| 3n; 1n |]))
    let samples = features.AsReadOnlyTensorSpan()
    let scale = Array.zeroCreate<double> 1
    TensorStatistics.PopulationStandardDeviation(&samples, 0, Span<double>(scale))
    check "Population scale" (sqrt (2. / 3.)) scale[0]
    // The mean is zero, so division alone standardizes this column. An extra row [0, √3] with target 0
    // adds (√3 × slope)² to the sum of squared errors, leaving the intercept free.
    let rows =
        [|
            for v in x do
                yield! [| 1.; v / scale[0] |]
        |]
    let beta = solve 4 (Array.append rows [| 0.; sqrt 3. |]) (Array.append y [| 0. |])
    check "Standardized ridge" 4.5 (predict beta (query / scale[0]))

standardizedRidge ()

// On the original inputs, add a unit penalty for each coefficient. The intercept is now 9/(3 + 1)
// and the slope is 3/(2 + 1). Their prediction at 2 is 9/4 + 2 = 17/4.
let ridge = solve 5 (Array.append design [| 1.; 0.; 0.; 1. |]) (Array.append y [| 0.; 0. |])
check "Ridge including intercept" (17. / 4.) (predict ridge query)

let dot (a: double[]) (b: double[]) = TensorPrimitives.Dot<double>(ReadOnlySpan<double>(a), ReadOnlySpan<double>(b))

// A Gaussian process (GP) describes a distribution over functions. Here the functions are straight
// lines whose intercept and slope are independent, each with a standard normal distribution.
// The covariance between function values at a and b is therefore 1 + a × b. Independent measurement
// noise of variance 1 adds 1 to each diagonal entry of the training covariance matrix.
let linearGaussianProcess () =
    let kernel a b = 1. + a * b
    let gram =
        Array.init 9 (fun index ->
            let i, j = index / 3, index % 3
            kernel x[i] x[j] + (if i = j then 1. else 0.))
    let matrix = ReadOnlyTensorSpan<double>(gram, ReadOnlySpan<nativeint>([| 3n; 3n |]))
    let factor = CholeskyFactorization.Create(&matrix)
    // Each entry of cross is the covariance of the function at the query with one training value.
    // Use the Cholesky factor to solve two systems with the same training covariance matrix.
    // Solving for the targets gives alpha. Its dot product with cross is the predicted mean.
    // Solving for cross gives projection. Its dot product with cross is the reduction in variance.
    let cross = Array.map (kernel query) x
    let alpha = factor.Solve(ReadOnlySpan<double>(y))
    let projection = factor.Solve(ReadOnlySpan<double>(cross))
    let variance = kernel query query - dot cross projection
    check "GP mean" (17. / 4.) (dot cross alpha)
    // The latent variance describes the line itself. A new observation adds fresh measurement noise.
    check "Latent variance" (19. / 12.) variance
    check "Observation variance" (31. / 12.) (variance + 1.)

linearGaussianProcess ()

// Now take two inputs one unit apart. The squared exponential kernel gives nearby inputs more
// similar function values. Choose the length scale so their covariance is exp(−ln 2) = 1/2.
// Each function value has variance 1 and each independent measurement error has variance 1/2.
let squaredExponentialGaussianProcess () =
    let lengthScale = 1. / sqrt (2. * log 2.)
    let covariance = exp (-0.5 / (lengthScale * lengthScale))
    let noiseVariance = 0.5
    let diagonal = 1. + noiseVariance
    let gram = [| diagonal; covariance; covariance; diagonal |]
    let shape = [| 2n; 2n |]
    let matrix = ReadOnlyTensorSpan<double>(gram, ReadOnlySpan<nativeint>(shape))
    let factor = CholeskyFactorization.Create(&matrix)
    let y = [| 1.; -1. |]
    let alpha = factor.Solve(ReadOnlySpan<double>(y))
    // The log marginal likelihood measures how well the model accounts for the two targets.
    // The quadratic term measures their size relative to the covariance. The log determinant
    // accounts for the spread of the distribution. The last term normalizes a two-dimensional density.
    let logLikelihood = -0.5 * (dot y alpha + factor.LogDeterminant()) - log (2. * Math.PI)
    check "Log marginal likelihood" (-1. - log 2. / 2. - log (2. * Math.PI)) logLikelihood

    // Predict the function at the same two inputs. New measurement errors are independent of the
    // old ones, so the cross-covariance B contains just the kernel values K, without observation noise.
    let cross = [| 1.; covariance; covariance; 1. |]
    let b = ReadOnlyTensorSpan<double>(cross, ReadOnlySpan<nativeint>(shape))
    let means = Array.zeroCreate<double> 2
    Matrix.MultiplyVector(&b, ReadOnlySpan<double>(alpha), Span<double>(means), 1., 0., true)
    check "First mean" 0.5 means[0]
    check "Second mean" -0.5 means[1]
    // If the training covariance is L times its transpose, solve L V = B. Subtract VᵀV from K
    // to get the uncertainty left after observing the targets. The diagonal gives the two variances.
    // The off-diagonal entry measures how the remaining deviations tend to vary together.
    let projection = Array.zeroCreate<double> 4
    let output = TensorSpan<double>(projection, ReadOnlySpan<nativeint>(shape))
    factor.SolveLowerMany(&b, &output)
    let v = ReadOnlyTensorSpan<double>(projection, ReadOnlySpan<nativeint>(shape))
    let latent = Array.copy cross
    let c = TensorSpan<double>(latent, ReadOnlySpan<nativeint>(shape))
    Matrix.SymmetricRankK(&v, &c, -1., 1., Triangle.Lower, false)
    check "First latent variance" (5. / 16.) latent[0]
    check "Second latent variance" (5. / 16.) latent[3]
    check "Latent cross-covariance" (1. / 16.) latent[1]
    check "Symmetry" latent[1] latent[2]
    check "New observation variance" (13. / 16.) (latent[0] + noiseVariance)

squaredExponentialGaussianProcess ()
