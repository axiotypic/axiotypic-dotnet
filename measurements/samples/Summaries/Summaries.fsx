#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Measurements
open Axiotypic.Measurements.Numerics
open Axiotypic.Statistics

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
let categories = frequency.DescribeDomain().Categories
let counts = answers.CategoryCounts()
let median = answers.Series.CategoryMedian()

// The second score is missing, so its 0 is only a placeholder.
let score = Variable.Numeric(DefinitionId("score", 1), MeasurementScale.Interval, NumericDomain(0.0, 10.0))
let scores = MeasuredColumn.Project(score, [| 10.0; 0.0 |], [| true; false |], "score", MissingRowHandling.Preserve)
let mean = scores.PresentValues().Mean<float>()

let pair = MeasuredColumn.Bind(score, [| 1.0; 2.0 |], "score")
let found, observed = pair.TryObservedQuantile 0.5
let interpolated = pair.Values.Quantile<float>(0.5, QuantileMethod.Linear)

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteTable(
        Seq.zip categories counts,
        ContentColumn("Answer", fun (category, _) -> category.Label),
        ContentColumn("Code", fun (category, _) -> category.Code),
        ContentColumn("Count", fun (_, count) -> count)
    )
    page.WriteLineFormat $"Median code: {median}"
    page.WriteLineFormat $"Mean of the present scores: {mean}"
    let shown = if found then box observed else box "none"
    page.WriteLineFormat $"Observed median: {shown}, interpolated median: {interpolated}"
