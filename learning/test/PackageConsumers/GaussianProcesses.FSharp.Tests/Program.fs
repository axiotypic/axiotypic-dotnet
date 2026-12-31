// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Fits, predicts and reads the variances. The package checks also publish this program trimmed, with Native AOT and for
// the browser, and every form must print the same lines. The last bits of a sum can depend on the vector instructions
// that a form uses, so a result is checked to a tolerance and printed with six decimals.
//
// It uses no printf, no interpolated string, and no union or record of its own. All of them use reflection, and the
// trimmer and the Native AOT compiler both warn about it.

open System
open System.Globalization
open System.IO
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.GaussianProcesses
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.GaussianProcesses

let text (value: float) = value.ToString("R", CultureInfo.InvariantCulture)
let decimals (value: float) = value.ToString("F6", CultureInfo.InvariantCulture)

let near (label: string) (expected: float[]) (tolerance: float[]) (actual: float[]) =
    if actual.Length <> expected.Length then failwith (label + ": expected another number of values.")

    for i in 0 .. expected.Length - 1 do
        // The comparison is false for NaN, so NaN fails too.
        if not (abs (actual[i] - expected[i]) <= tolerance[i]) then
            let found = text expected[i] + ", found " + text actual[i]
            failwith (label + ": expected element " + i.ToString() + " to be " + found + ".")

    Console.WriteLine(label + ": " + String.Join(", ", Array.map decimals actual))

let matrix columns (values: float[]) =
    Tensor.Create(values, ReadOnlySpan<nativeint>([| nativeint (values.Length / columns); nativeint columns |]))

// The case "constant+linear+squared-exponential, medium noise, three-columns" from exact_gaussian_process.json in the
// tests of the library. scikit-learn calculated the expected values. The README beside that file derives the tolerances.
// The second and fourth queries are the same.
let x =
    [|
        [| -1.06; 1.23; 0.22 |]
        [| -1.56; 0.12; 1.58 |]
        [| 1.63; -2.17; 2.09 |]
        [| -2.74; -2.69; 0.99 |]
        [| -2.91; -1.86; 1.98 |]
        [| 2.64; 1.34; 1.11 |]
        [| 0.38; -1.2; -1.56 |]
        [| -1.73; 2.24; -2.34 |]
        [| -0.85; 0.13; 0.36 |]
        [| 1.21; -0.28; 0.42 |]
        [| 1.95; -0.85; 2.71 |]
        [| 1.57; -2.04; 0.9 |]
        [| -1.64; 0.43; -2.79 |]
        [| -0.75; 2.62; 2.64 |]
    |]
    |> Array.concat
    |> matrix 3

let y = [| 2.; 0.85; 3.26; 1.47; 0.39; 3.89; -0.06; -0.71; 1.86; 2.79; 1.71; 2.09; 0.7; 1.71 |]

let queries =
    [|
        [| -1.06; 1.23; 0.22 |]
        [| 0.16; -1.77; 1.95 |]
        [| -2.95; 0.72; -2.44 |]
        [| 0.16; -1.77; 1.95 |]
        [| 4.5; 4.5; 4.5 |]
    |]
    |> Array.concat
    |> matrix 3

let mean = [| 1.8802065142234747; 2.066991252341083; -0.257445082614459; 2.066991252341083; 4.2643640581929665 |]
let meanTolerance = [| 1.51e-12; 1.84e-12; 2.35e-12; 1.84e-12; 4.16e-12 |]

let latentVariance =
    [| 0.2540459090193448; 1.9370090216763762; 2.1359964138083303; 1.9370090216763762; 5.2827675130229395 |]

let latentTolerance = [| 1.56e-12; 2.32e-12; 3.77e-12; 2.32e-12; 1.18e-11 |]

let observationVariance =
    [| 0.5540459090193446; 2.2370090216763767; 2.4359964138083314; 2.2370090216763767; 5.582767513022937 |]

let observationTolerance = [| 1.64e-12; 2.4e-12; 3.85e-12; 2.4e-12; 1.19e-11 |]

