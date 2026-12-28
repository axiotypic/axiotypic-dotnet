// Run with dotnet fsi --warnaserror+ --exec docs/machine-learning-reference.fsx after a Release build.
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

let x = [| -1.; 0.; 1. |]
let y = [| 1.; 4.; 4. |]
let query = 2.

let solve (rows: int) (values: double[]) (targets: double[]) =
    let matrix = ReadOnlyTensorSpan<double>(values, ReadOnlySpan<nativeint>([| nativeint rows; 2n |]))
    let qr = QrFactorization.Create(&matrix, pivotColumns = true)
    qr.Solve(ReadOnlySpan<double>(targets))

let predict (beta: double[]) z = beta[0] + beta[1] * z

// The intercept is column zero. Extra rows encode the square roots of the penalties.
let design =
    [|
        for v in x do
            yield! [| 1.; v |]
    |]
let ols = solve 3 design y
check "Least squares" 6. (predict ols query)

let standardizedRidge () =
    let features = Tensor.Create(x, ReadOnlySpan<nativeint>([| 3n; 1n |]))
    let samples = features.AsReadOnlyTensorSpan()
    let scale = Array.zeroCreate<double> 1
    TensorStatistics.PopulationStandardDeviation(&samples, 0, Span<double>(scale))
    check "Population scale" (sqrt (2. / 3.)) scale[0]
    // The training mean is zero. Penalize only the standardized slope, with lambda = 3.
    let rows =
        [|
            for v in x do
                yield! [| 1.; v / scale[0] |]
        |]
    let beta = solve 4 (Array.append rows [| 0.; sqrt 3. |]) (Array.append y [| 0. |])
    check "Standardized ridge" 4.5 (predict beta (query / scale[0]))

standardizedRidge ()

// Penalizing both raw coefficients with lambda = 1 gives the same mean as the linear GP below.
let ridge = solve 5 (Array.append design [| 1.; 0.; 0.; 1. |]) (Array.append y [| 0.; 0. |])
check "Ridge including intercept" (17. / 4.) (predict ridge query)

let dot (a: double[]) (b: double[]) = TensorPrimitives.Dot<double>(ReadOnlySpan<double>(a), ReadOnlySpan<double>(b))

let linearGaussianProcess () =
    let kernel a b = 1. + a * b
    let gram =
        Array.init 9 (fun index ->
            let i, j = index / 3, index % 3
            kernel x[i] x[j] + (if i = j then 1. else 0.))
    let matrix = ReadOnlyTensorSpan<double>(gram, ReadOnlySpan<nativeint>([| 3n; 3n |]))
    let factor = CholeskyFactorization.Create(&matrix)
    let cross = Array.map (kernel query) x
    let alpha = factor.Solve(ReadOnlySpan<double>(y))
    let projection = factor.Solve(ReadOnlySpan<double>(cross))
    let variance = kernel query query - dot cross projection
    check "GP mean" (17. / 4.) (dot cross alpha)
    check "Latent variance" (19. / 12.) variance
    check "Observation variance" (31. / 12.) (variance + 1.)

linearGaussianProcess ()

// Query both training points. Observation noise enters the training diagonal only once.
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
    let logLikelihood = -0.5 * (dot y alpha + factor.LogDeterminant()) - log (2. * Math.PI)
    check "Log marginal likelihood" (-1. - log 2. / 2. - log (2. * Math.PI)) logLikelihood

    // Compute both predictions together. V = L⁻¹ B and the latent covariance is K − VᵀV.
    let cross = [| 1.; covariance; covariance; 1. |]
    let b = ReadOnlyTensorSpan<double>(cross, ReadOnlySpan<nativeint>(shape))
    let means = Array.zeroCreate<double> 2
    Matrix.MultiplyVector(&b, ReadOnlySpan<double>(alpha), Span<double>(means), 1., 0., true)
    check "First mean" 0.5 means[0]
    check "Second mean" -0.5 means[1]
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
