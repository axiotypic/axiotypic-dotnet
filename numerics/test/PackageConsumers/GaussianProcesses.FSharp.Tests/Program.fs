// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// The package checks also publish this program for the browser, where it must print the same lines. The last bits of a
// result can differ there, so a result is checked to a tolerance and printed with six decimals.
//
// Keep formatting simple so the browser build can trim unused code.

open System
open System.Globalization
open System.Numerics.Tensors
open Axiotypic.Statistics.GaussianProcesses

// Every expected value is at most 5.5, so this absolute tolerance allows for rounding only.
let tolerance = 1e-12

let text (value: float) = value.ToString("R", CultureInfo.InvariantCulture)
let decimals (value: float) = value.ToString("F6", CultureInfo.InvariantCulture)

let allNear label (expected: float[]) (actual: float[]) =
    for i in 0 .. expected.Length - 1 do
        // The comparison is false for NaN, so NaN fails too.
        if not (abs (actual[i] - expected[i]) <= tolerance) then
            let found = text expected[i] + ", found " + text actual[i]
            failwith (label + ": expected element " + i.ToString() + " to be " + found + ".")

    Console.WriteLine(label + ": " + String.Join(", ", Array.map decimals actual))

let shape (rows: int) (columns: int) = [| nativeint rows; nativeint columns |]

// Three rows of two features. The squared distances between them are 1, 5 and 4. The dot products are 0 with the first
// row, 1 for the second row with itself or the third, and 5 for the third row with itself. The expected values come from
// the formula of each kernel, worked out to 50 digits outside .NET.
let rows = [| 0.; 0.; 1.; 0.; 1.; 2. |]
let constant = Array.create 9 2.
let linear = [| 0.; 0.; 0.; 0.; 0.5; 0.5; 0.; 0.5; 2.5 |]

// exp(-d² / 8) for a variance of 1 and a length scale of 2.
let smooth =
    let near1 = 0.88249690258459540286
    let near4 = 0.60653065971263342360
    let near5 = 0.53526142851899024196
    [| 1.; near1; near5; near1; 1.; near4; near5; near4; 1. |]

// exp(-d / 2) for a variance of 1 and a length scale of 2.
let rough =
    let near1 = 0.60653065971263342360
    let near4 = 0.36787944117144232160
    let near5 = 0.32692189535175791127
    [| 1.; near1; near5; near1; 1.; near4; near5; near4; 1. |]

// The Matérn formulas for a variance of 1 and a length scale of 2.
let slope =
    let near1 = 0.78488765395745065448
    let near4 = 0.48335772459650765060
    let near5 = 0.42346851483873414486
    [| 1.; near1; near5; near1; 1.; near4; near5; near4; 1. |]

let curve =
    let near1 = 0.82864914241812531308
    let near4 = 0.52399410883182031059
    let near5 = 0.45830790898343493970
    [| 1.; near1; near5; near1; 1.; near4; near5; near4; 1. |]

let sum = Array.map3 (fun a b c -> a + b + c) constant linear smooth

let checkFeatures label (kernel: Kernel) (expected: float[]) =
    let features = ReadOnlyTensorSpan<float>(rows, ReadOnlySpan(shape 3 2))
    let symmetric = Array.zeroCreate<float> 9
    kernel.Symmetric(&features, symmetric)
    allNear (label + ", symmetric") expected symmetric

    // The covariances of every row with the last two.
    let others = ReadOnlyTensorSpan<float>(ReadOnlySpan(rows, 2, 4), ReadOnlySpan(shape 2 2))
    let cross = Array.zeroCreate<float> 6
    kernel.Cross(&features, &others, cross)
    allNear (label + ", cross") [| for i in [ 1; 2; 4; 5; 7; 8 ] -> expected[i] |] cross

    let diagonal = Array.zeroCreate<float> 3
    kernel.Diagonal(&features, diagonal)
    allNear (label + ", diagonal") [| expected[0]; expected[4]; expected[8] |] diagonal

