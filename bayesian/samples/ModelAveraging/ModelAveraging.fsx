#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"
#load "Growth.fs"

open System.Globalization
open Axiotypic.Statistics.Bayesian

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture

for lower in [ 2.5; 3.5 ] do
    for batches in 1..2 do
        let models = [| Growth.linear batches; Growth.capped batches lower |]
        let average = ModelAverage.Predict(models, 65536, 82303UL)
        let linear = average.Evidence["linear"]
        let capped = average.Evidence["capped"]

        if isNull average.Predictions then
            invalidOp $"Check evidence weights. Linear passed = {linear.Passed}, capped passed = {capped.Passed}."

        let paths = nonNull average.Predictions
        let probability = (nonNull average.Probabilities)["capped"]
        let week5 = paths["height"].Draws()
        let week6 = paths["height"].Draws(1)
        let count = paths.Models |> Seq.filter ((=) "capped") |> Seq.length

        printfn
            "%.1f | %d | %.6f | %.6f | %.6f | %d | %.5f | %.5f | %s | %.5f | %.5f"
            lower
            batches
            probability
            linear.LogEvidenceStandardError
            capped.LogEvidenceStandardError
            count
            (Array.average week5)
            (Array.average week6)
            paths.Models[0]
            week5[0]
            week6[0]
