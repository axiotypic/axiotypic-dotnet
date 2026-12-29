// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Checks the population averages of the F# QuickStart. The C# tests check the C# version.
module Axiotypic.Statistics.Bayesian.FSharp.Tests.ReferencePopulationTests

open System
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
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
