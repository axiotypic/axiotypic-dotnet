// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// A small growth simulator, a design for its runs and the checks on that design and its splits.
module GrowthStudy

open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.Numerics.RandomNumbers

// The starting size and the capacity are in grams, the rate and the loss are per day, the lag is in days and the
// temperature is in degrees Celsius.
let names = [| "start"; "rate"; "capacity"; "lag"; "temperature"; "loss"; "day" |]
let lower = [| 0.5; 0.2; 8.; 0.; 15.; 0. |]
let upper = [| 1.5; 0.5; 12.; 2.; 25.; 0.03 |]
let days = [| 2.; 4.; 6.; 8.; 10. |]

/// The log of the size. Growth slows near the capacity and is fastest at 20 °C.
let simulate (input: float[]) =
    let start, rate, capacity, lag = input[0], input[1], input[2], input[3]
    let temperature, loss, day = input[4], input[5], input[6]
    let warmth = (temperature - 20.) / 12.
    let growth = rate * (1. - warmth * warmth) * (day - lag)
    log (capacity / (1. + (capacity / start - 1.) * exp -growth)) - loss * day

/// Cuts the range of each setting into as many equal strata as there are rows, and puts one point at random in each. A
/// separate shuffle for each setting decides which strata meet in one row. Values are shares of each range.
let latinHypercube rows settings (seed: int) =
    let random = Philox seed
    let design = Array.init rows (fun _ -> Array.zeroCreate<float> settings)

    for setting in 0 .. settings - 1 do
        let strata = [| 0 .. rows - 1 |]
        random.Shuffle(strata.AsSpan())

        for row in 0 .. rows - 1 do
            design[row][setting] <- (float strata[row] + random.NextDouble()) / float rows

    design

/// Throws unless each stratum of each setting holds one row.
let checkStrata (design: float[][]) =
    for setting in 0 .. design[0].Length - 1 do
        let strata = [| for row in design -> int (floor (row[setting] * float design.Length)) |]

        if Array.sort strata <> [| 0 .. design.Length - 1 |] then
            invalidOp $"The strata of {names[setting]} do not hold one row each."

/// One row for each day of each setting, in that order.
let cross (design: float[][]) =
    [|
        for row in design do
            let settings = Array.mapi (fun i share -> lower[i] + share * (upper[i] - lower[i])) row

            for day in days do
                Array.append settings [| day |]
    |]

let matrix (rows: float[][]) =
    Tensor.Create(Array.concat rows, ReadOnlySpan<nativeint>([| nativeint rows.Length; nativeint rows[0].Length |]))

/// Throws if a held-out group also has training rows, or if the scales are not from the training rows alone.
let checkHoldout (inputs: float[][]) (split: RowSplit) (groups: float[]) (scales: FittedStandardizer) =
    let known = set [ for row in split.TrainingRows -> groups[row] ]

    for row in split.TestRows do
        if known.Contains groups[row] then invalidOp $"Group {groups[row]} is on both sides of the split."

    let expected = Transforms.Standardize().Fit(matrix [| for row in split.TrainingRows -> inputs[row] |])

    if scales.Means.ToArray() <> expected.Means.ToArray() || scales.Scales.ToArray() <> expected.Scales.ToArray() then
        invalidOp "The scales use rows other than the training rows."
