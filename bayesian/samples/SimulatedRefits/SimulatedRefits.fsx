#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp

type Source = { Chain: int; Draw: int; Seed: uint64 }
type Attempt = { Data: string; Source: Source option; FitSeed: uint64; Fit: Posterior }

let oneCenter (readings: float[]) =
    let model = Model()
    let center = model.Parameter("center", Normal(0., 20.))
    model.Observe("y", StudentT(Expr.FromDouble 1., center, Expr.FromDouble 1.), readings)
    model

let clinicEffects (readings: float[]) =
    let model = Model()
    let spread = model.Parameter("spread", HalfNormal 5.)
    let effect = model.Parameter("effect", Normal(Expr.FromDouble 5., spread), Dimension("clinic", readings.Length))
    model.Observe("y", Normal(effect, Expr.FromDouble 2.), readings)
    model

// Every fit uses these options, so only the seed changes.
let optionsFor (seed: uint64) = NutsOptions(seed, Chains = 4, Warmup = 500, Draws = 1000)

// Fit the readings. After a failure, fit them again, then fit three simulated datasets.
let refit (page: ContentWriter) (heading: string) (build: float[] -> Model) readings (seed: uint64) =
    let datasets = 3
    page.WriteHeading(1, heading)
    let model = build readings
    let original = model.Sample(optionsFor seed)

    let attempts =
        [
            { Data = "Original"; Source = None; FitSeed = seed; Fit = original }
            if not (original.CheckSampling().Passed) then
                let again = seed + 1UL
                { Data = "Same data again"; Source = None; FitSeed = again; Fit = model.Sample(optionsFor again) }

                // Take the draws from the chain with the highest mean log density, a third of the chain apart.
                let logDensity chain = original.Statistics(chain).ToArray() |> Array.averageBy _.LogDensity
                let chain = Seq.maxBy logDensity (seq { 0 .. original.Chains - 1 })
                for i in 1..datasets do
                    let draw = i * original.DrawsPerChain / datasets - 1
                    let source = { Chain = chain; Draw = draw; Seed = seed + 100UL + uint64 i }
                    let fitSeed = seed + 200UL + uint64 i
                    let simulated = model.Simulate(original, source.Seed)
                    let row = simulated.GetDraw(chain, draw)
                    let y = Array.init simulated["y"].ElementCount (fun e -> row["y", e])
                    let fit = (build y).Sample(optionsFor fitSeed)
                    { Data = $"Simulated {i}"; Source = Some source; FitSeed = fitSeed; Fit = fit }
        ]

    let source read attempt = attempt.Source |> Option.map (read >> box) |> Option.toObj
    let rHat attempt =
        attempt.Fit.Quantities |> Seq.map (fun q -> q.Variable.Summary(q.Element).RankNormalizedRHat) |> Seq.max

    page.WriteTable(
        attempts,
        ContentColumn("Data", _.Data),
        ContentColumn("Chain", source _.Chain),
        ContentColumn("Draw", source _.Draw),
        ContentColumn("Data seed", source _.Seed),
        ContentColumn("Fit seed", _.FitSeed),
        ContentColumn("Largest R-hat", (rHat >> box), Format = "F2"),
        ContentColumn("Divergences", _.Fit.Divergences),
        ContentColumn("Findings", _.Fit.CheckSampling().Findings.Count),
        ContentColumn("Passed", _.Fit.CheckSampling().Passed)
    )

    let passed = attempts |> Seq.filter (fun a -> a.Source.IsSome && a.Fit.CheckSampling().Passed) |> Seq.length
    if attempts.Length = 1 then
        page.WriteLine "The fit passed, so there is nothing to compare."
    else
        page.WriteLineFormat $"The failure did not recur in {passed} of {datasets} simulated datasets."

do
    use page = new ConsoleContentWriter(Console.Out)

    // The model has one center, and these readings have two.
    refit page "One center" oneCenter [| -10.6; -10.2; -9.9; -9.7; -9.4; 9.3; 9.8; 10.1; 10.3; 10.7 |] 41UL

    // The model suits the readings, but its coordinates are hard to sample.
    refit page "Clinic effects" clinicEffects [| 5.5; 4.5; 5.25; 4.75; 5.1; 4.9; 5.3; 4.7 |] 41UL
