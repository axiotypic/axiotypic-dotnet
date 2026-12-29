#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Content
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.Distributions
open Axiotypic.Numerics.RandomNumbers
open type Axiotypic.Statistics.Bayesian.Functions

// Models from Statistical Rethinking, second edition, by Richard McElreath. The names, such as m6.1, are the book's.
// Adapted from the Julia version by Max Lapan, under the MIT license. See THIRD-PARTY-NOTICES.txt.

// The book prints 89% intervals.
let precis (page: ContentWriter) (name: string) (shown: string array) (fit: Posterior) =
    let table = if shown.Length = 0 then fit else fit.Keep shown
    page.WriteHeading(1, RichText.FromString name)
    page.WriteLineFormat $"Divergences: {fit.Divergences}"
    page.Write(table.Summary 0.89)
    page.Write(fit.CheckSampling())

// m6.1: predict height from two legs that are almost the same length.
let legs page =
    let rng = Philox(61)
    let height = Array.init 100 (fun _ -> NormalDistribution(10., 2.).Sample rng)
    let leg = height |> Array.map (fun h -> h * (0.4 + 0.1 * rng.NextDouble()))
    let measure () = leg |> Array.map (fun length -> length + NormalDistribution(0., 0.02).Sample rng)

    let left = measure ()
    let right = measure ()

    bayes {
        let! a = parameter "a" (Normal(10., 100.))
        let! bl = parameter "bl" (Normal(2., 10.))
        let! br = parameter "br" (Normal(2., 10.))
        let! sigma = parameter "sigma" (Exponential 1.)
        let mu = a + bl * Expr.Constant left + br * Expr.Constant right
        do! observeValues "height" (Normal(mu, sigma)) height
        let! _ = deterministic "bl + br" (bl + br)
        return ()
    }
    |> build
    // The two slopes trade off along a narrow ridge. The default limit of 10 cuts some of the long trajectories short.
    |> _.Sample(NutsOptions(61UL, MaxDepth = 12))
    |> precis page "m6.1" [||]

// m11.7 and m11.8: compare admission by gender, first overall and then within departments. The counts are invented.
let admissions page =
    let genders = [| "male"; "female"; "male"; "female"; "male"; "female" |]
    let departments = [| "A"; "A"; "B"; "B"; "C"; "C" |]
    let admitted = Response.Binomial([| 240; 64; 90; 88; 18; 80 |], [| 400; 100; 200; 200; 100; 400 |])
    let gender = GroupIndex.Create(Series.Create(genders, name = "gender"), levels = [| "male"; "female" |])
    let department = GroupIndex.Create(Series.Create(departments, name = "department"), levels = [| "A"; "B"; "C" |])
    let male, female = [| 0 |], [| 1 |]

    let fit name (byDepartment: Step<Expr>) =
        bayes {
            let! a = parameterBy "a" gender (Normal(0., 1.5))
            let! delta = byDepartment
            do! observeSuccesses "admitted" (Binomial(Logistic(byRow gender a + delta))) admitted
            let! _ = deterministic "male - female" (Gather(a, male) - Gather(a, female))
            return ()
        }
        |> build
        |> _.Sample(NutsOptions(118UL, Draws = 4000))
        |> precis page name [||]

    fit "m11.7" (bayes { return Expr.Constant 0. })

    fit
        "m11.8"
        (bayes {
            let! delta = parameterBy "delta" department (Normal(0., 1.5))
            return byRow department delta
        })

// m13.3: estimate survival in 60 ponds, and compare the estimates with the truth.
let ponds page =
    let rng = Philox(133)
    let tadpoles = [| 5; 10; 25; 35 |] |> Array.collect (Array.replicate 15)
    let truth = tadpoles |> Array.map (fun _ -> 1. / (1. + exp (-NormalDistribution(1.5, 1.5).Sample(rng))))
    let survived =
        Array.map2
            (fun n p -> Seq.init n (fun _ -> rng.NextDouble()) |> Seq.filter (fun u -> u < p) |> Seq.length)
            tadpoles
            truth

    let fit =
        bayes {
            let! aBar = parameter "a_bar" (Normal(0., 1.5))
            let! sigma = parameter "sigma" (Exponential 1.)
            let! a = parameterOn "a" (Dimension("pond", tadpoles.Length)) (Normal(aBar, sigma))
            let! p = deterministic "p" (Logistic a)
            do! observeSuccesses "survived" (Binomial p) (Response.Binomial(survived, tadpoles))
        }
        |> build
        |> _.Sample(NutsOptions 133UL)

    fit |> precis page "m13.3" [| "a_bar"; "sigma" |]
    let pooled = fit["p"].Summaries()

    for size, ponds in [| 0 .. tadpoles.Length - 1 |] |> Array.groupBy (fun i -> tadpoles[i]) do
        let raw = ponds |> Array.averageBy (fun i -> abs (float survived[i] / float size - truth[i]))
        let partial = ponds |> Array.averageBy (fun i -> abs (pooled[i].Mean - truth[i]))
        page.WriteLineFormat $"Mean error in ponds of {size}: {raw:F3} from the raw share, {partial:F3} from the model"

// m12.3: count finished manuscripts. A zero comes from a day of drinking, or from a day of work that finished none.
let monks page =
    let rng = Philox(123)
    let y = Array.init 365 (fun _ -> if rng.NextDouble() < 0.2 then 0 else PoissonDistribution(1.).Sample rng)
    let isZero = y |> Array.map (fun count -> if count = 0 then 1. else 0.)

    bayes {
        let! ap = parameter "ap" (Normal(-1.5, 1.))
        let! al = parameter "al" (Normal(1., 0.5))
        let drank = LogLogistic ap + Log(Expr.Constant isZero) // The log of zero rules out a positive count.
        let worked = Log1mLogistic ap + Poisson(Exp al).LogProbabilities(Response.Poisson y)
        do! observeLogLikelihoods "y" (LogAddExp(drank, worked)) LikelihoodKind.Probability (Array.map float y)
        let! drink = deterministic "drink" (Logistic ap)
        let! rate = deterministic "rate" (Exp al)
        let! _ = deterministic "zeros" (drink + (1. - drink) * Exp(-rate))
        return ()
    }
    |> build
    |> _.Sample(NutsOptions 123UL)
    |> precis page "m12.3" [||]

    page.WriteLineFormat $"Observed share of zeros: {Array.average isZero:F3}"

do
    use page = new ConsoleContentWriter(Console.Out)
    legs page
    admissions page
    ponds page
    monks page
