// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Checks the population averages of the F# QuickStart. The C# tests check the C# version.
module Axiotypic.Bayesian.FSharp.Tests.ReferencePopulationTests

open System
open Axiotypic.Modeling
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp
open Xunit

// The draws have rates (0.2, 0.8) and (0.8, 0.2), with weights 3 and 1. The expected values are worked by hand.
// For counts 1 and 3, (0.2 + 3 * 0.8) / 4 = 0.65, (0.8 + 3 * 0.2) / 4 = 0.35 and (3 * 0.65 + 0.35) / 4 = 0.575.
[<Theory>]
[<InlineData(1, 3, 0.65, 0.35, 0.575)>]
[<InlineData(3, 1, 0.35, 0.65, 0.425)>]
[<InlineData(1, 1, 0.5, 0.5, 0.5)>]
[<InlineData(0, 7, 0.8, 0.2, 0.65)>]
[<InlineData(Int32.MaxValue, Int32.MaxValue, 0.5, 0.5, 0.5)>]
let ``Cell counts weight within a draw and draw weights across`` a b first second mean =
    let average = (ReferencePopulation.twoDraws [| 0, a; 1, b |]).["average"]
    let draws = average.Draws()
    Assert.Equal(2, draws.Length)
    Assert.Equal(first, draws[0], 1e-12)
    Assert.Equal(second, draws[1], 1e-12)
    Assert.Equal(mean, average.Summary().Mean, 1e-12)

let private refused population =
    let error = Assert.ThrowsAny<ArgumentException>(fun () -> ReferencePopulation.twoDraws population |> ignore)
    Assert.Equal("population", error.ParamName)
    error

[<Fact>]
let ``A negative number is refused`` () =
    Assert.IsType<ArgumentOutOfRangeException>(refused [| 0, 5; 1, -1 |]) |> ignore
    Assert.IsType<ArgumentOutOfRangeException>(refused [| -1, 5 |]) |> ignore

[<Fact>]
let ``A population with no trials is refused`` () =
    Assert.Contains("no trials", (refused [| 0, 0; 1, 0 |]).Message)
    Assert.Contains("no trials", (refused [||]).Message)

[<Theory>]
[<InlineData(3)>]
[<InlineData(0)>]
let ``A group that was not fitted needs a rate`` trials =
    Assert.Contains("did not fit group 2", (refused [| 0, 1; 2, trials |]).Message)

[<Fact>]
let ``Unfitted cells need one explicit rate per draw`` () =
    let fitted = Expr.Constant([| 0.2; 0.8 |])
    let ambiguous = Some(Expr.Constant([| 0.1; 0.9 |]))
    let error =
        Assert.Throws<ArgumentException>(fun () ->
            ReferencePopulation.ratePerTrial fitted ambiguous [| 2, 10; 3, 20 |] |> ignore)
    Assert.Equal("newGroupRate", error.ParamName)

[<Fact>]
let ``A new group uses the rate that the caller gives`` () =
    let model =
        bayes {
            let! x = parameterOn "x" (Dimension("group", 2)) (Normal(0., 1.))
            let! _ = deterministic "rate" (Functions.Logistic x)
            return ()
        }
        |> build

    let prior = model.SamplePrior(50, 173UL)
    let next = prior.BeginUpdate()
    let given = Some(Expr.FromDouble 0.25)
    let cells = [| 1, 20; 2, 50; 3, 10 |]
    next.Deterministic("average", ReferencePopulation.ratePerTrial (next.Fitted "rate") given cells) |> ignore
    let fresh = next.Parameter("newDeviation", Normal(0., 1.))
    let shared =
        ReferencePopulation.ratePerTrial (next.Fitted "rate") (Some(Functions.Logistic fresh)) [| 1, 20; 2, 60 |]
    next.Deterministic("shared", shared) |> ignore
    let result = next.Update()

    // Groups 2 and 3 are new, with 60 of the 80 trials.
    Array.iter2
        (fun rate average -> Assert.Equal((20. * rate + 60. * 0.25) / 80., average, 1e-12))
        (prior["rate"].Draws 1)
        (result["average"].Draws())

    // With one new group, all 60 trials use the same fresh deviation from this draw.
    let deviations = result["newDeviation"].Draws()
    let fitted = prior["rate"].Draws 1
    result["shared"].Draws()
    |> Array.iteri (fun i actual ->
        let rate = 1. / (1. + exp (-deviations[i]))
        Assert.Equal((20. * fitted[i] + 60. * rate) / 80., actual, 1e-12))

[<Fact>]
let ``Each average is the average of the rates of its trials`` () =
    // The study and the plan of QuickStart. These rules hold for any draws, so prior draws will do.
    let trials = [| 12; 45; 8; 110; 30; 22; 64; 5 |]
    let plan = [| 2, 60; 4, 40; 8, 100 |]
    let model =
        bayes {
            let! x = parameterOn "x" (Dimension("group", trials.Length)) (Normal(0., 1.))
            let! _ = deterministic "rate" (Functions.Logistic x)
            return ()
        }
        |> build

    let next = model.SamplePrior(1000, 173UL).BeginUpdate()
    next.Retain "rate" |> ignore
    let fitted = next.Fitted "rate"
    let fresh = Functions.Logistic(next.Parameter("newDeviation", Normal(0., 1.)))
    next.Deterministic("newRate", fresh) |> ignore
    next.Deterministic("studyRate", ReferencePopulation.ratePerTrial fitted None (Array.indexed trials)) |> ignore
    let planRate = ReferencePopulation.ratePerTrial fitted (Some fresh) plan
    next.Deterministic("planRate", planRate) |> ignore
    next.Deterministic("planCount", 200. * planRate) |> ignore
    let result = next.Update()

    let rates = result["rate"].Summaries() |> Seq.map _.Mean |> Array.ofSeq
    let study = Array.map2 (fun n rate -> float n / 296. * rate) trials rates |> Array.sum
    Assert.Equal(study, result["studyRate"].Summary().Mean, 1e-12)
    let rate = result["planRate"].Summary()
    let count = result["planCount"].Summary()
    Assert.Equal(0.3 * rates[2] + 0.2 * rates[4] + 0.5 * result["newRate"].Summary().Mean, rate.Mean, 1e-12)
    Assert.Equal(200. * rate.Mean, count.Mean, 1e-10)
    Assert.Equal(200. * rate.StandardDeviation, count.StandardDeviation, 1e-10)
    Assert.Equal(200. * rate.Lower, count.Lower, 1e-10)
    Assert.Equal(200. * rate.Upper, count.Upper, 1e-10)
