#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open type Axiotypic.Statistics.Bayesian.Functions

// Both instruments measure a known zero, with standard deviations of 1 and 5.
let readings = [| 0.1; -0.2; 4. |]
let model =
    bayes {
        let! p = parameter "p" (Beta(1., 1.))
        let precise = Log p + Normal(0., 1.).LogDensities(readings)
        let coarse = Log(1. - p) + Normal(0., 5.).LogDensities(readings)

        // Each reading has its own instrument choice. Combine the alternatives before adding rows.
        let rows = LogAddExp(precise, coarse)
        do! addLogDensity (Sum rows)
        let! _ = deterministic "precise" (Exp(precise - rows))
        return ()
    }
    |> build

let fit = model.Sample(NutsOptions(279UL))
let p = fit["p"].Summary()
printfn "%d divergences, R-hat %.3f" fit.Divergences p.RankNormalizedRHat
printfn "Mean precise fraction %.4f" p.Mean

// Each mean averages the conditional probability for one reading with the posterior draw weights.
printfn "Reading   Precise    Coarse"
readings
|> Array.iteri (fun i reading ->
    let precise = fit["precise"].Summary(i).Mean
    printfn "%7.1f  %.6f  %.6f" reading precise (1. - precise))