let covariance =
    [|
        [|
            0.25404590901934476
            -0.0018288367043806097
            0.02878086860418705
            -0.0018288367043806097
            0.05186438910643787
        |]
        [| -0.0018288367043806097; 1.937009021676376; -0.016705330424819476; 1.937009021676376; -0.017708031053503603 |]
        [| 0.02878086860418705; -0.016705330424819476; 2.1359964138083303; -0.016705330424819476; -0.6163550788170902 |]
        [| -0.0018288367043806097; 1.937009021676376; -0.016705330424819476; 1.937009021676376; -0.017708031053503603 |]
        [| 0.05186438910643787; -0.017708031053503603; -0.6163550788170902; -0.017708031053503603; 5.282767513022925 |]
    |]

let kernel =
    Kernels.Constant(variance = 2.5)
    + Kernels.Linear(variance = 0.7)
    + Kernels.SquaredExponential(variance = 1.8, lengthScale = 0.9)

let model = GaussianProcessRegressors.Exact(kernel, noiseVariance = 0.3).Fit(x, y)
near "log marginal likelihood" [| -25.756948316093943 |] [| 2.64e-12 |] [| model.LogMarginalLikelihood |]
near "mean" mean meanTolerance (model.Predict queries)

let latent = model.PredictLatent queries
near "latent mean" mean meanTolerance (latent.Mean.ToArray())
near "latent variance" latentVariance latentTolerance (latent.Variance.ToArray())

let observations = model.PredictObservations queries
near "observation mean" mean meanTolerance (observations.Mean.ToArray())
near "observation variance" observationVariance observationTolerance (observations.Variance.ToArray())

let joint = model.PredictJointLatent queries
near "joint mean" mean meanTolerance (joint.Mean.ToArray())

for i in 0 .. covariance.Length - 1 do
    let row = Array.zeroCreate<float> covariance.Length

    for j in 0 .. row.Length - 1 do
        row[j] <- joint.Covariance[[| nativeint i; nativeint j |]]

    let tolerance = latentTolerance |> Array.map (fun value -> sqrt (value * latentTolerance[i]))
    near ("joint covariance " + i.ToString()) covariance[i] tolerance row

let checkCancellation () =
    use source = new CancellationTokenSource()
    let token = source.Token
    let view = queries.AsReadOnlyTensorSpan()
    let means = Array.zeroCreate<float> mean.Length
    let variances = Array.zeroCreate<float> mean.Length

    model.PredictInto(&view, means, token)
    if not (latent.Mean.SequenceEqual(means)) then failwith "The means changed."

    model.PredictLatentInto(&view, means, variances, token) |> ignore
    if not (latent.Variance.SequenceEqual(variances)) then failwith "The latent variances changed."

    model.PredictObservationsInto(&view, means, variances, token) |> ignore
    if not (observations.Variance.SequenceEqual(variances)) then failwith "The observation variances changed."

    let prediction = model.PredictLatent(queries, cancellationToken = token)
    let observed = model.PredictObservations(queries, token)
    let together = model.PredictJointLatent(queries, token)
    if not (prediction.Mean.SequenceEqual(model.Predict(queries, token))) then failwith "The means differ."
    if not (observed.Variance.SequenceEqual(variances)) then failwith "The observation variances differ."
    if not (joint.Mean.SequenceEqual(together.Mean)) then failwith "The joint means changed."

    source.Cancel()

    try
        model.PredictLatent(queries, token) |> ignore
        failwith "The prediction ignored cancellation."
    with :? OperationCanceledException as error when error.CancellationToken = token ->
        ()

checkCancellation ()

// With a constant kernel of variance 1 and noise s, three responses leave the variance s / (3 + s). Here s is 2^-40, so
// the subtraction 1 - 3 / (3 + s) loses about 12 of 16 digits. The model then uses its higher-precision arithmetic.
let noise = Math.ScaleB(1., -40)

