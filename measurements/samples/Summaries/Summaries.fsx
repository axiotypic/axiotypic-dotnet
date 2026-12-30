#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.Globalization
open Axiotypic.DataFrames
open Axiotypic.Measurements
open Axiotypic.Measurements.Numerics
open Axiotypic.Statistics

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture

// Bind an existing column of survey codes.
let frequency =
    Variable.Categorical(
        DefinitionId("survey.frequency", 1),
        MeasurementScale.Ordinal,
        [|
            Category<byte>("never", 40uy, "Never")
            Category<byte>("sometimes", 10uy, "Sometimes")
            Category<byte>("often", 70uy, "Often")
        |]
    )
let answers = MeasuredColumn.Bind(frequency, [| 40uy; 70uy |], name = "frequency")
let counts = answers.CategoryCounts()
let median = answers.Series.CategoryMedian()
printfn "Counts: %s" (counts |> Seq.map string |> String.concat ", ")
printfn $"Median code: {median}"

// The second score is missing, so its 0 is only a placeholder.
let score = Variable.Numeric(DefinitionId("score", 1), MeasurementScale.Interval, NumericDomain(0.0, 10.0))
let scores = MeasuredColumn.Project(score, [| 10.0; 0.0 |], [| true; false |], "score", MissingPolicy.Preserve)
let mean = scores.PresentValues().Mean<float>()
printfn $"Mean of the present scores: {mean}"

let pair = MeasuredColumn.Bind(score, [| 1.0; 2.0 |], "score")
let found, observed = pair.TryObservedQuantile 0.5
let interpolated = pair.Values.Quantile<float>(0.5, QuantileMethod.Linear)
let shown = if found then string observed else "none"
printfn $"Observed median: {shown}, interpolated median: {interpolated}"
