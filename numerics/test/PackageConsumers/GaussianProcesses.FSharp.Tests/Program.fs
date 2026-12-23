// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open System
open System.Numerics.Tensors
open Axiotypic.Numerics.GaussianProcesses

// Every expected value is at most 6.5, so this absolute tolerance allows for rounding only.
let tolerance = 1e-12

let allNear label (expected: float[]) (actual: float[]) =
    for i in 0 .. expected.Length - 1 do
        // The comparison is false for NaN, so NaN fails too.
        if not (abs (actual[i] - expected[i]) <= tolerance) then
            failwith $"%s{label}: expected element %d{i} to be %.17g{expected[i]}, found %.17g{actual[i]}."

let shape (rows: int) (columns: int) = [| nativeint rows; nativeint columns |]

// Three rows of two features. The squared distances between them are 1, 5 and 4. The dot products are 0 with the first
// row, 1 for the second row with itself or the third, and 5 for the third row with itself. The expected values come from
// the formula of each kernel, worked out to 50 digits outside .NET.
let rows = [| 0.; 0.; 1.; 0.; 1.; 2. |]
let constant = Array.create 9 2.
let linear = [| 0.; 0.; 0.; 0.; 0.5; 0.5; 0.; 0.5; 2.5 |]

// 2 exp(-d² / 8) for a variance of 2 and a length scale of 2.
let smooth =
    let near1 = 1.76499380516919080573
    let near4 = 1.21306131942526684721
    let near5 = 1.07052285703798048391
    [| 2.; near1; near5; near1; 2.; near4; near5; near4; 2. |]

let sum = Array.map3 (fun a b c -> a + b + c) constant linear smooth

let checkFeatures label (kernel: Kernel) (expected: float[]) =
    let features = ReadOnlyTensorSpan<float>(rows, ReadOnlySpan(shape 3 2))
    let symmetric = Array.zeroCreate<float> 9
    kernel.Symmetric(&features, symmetric)
    allNear $"%s{label}, symmetric" expected symmetric

    // The covariances of every row with the last two.
    let others = ReadOnlyTensorSpan<float>(ReadOnlySpan(rows, 2, 4), ReadOnlySpan(shape 2 2))
    let cross = Array.zeroCreate<float> 6
    kernel.Cross(&features, &others, cross)
    allNear $"%s{label}, cross" [| for i in [ 1; 2; 4; 5; 7; 8 ] -> expected[i] |] cross

    let diagonal = Array.zeroCreate<float> 3
    kernel.Diagonal(&features, diagonal)
    allNear $"%s{label}, diagonal" [| expected[0]; expected[4]; expected[8] |] diagonal

let constantKernel = Kernels.Constant(variance = 2.)
let linearKernel = Kernels.Linear(variance = 0.5)
let smoothKernel = Kernels.SquaredExponential(variance = 2., lengthScale = 2.)
checkFeatures "constant" constantKernel constant
checkFeatures "linear" linearKernel linear
checkFeatures "squared exponential" smoothKernel smooth
checkFeatures "sum by operator" (constantKernel + linearKernel + smoothKernel) sum
checkFeatures "sum by method" (Kernels.Sum(constantKernel, linearKernel).Add(smoothKernel)) sum

let checkInputs (family: GaussianProcessKernel) (one, two, three) =
    let kernel = StationaryCovariance(lengthScale = 2., variance = 3., kernel = family)

    if kernel.LengthScale <> 2. || kernel.Variance <> 3. || kernel.Kernel <> family then
        failwith $"%O{family}: the kernel does not report the parameters it was given."

    let inputs = [| 0.; 1.; 3. |]

    allNear
        $"%O{family}, evaluate"
        [| one; two; three |]
        [| kernel.Evaluate(0., 1.); kernel.Evaluate(3., 1.); kernel.Evaluate(0., 3.) |]

    let symmetric = Array.zeroCreate<float> 9
    kernel.Fill(inputs, TensorSpan<float>(symmetric, ReadOnlySpan(shape 3 3)))
    allNear $"%O{family}, symmetric" [| 3.; one; three; one; 3.; two; three; two; 3. |] symmetric

    let cross = Array.zeroCreate<float> 6
    kernel.Cross(inputs, ReadOnlySpan(inputs, 1, 2), TensorSpan<float>(cross, ReadOnlySpan(shape 3 2)))
    allNear $"%O{family}, cross" [| one; three; 3.; two; two; 3. |] cross

    let diagonal = Array.zeroCreate<float> 3
    kernel.Diagonal(inputs, diagonal)
    allNear $"%O{family}, diagonal" [| 3.; 3.; 3. |] diagonal

// The covariances at distances 1, 2 and 3, for a variance of 3 and a length scale of 2.
checkInputs
    GaussianProcessKernel.SquaredExponential
    (2.64749070775378620859, 1.81959197913790027081, 0.97395740207504918939)

checkInputs GaussianProcessKernel.Matern32 (2.35466296187235196344, 1.45007317378952295179, 0.80326982059322800442)
checkInputs GaussianProcessKernel.Matern52 (2.48594742725437593923, 1.57198232649546093178, 0.84948981401939760674)
