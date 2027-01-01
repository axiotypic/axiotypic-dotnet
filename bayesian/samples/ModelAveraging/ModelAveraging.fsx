#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"
#load "Growth.fs"

open System
open Axiotypic.Content
open Axiotypic.Statistics.Bayesian

let predict lower batches =
    let models = [| Growth.linear batches; Growth.capped batches lower |]
    let average = ModelAverage.Predict(models, 65536, 82303UL)

    if isNull average.Predictions then
        let linear = average.Evidence["linear"]
        let capped = average.Evidence["capped"]
        invalidOp $"Check evidence weights. Linear passed = {linear.Passed}, capped passed = {capped.Passed}."

    {| Batches = batches; Average = average; Paths = nonNull average.Predictions |}

do
    use page = new ConsoleContentWriter(Console.Out)
    for lower in [ 2.5; 3.5 ] do
        let averages = [ for batches in 1..2 -> predict lower batches ]
        page.WriteHeading(1, page.Options.Format $"Cap prior from {lower:F1} to {lower + 2.:F1} cm")
        page.WriteTable(
            averages,
            ContentColumn("Batches", _.Batches),
            ContentColumn("P(capped)", (fun row -> (nonNull row.Average.Probabilities)["capped"]), Format = "F6"),
            ContentColumn("Linear SE", _.Average.Evidence["linear"].LogEvidenceStandardError, Format = "F6"),
            ContentColumn("Capped SE", _.Average.Evidence["capped"].LogEvidenceStandardError, Format = "F6"),
            ContentColumn("Capped paths", fun row -> Seq.length (Seq.filter ((=) "capped") row.Paths.Models)),
            ContentColumn("Mean week 5", (fun row -> Array.average (row.Paths["height"].Draws 0)), Format = "F5"),
            ContentColumn("Mean week 6", (fun row -> Array.average (row.Paths["height"].Draws 1)), Format = "F5")
        )

        // One path takes both heights from the same model and the same draw of its parameters.
        page.WriteTable(
            averages,
            ContentColumn("Batches", _.Batches),
            ContentColumn("First path", fun row -> row.Paths.Models[0]),
            ContentColumn("Week 5", (fun row -> (row.Paths["height"].Draws 0)[0]), Format = "F5"),
            ContentColumn("Week 6", (fun row -> (row.Paths["height"].Draws 1)[0]), Format = "F5")
        )
