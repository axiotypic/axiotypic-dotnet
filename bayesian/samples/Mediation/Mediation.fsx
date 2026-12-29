#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// What changes when we raise A by one unit? Compare letting M respond with setting M ourselves.
open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Content
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.Distributions

let sigmaM = 1.
let sigmaD = 0.5

// Synthetic observations. In the fit D depends on the measured M in the same row.
let input = [| -1.; -1.; -1.; -1.; 0.; 0.; 0.; 0.; 1.; 1.; 1.; 1. |]
let mediator = [| -2.; -2.; 0.; 0.; -1.; -1.; 1.; 1.; 0.; 0.; 2.; 2. |]
let outcome = [| -4.; -3.; 0.; 1.; -2.5; -1.5; 1.5; 2.5; -1.; 0.; 3.; 4. |]

let model =
    bayes {
        let! a = parameter "a" (Normal(0., 2.))
        let! b = parameter "b" (Normal(0., 2.))
        let! c = parameter "c" (Normal(0., 2.))
        let! d = parameter "d" (Normal(0., 2.))
        let! e = parameter "e" (Normal(0., 2.))
        let x = Expr.Constant(ReadOnlySpan<float> input)
        let m = Expr.Constant(ReadOnlySpan<float> mediator)
        let expectedM = a + b * x
        let expectedD = c + d * x + e * m
        do! observeValues "M" (Normal(expectedM, sigmaM)) mediator
        do! observeValues "D" (Normal(expectedD, sigmaD)) outcome
    }
    |> build

type ResponseDraw = { Source: JointDraw; Weight: float; M: float; D: float }

let simulate (fit: ParameterDraws) input (seed: int) fixedM =
    // Separate streams keep the outcome noise the same even when we skip the mediator.
    let mediatorNoise = Philox(seed, Nullable 0u)
    let outcomeNoise = Philox(seed, Nullable 1u)
    fit.Weights()
    |> Array.mapi (fun i weight ->
        // Weights are in chain-major order. Read all five coefficients from that same row.
        let p = fit.GetDraw(i / fit.Draws, i % fit.Draws)
        let m =
            match fixedM with
            | Some value -> value
            | None -> p["a"] + p["b"] * input + sigmaM * NormalDistribution.Standard.Sample(mediatorNoise)
        let d = p["c"] + p["d"] * input + p["e"] * m + sigmaD * NormalDistribution.Standard.Sample(outcomeNoise)
        { Source = p; Weight = weight; M = m; D = d })

let fit = model.Sample(NutsOptions(1UL, Chains = 4, Warmup = 500, Draws = 1000))

// A draw with zero weight can have missing values.
let meanD rows = rows |> Array.filter (fun row -> row.Weight > 0.) |> Array.sumBy (fun row -> row.Weight * row.D)

let compareScenarios label fixedM =
    // Pair scenarios by reusing both the fit and the simulation seed.
    let before = simulate fit 0. 2 fixedM |> meanD
    let after = simulate fit 1. 2 fixedM |> meanD
    {| Label = label; Before = before; After = after |}

let highest = fit.Summary() |> Seq.map _.RankNormalizedRHat |> Seq.max

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"{fit.Divergences} divergences, highest R-hat {highest:F3}"
    page.WriteTable(
        [ compareScenarios "responds" None; compareScenarios "set to 1" (Some 1.) ],
        ContentColumn("Mediator", _.Label),
        ContentColumn("Mean D at A=0", _.Before, Format = "F4"),
        ContentColumn("Mean D at A=1", _.After, Format = "F4"),
        ContentColumn("Change", (fun row -> box (row.After - row.Before)), Format = "F4")
    )