let level =
    GaussianProcessRegressors
        .Exact(Kernels.Constant(variance = 1.), noise)
        .Fit(matrix 1 [| 0.; 1.; 2. |], [| 1.; 2.; 6. |])

[| level.PredictLatent(matrix 1 [| 5. |]).Variance[0] / noise |]
|> near "variance with little noise, per unit of noise" [| 1. / (3. + noise) |] [| 1e-12 |]

// A line whose intercept and slope have prior variances of 10,000, with an exponential covariance around it. The tests of
// the library derive the values.
let line =
    let means = [| 0.; 0. |]
    let variances = [| 10_000.; 10_000. |]
    let trend = LinearTrend.Independent(means, variances)
    let around = Kernels.Exponential(variance = 3., lengthScale = 10.)

    GaussianProcessRegressors
        .Exact(around, noiseVariance = 0., trend = trend)
        .Fit(matrix 1 [| 10.; 20.; 30. |], [| 6.09; 8.81; 10.66 |])

let trended = line.PredictLatent(matrix 1 [| 10.1; 15. |])
near "uncertain trend mean" [| 6.11702320766802; 7.437080793713062 |] [| 1e-12; 1e-12 |] (trended.Mean.ToArray())

near
    "uncertain trend variance"
    [| 0.05926101682609609; 1.4104661717692484 |]
    [| 1e-12; 1e-12 |]
    (trended.Variance.ToArray())

// The same call accepts coefficients that are correlated or known.
let slope =
    let means = [| 2.; 0. |]
    let related = LinearTrend.Correlated(means, matrix 2 [| 1.; 0.5; 0.5; 1. |])

    GaussianProcessRegressors
        .Exact(Kernels.Constant(variance = 0.), noiseVariance = 1., trend = related)
        .Fit(matrix 1 [| 0. |], [| 4. |])

near "correlated trend mean" [| 3.5 |] [| 1e-12 |] (slope.Predict(matrix 1 [| 1. |]))
let slopeVariance = slope.PredictLatent(matrix 1 [| 1. |]).Variance.ToArray()
near "correlated trend variance" [| 15. / 8. |] [| 1e-12 |] slopeVariance

// An unknown overall variance and three length scales. Numerical integration in Python with 30 digits gave the values.
let places = matrix 1 [| 1.; 2.; 3.; 5.; 8.; 9. |]
let differences = [| 0.8; 1.1; 0.3; -1.2; -0.4; 0.2 |]
let newPlaces = matrix 1 [| 4.; 12. |]

let averageWith (scale: float) (responses: float[]) =
    let candidates =
        [| 1.; 3.; 10. |] |> Array.map (fun length -> Kernels.Exponential(variance = 1., lengthScale = length))

    let equal = [| 1.; 1.; 1. |]
    let prior = VarianceScalePrior(degreesOfFreedom = 4., scale = scale)

    GaussianProcessRegressors
        .UnknownScale(candidates, equal, relativeNoiseVariance = 0.1, scale = prior)
        .Fit(places, responses)

let averaged = averageWith 1. differences

averaged.Candidates
|> Seq.map _.PosteriorMass
|> Seq.toArray
|> near "averaged masses" [| 0.38138244936464693; 0.42675855658762239; 0.19185899404773068 |] [| 1e-12; 1e-12; 1e-12 |]

near "averaged likelihood" [| -7.4068332202809209 |] [| 1e-12 |] [| averaged.LogMarginalLikelihood |]
let measured = averaged.PredictJointObservations(newPlaces)
near "averaged mean" [| -0.29932534252236078; 0.026565399263412441 |] [| 1e-12; 1e-12 |] (measured.Mean.ToArray())

let covariances = [| for i, j in [ 0n, 0n; 0n, 1n; 1n, 1n ] -> measured.Covariance[[| i; j |]] |]

near
    "averaged covariance"
    [| 0.562660570567912; -0.00037834549426618138; 0.95826005352993909 |]
    [| 1e-12; 1e-12; 1e-12 |]
    covariances

