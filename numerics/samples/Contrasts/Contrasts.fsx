#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling

let show (values: float array) = String.Join(", ", [ for value in values -> $"{value}" ])

let age = Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age")
let levels = CategorySet<string>([| "A"; "B"; "C" |])
let group = Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group", categories = levels)

let design =
    DesignMatrixBuilder().Intercept().Continuous(age, Center.Mean).Categorical(group).Interaction(age, group).Build()

let schema = design.Schema

// Two new students, both aged 12, in groups A and B.
let frame = DataFrame()
frame.Add(Series.Create([| "A"; "B" |], name = "group"))
frame.Add(Series.Create([| 12.; 12. |], name = "age"))
let prediction = schema.Transform frame

// We supply the coefficients. They have not been estimated from the scores.
let y = [| 2.1; 2.8; 3.0; 2.3; 3.1; 3.9; 2.4; 3.6; 4.1 |]
let baseline = Offset.Fixed([| 1.; 1.; 1.; 2.; 2.; 2.; 3.; 3.; 3. |])
let spec = RegressionSpec(design, Response.Gaussian(y), Link.Identity, baseline)
let beta = schema.BindCoefficients(ReadOnlySpan [| 0.; 0.25; 1.; -0.5; 0.5; -0.25 |])
let trainingMeans = spec.PredictMean beta
let means = spec.PredictMean(prediction, beta, Offset.Fixed([| 0.5; 3. |]))
printfn $"Training means: {show trainingMeans}"
printfn $"New means: {show means}"

// Compare B with A at age 12.
let bMinusA = Contrast.Difference(prediction, 1, 0, "B minus A at age 12")
printfn $"Weights: {show (bMinusA.RowSpan(0).ToArray())}"
printfn $"{bMinusA.Labels[0]}: {bMinusA.Evaluate(beta)[0]}"

// State that both interaction coefficients are zero, so that every group has the same slope.
let interaction = schema.Interaction("age", "group")
let equalSlopes = Contrast.ForTerm(interaction).EqualTo()
printfn $"Equal slopes: {equalSlopes.Contrast.RowCount} restrictions"

// State values for two quantities together.
let joint = Contrast.Stack(bMinusA, Contrast.ForColumn schema.Columns[1])
let hypothesis = joint.EqualTo(ReadOnlySpan [| 2.; 0.25 |])
printfn $"Joint target: {show (hypothesis.Target.ToArray())}"

// Remove the interaction without learning new transforms.
let additive = spec.Without interaction
printfn "Reduced model: %s" (String.Join(", ", additive.Design.Schema.Columns))