let constantKernel = Kernels.Constant(variance = 2.)
let linearKernel = Kernels.Linear(variance = 0.5)
let smoothKernel = Kernels.SquaredExponential(variance = 1., lengthScale = 2.)
checkFeatures "constant" constantKernel constant
checkFeatures "linear" linearKernel linear
checkFeatures "squared exponential" smoothKernel smooth
checkFeatures "Matern 3/2" (Kernels.Matern32(variance = 1., lengthScale = 2.)) slope
checkFeatures "Matern 5/2" (Kernels.Matern52(variance = 1., lengthScale = 2.)) curve
checkFeatures "exponential" (Kernels.Exponential(variance = 1., lengthScale = 2.)) rough
checkFeatures "sum by operator" (constantKernel + linearKernel + smoothKernel) sum
checkFeatures "sum by method" (Kernels.Sum(constantKernel, linearKernel).Add(smoothKernel)) sum

// One kernel for each column. The first two rows differ in the first column, and the last two in the second.
let near = 0.60653065971263342360 // exp(-1/2)
let both = 0.36787944117144232160 // exp(-1)
let product = [| 1.; near; both; near; 1.; near; both; near; 1. |]
let names = [| "place"; "day" |]
let place = [| "place" |]
let day = [| "day" |]
let onPlace = Kernels.Exponential(variance = 1., lengthScale = 2.).OnColumns(place, names)
let onDay = Kernels.SquaredExponential(variance = 1., lengthScale = 2.).OnColumns(day, names)
checkFeatures "product by operator" (onPlace * onDay) product
checkFeatures "product by method" (Kernels.Product(onPlace, onDay)) product

if Seq.toList (onPlace * onDay).FeatureNames <> [ "place"; "day" ] then
    failwith "The product does not report the order of its features."

let unknown = [| "Day" |]

let refused =
    try
        smoothKernel.OnColumns(unknown, names) |> ignore
        false
    with :? ArgumentException ->
        true

if not refused then failwith "An unknown column was accepted."

let checkInputs (family: GaussianProcessKernel) (one, two, three) =
    let label = family.ToString()
    let kernel = StationaryCovariance(lengthScale = 2., variance = 3., kernel = family)

    if kernel.LengthScale <> 2. || kernel.Variance <> 3. || kernel.Kernel <> family then
        failwith (label + ": the kernel does not report the parameters it was given.")

    let inputs = [| 0.; 1.; 3. |]

    allNear
        (label + ", evaluate")
        [| one; two; three |]
        [| kernel.Evaluate(0., 1.); kernel.Evaluate(3., 1.); kernel.Evaluate(0., 3.) |]

    let symmetric = Array.zeroCreate<float> 9
    kernel.Fill(inputs, TensorSpan<float>(symmetric, ReadOnlySpan(shape 3 3)))
    allNear (label + ", symmetric") [| 3.; one; three; one; 3.; two; three; two; 3. |] symmetric

    let cross = Array.zeroCreate<float> 6
    kernel.Cross(inputs, ReadOnlySpan(inputs, 1, 2), TensorSpan<float>(cross, ReadOnlySpan(shape 3 2)))
    allNear (label + ", cross") [| one; three; 3.; two; two; 3. |] cross

    let diagonal = Array.zeroCreate<float> 3
    kernel.Diagonal(inputs, diagonal)
    allNear (label + ", diagonal") [| 3.; 3.; 3. |] diagonal

// The covariances at distances 1, 2 and 3, for a variance of 3 and a length scale of 2.
checkInputs
    GaussianProcessKernel.SquaredExponential
    (2.64749070775378620859, 1.81959197913790027081, 0.97395740207504918939)

checkInputs GaussianProcessKernel.Matern32 (2.35466296187235196344, 1.45007317378952295179, 0.80326982059322800442)
checkInputs GaussianProcessKernel.Matern52 (2.48594742725437593923, 1.57198232649546093178, 0.84948981401939760674)
checkInputs GaussianProcessKernel.Exponential (1.81959197913790027081, 1.10363832351432696479, 0.66939048044528948680)