let draws = measured.Sample(1000, Philox(1UL))
near "averaged draws" [| 1000.; 2. |] [| 0.; 0. |] [| float draws.Count; float (draws.Draw(999).Length) |]

let checkJointCancellation (predict: CancellationToken -> JointStudentTPrediction) =
    use source = new CancellationTokenSource()
    let token = source.Token
    source.Cancel()

    try
        predict token |> ignore
        failwith "The joint prediction ignored cancellation."
    with :? OperationCanceledException as error when error.CancellationToken = token ->
        ()

    use retry = new CancellationTokenSource()
    let prediction = predict retry.Token
    if not (measured.Mean.SequenceEqual(prediction.Mean)) then failwith "The joint means changed."

checkJointCancellation (fun token -> averaged.PredictJointLatent(newPlaces, token))
checkJointCancellation (fun token -> averaged.PredictJointObservations(newPlaces, cancellationToken = token))

// The prior matters with six rows: four times the scale widens the interval. In other units nothing else changes.
let intervalOf (model: UnknownScaleGaussianProcessModel) =
    model.PredictLatent(newPlaces).GetInterval(query = 0, level = 0.9)

let struct (lower, upper) = intervalOf averaged
let struct (wideLower, wideUpper) = intervalOf (averageWith 4. differences)
near "prior sensitivity" [| 2.183; 2.936 |] [| 5e-4; 5e-4 |] [| upper - lower; wideUpper - wideLower |]

let struct (tinyLower, tinyUpper) =
    intervalOf (averageWith 1e-300 (differences |> Array.map (fun value -> value * 1e-150)))

near "other units" [| lower; upper |] [| 1e-12; 1e-12 |] [| tinyLower / 1e-150; tinyUpper / 1e-150 |]

// The length scale with the highest likelihood. scikit-learn 1.10.0 gave the values, at a root of its derivative.
let estimate =
    let hours = [| 0. .. 7. |]
    let start = Kernels.SquaredExponential(variance = 1., lengthScale = 1.)

    GaussianProcessRegressors
        .EstimatedLengthScale(start, noiseVariance = 0.01)
        .Fit(matrix 1 hours, Array.map sin hours)
        .LengthScaleEstimate
    |> nonNull

if not estimate.Converged then failwith "The search did not converge."
near "estimated length scale" [| 1.7986119959747415 |] [| 4e-7 |] [| estimate.LengthScale |]

near
    "estimated likelihood"
    [| -6.735730647069149; -3.901575651105034 |]
    [| 1e-11; 1e-11 |]
    [| estimate.InitialLogMarginalLikelihood; estimate.LogMarginalLikelihood |]

// The check in docs/machine-learning-plan.md, after a standardizer. It divides the inputs by √(2/3), so a linear variance
// of 2/3 gives the kernel 1 + ab of that check.
let pipeline =
    let kernel = Kernels.Constant(variance = 1.) + Kernels.Linear(variance = 2. / 3.)

    Pipeline
        .Start(Transforms.Standardize())
        .Then(GaussianProcessRegressors.Exact(kernel, noiseVariance = 1.))
        .Fit(matrix 1 [| -1.; 0.; 1. |], [| 1.; 4.; 4. |])

let query = matrix 1 [| 2. |]
let standardized = pipeline.Standardizer.Transform query
near "pipeline mean" [| 4.25 |] [| 1e-12 |] (pipeline.Predict query)

near
    "pipeline latent variance"
    [| 19. / 12. |]
    [| 1e-12 |]
    (pipeline.Model.PredictLatent(standardized).Variance.ToArray())

near
    "pipeline observation variance"
    [| 31. / 12. |]
    [| 1e-12 |]
    (pipeline.Model.PredictObservations(standardized).Variance.ToArray())

// A model keeps its training rows and has no saved form yet.
let file = new MemoryStream()

let saved =
    try
        pipeline.Save file
        true
    with :? NotSupportedException ->
        false

if saved then failwith "save: accepted a Gaussian process."
if file.Length <> 0L then failwith "save: wrote part of a file."

Console.WriteLine "save: refused"
