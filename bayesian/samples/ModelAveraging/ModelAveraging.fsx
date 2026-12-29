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
    let linear = average.Evidence["linear"]
    let capped = average.Evidence["capped"]

    if isNull average.Predictions then
        invalidOp $"Check evidence weights. Linear passed = {linear.Passed}, capped passed = {capped.Passed}."

    let paths = nonNull average.Predictions
    let week5 = paths["height"].Draws()
    let week6 = paths["height"].Draws(1)

    {|
        Batches = batches
        Probability = (nonNull average.Probabilities)["capped"]
        LinearError = linear.LogEvidenceStandardError
        CappedError = capped.LogEvidenceStandardError
        CappedPaths = paths.Models |> Seq.filter ((=) "capped") |> Seq.length
        Mean5 = Array.average week5
        Mean6 = Array.average week6
        FirstModel = paths.Models[0]
        First5 = week5[0]
        First6 = week6[0]
    |}

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLine "Each batch adds two weeks of data. SE is the Monte Carlo standard error of the log evidence."
    page.WriteLine "Heights are in cm. The last three columns describe the first predicted path."
    for lower in [ 2.5; 3.5 ] do
        page.WriteHeading(1, page.Options.Format $"Cap prior from {lower:F1} to {lower + 2.:F1} cm")
        page.WriteTable(
            [ predict lower 1; predict lower 2 ],
            ContentColumn("Batches", _.Batches),
            ContentColumn("P(capped)", _.Probability, Format = "F6"),
            ContentColumn("Linear SE", _.LinearError, Format = "F6"),
            ContentColumn("Capped SE", _.CappedError, Format = "F6"),
            ContentColumn("Capped paths", _.CappedPaths),
            ContentColumn("Mean week 5", _.Mean5, Format = "F5"),
            ContentColumn("Mean week 6", _.Mean6, Format = "F5"),
            ContentColumn("First model", _.FirstModel),
            ContentColumn("First week 5", _.First5, Format = "F5"),
            ContentColumn("First week 6", _.First6, Format = "F5")
        )
