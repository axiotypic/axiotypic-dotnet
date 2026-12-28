// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open System
open System.Globalization
open System.Numerics.Tensors
open Axiotypic.Learning
open Axiotypic.Learning.Explainability

type Product() =
    inherit RegressionModel(3)

    override _.PredictCore(features: inref<ReadOnlyTensorSpan<float>>, destination: Span<float>) =
        let cells = Array.zeroCreate (3 * destination.Length)
        features.FlattenTo(Span cells)

        for i in 0 .. destination.Length - 1 do
            destination[i] <- cells[3 * i] * cells[3 * i + 1] * cells[3 * i + 2]

let check (expected: float) (actual: float) =
    if not (abs (actual - expected) <= 1e-12) then
        failwith ("Expected " + expected.ToString("R") + ", got " + actual.ToString("R"))

    Console.WriteLine(actual.ToString("F6", CultureInfo.InvariantCulture))

let checkRidge (result: ShapResult) =
    check 6.5 result.BaseValue
    check 2.8 (result.GetValues(0)[0])
    check 2.4 (result.GetValues(0)[1])
    check 11.7 result.Predictions[0]
    let printed = result.ToString()
    let lines = "\n0                           2.8\n1                           2.4\n"

    if not (printed.Contains(lines, StringComparison.Ordinal)) then
        failwith ("The table lacks a mean absolute value:\n" + printed)

    Console.WriteLine printed

let reference = Tensor.Create([| 8.; 1.; 8.; 7.; 12.; 1.; 12.; 7. |], ReadOnlySpan [| 4n; 2n |])
let rows = Tensor.Create([| 12.; 7. |], ReadOnlySpan [| 1n; 2n |])
let plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty = 1.))
let model = plan.Fit(reference, [| 2.; 4.; 5.; 15. |])
checkRidge (Shap.Exact(model, reference, rows))
checkRidge (Shap.Linear(model, reference, rows))

// Each of the three inputs is last twice in the six orders for this seed.
let zeros = Tensor.Create([| 0.; 0.; 0. |], ReadOnlySpan [| 1n; 3n |])
let ones = Tensor.Create([| 1.; 1.; 1. |], ReadOnlySpan [| 1n; 3n |])
let sampled = Shap.Permutation(Product(), zeros, ones, pairs = 3, seed = 4UL)
check 0. sampled.BaseValue
check 1. sampled.Predictions[0]

for i in 0..2 do
    check (1. / 3.) (sampled.GetValues(0)[i])
    check (1. / 6.) (sampled.GetStandardErrors(0)[i])
