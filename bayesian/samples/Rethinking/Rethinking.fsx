#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.Globalization
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp
open Axiotypic.Modeling
open Axiotypic.Numerics
open Axiotypic.Numerics.Distributions
open type Axiotypic.Bayesian.Functions

// Four examples of kinds of model that Statistical Rethinking teaches. The data are simulated or invented.
CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture

let print name (shown: string array) (fit: Posterior) =
    printfn "%s, %d divergences" name fit.Divergences
    let table = if shown.Length = 0 then fit else fit.Keep shown
    printfn "%O" (table.Summary())

    for finding in fit.CheckSampling().Findings do
        printfn "Check: %O" finding

    printfn ""

// Predict the heat that a building uses from two thermometers on the same wall.
let heating () =
    let rng = Philox(1)
    let draw mean sd = Array.init 80 (fun _ -> NormalDistribution(mean, sd).Sample rng)
    let outside = draw 5. 4.
    let north = Array.map2 (+) outside (draw 0. 0.1)
    let south = Array.map2 (+) outside (draw 0. 0.1)
    let heat = Array.map2 (fun degrees noise -> 60. - 2. * degrees + noise) outside (draw 0. 3.)

    bayes {
        let! level = parameter "level" (Normal(50., 25.))
        let! perNorth = parameter "north" (Normal(0., 5.))
        let! perSouth = parameter "south" (Normal(0., 5.))
        let! noise = parameter "noise" (Exponential 0.2)
        let mean = level + perNorth * Expr.Constant north + perSouth * Expr.Constant south
        do! observeValues "heat" (Normal(mean, noise)) heat
        let! _ = deterministic "north + south" (perNorth + perSouth)
        return ()
    }
    |> build
    |> _.Sample(NutsOptions 11UL)
    |> print "Heating" [||]

// Compare two couriers, first over all their parcels and then within each kind of route.
let couriers () =
    let onTime = Response.Binomial([| 240; 64; 90; 88; 18; 80 |], [| 400; 100; 200; 200; 100; 400 |])
    let couriers = Series.Create([| "Red"; "Blue"; "Red"; "Blue"; "Red"; "Blue" |], name = "courier")
    let routes = Series.Create([| "city"; "city"; "town"; "town"; "island"; "island" |], name = "route")
    let courier = GroupIndex.Create(couriers, levels = [| "Red"; "Blue" |])
    let route = GroupIndex.Create(routes, levels = [| "city"; "town"; "island" |])
    let red, blue = [| 0 |], [| 1 |]

    let fit name (easeOfRoute: Step<Expr>) =
        bayes {
            let! skill = parameterBy "skill" courier (Normal(0., 2.))
            let! ease = easeOfRoute
            do! observeSuccesses "on time" (Binomial(Logistic(byRow courier skill + ease))) onTime
            let! _ = deterministic "Red - Blue" (Gather(skill, red) - Gather(skill, blue))
            return ()
        }
        |> build
        |> _.Sample(NutsOptions(12UL, Draws = 4000))
        |> print name [||]

    fit "Couriers" (bayes { return Expr.Constant 0. })

    fit
        "Couriers by route"
        (bayes {
            let! ease = parameterBy "ease" route (Normal(0., 1.))
            return byRow route ease
        })

// Estimate the chance that a seed sprouts in each of 45 trays, and compare the estimates with the truth.
let trays () =
    let rng = Philox(3)
    let sizes = [| 4; 12; 40 |]
    let seeds = sizes |> Array.collect (Array.replicate 15)
    let chance = Array.init 45 (fun _ -> 1. / (1. + exp (-NormalDistribution(0.5, 0.8).Sample(rng))))
    let sprouted = Array.map2 (fun count (p: float) -> BinomialDistribution(count, p).Sample rng) seeds chance

    let fit =
        bayes {
            let! typical = parameter "typical" (Normal(0., 1.))
            let! spread = parameter "spread" (HalfNormal 1.)
            let! tray = parameterOn "tray" (Dimension("tray", seeds.Length)) (Normal(typical, spread))
            let! sprouts = deterministic "sprouts" (Logistic tray)
            do! observeSuccesses "sprouted" (Binomial sprouts) (Response.Binomial(sprouted, seeds))
        }
        |> build
        |> _.Sample(NutsOptions 13UL)

    fit |> print "Trays" [| "typical"; "spread" |]
    let estimates = fit["sprouts"].Summaries()

    for size in sizes do
        let rows = [| 0 .. seeds.Length - 1 |] |> Array.filter (fun row -> seeds[row] = size)
        let share = rows |> Array.averageBy (fun row -> abs (float sprouted[row] / float size - chance[row]))
        let shared = rows |> Array.averageBy (fun row -> abs (estimates[row].Mean - chance[row]))
        printfn "Mean error in trays of %d: %.3f from the share that sprouted, %.3f from the model" size share shared

    printfn ""

// Count calls to a helpline. On some days the line is down, and nobody can call.
let helpline () =
    let rng = Philox(4)
    let calls = Array.init 200 (fun _ -> if rng.NextDouble() < 0.25 then 0 else PoissonDistribution(2.).Sample rng)
    let quiet = calls |> Array.map (fun count -> if count = 0 then 1. else 0.)

    bayes {
        let! down = parameter "down" (Beta(2., 6.))
        let! rate = parameter "rate" (Exponential 0.5)
        let lineDown = Log down + Log(Expr.Constant quiet) // The log of zero rules out a day with calls.
        let lineUp = Log(1. - down) + Poisson(rate).LogProbabilities(Response.Poisson calls)
        do!
            observeLogLikelihoods
                "calls"
                (LogAddExp(lineDown, lineUp))
                LikelihoodKind.Probability
                (Array.map float calls)
        let! _ = deterministic "quiet days" (down + (1. - down) * Exp(-rate))
        return ()
    }
    |> build
    |> _.Sample(NutsOptions 14UL)
    |> print "Helpline" [||]

    printfn "Observed share of quiet days: %.3f" (Array.average quiet)

heating ()
couriers ()
trays ()
helpline ()
