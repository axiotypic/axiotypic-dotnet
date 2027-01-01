// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.CategoricalTests

open System
open Xunit
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing

let private labels = [| "home"; "school"; "clinic" |]

[<Fact>]
let ``The guide fits one answer per row and predicts a new place`` () =
    let rows = [| "home"; "school"; "clinic"; "school"; "home"; "school"; "home"; "school" |]
    let answers = UnorderedAnswers(labels, ReadOnlySpan<string> rows)
    let distance = [| -2.; -1.; 0.; 1.; 2.; -1.; 0.; 1. |]
    let model =
        bayes {
            let! school = parameter "school" (Normal(0., 1.))
            let! clinic = parameter "clinic" (Normal(0., 1.))
            let law = categorical [| school * distance; clinic * distance |]
            do! observeAnswers "place" law answers
            do! outcomeAnswers "next" (categorical [| school; clinic |]) labels 1
        }
        |> build

    let token = TestContext.Current.CancellationToken
    let fit = model.Sample(NutsOptions(1691UL, Chains = 2, Warmup = 200, Draws = 200), cancellationToken = token)
    let chance = model.PredictExpectedResponse(fit, token)["next"]
    let simulated = model.Simulate(fit, 1692UL, token)["next"]
    let loo = model.LogLikelihood(fit, "place", token).Loo(token)
    Assert.Equal(8, loo.Pointwise.Count)
    Assert.Equal(3, chance.Length)
    let school = fit["school"].Draws()
    let clinic = fit["clinic"].Draws()
    let p = chance.Draws 1
    for i in 0 .. p.Length - 1 do
        Assert.Equal(exp school[i] / (1. + exp school[i] + exp clinic[i]), p[i], 1e-14)
    for position in simulated.Draws 0 do
        Assert.InRange(position, 0., 2.)
        Assert.Equal(Math.Truncate position, position)

[<Fact>]
let ``The first answer is the reference and unknown labels fail`` () =
    let model = Model()
    let data = UnorderedAnswers(labels, ReadOnlySpan<string> [| "school" |])
    let x = model.FreeParameter("x")
    let distribution = categorical [| x; Expr.Zero |]
    model.Observe("place", distribution, data)
    let value, slopes = evaluate model [| log 2. |]
    Assert.Equal(log 0.5, value, 1e-14)
    Assert.Equal(0.5, slopes[0], 1e-14)
    Assert.Throws<ArgumentException>(fun () -> UnorderedAnswers(labels, ReadOnlySpan<string> [| "other" |]) |> ignore)
    |> ignore

[<Fact>]
let ``The guide predicts counts that sum to the number of trials`` () =
    let rows = [| [| 3; 2; 1 |]; [| 1; 4; 0 |] |]
    let counts = Response.Multinomial(ReadOnlySpan<int array> rows)
    let miles = [| -1.; 1. |]
    let grouped =
        bayes {
            let! a = parameter "school" (Normal(0., 1.))
            let! b = parameter "clinic" (Normal(0., 1.))
            do! observeAnswerCounts "place" (categorical [| a * miles; b * miles |]) labels counts
            do! outcomeAnswerCounts "next" (categorical [| a; b |]) labels [| 10 |]
        }
        |> build

    let token = TestContext.Current.CancellationToken
    let draws = grouped.Sample(NutsOptions(1691UL, Chains = 2, Warmup = 200, Draws = 200), cancellationToken = token)
    let expected = grouped.PredictExpectedResponse(draws, token)["next"]
    let totals = grouped.Simulate(draws, 1692UL, token)["next"]
    Assert.Equal(2, grouped.LogLikelihood(draws, "place", token).Loo(token).Pointwise.Count)
    let p = expected.Draws 0
    let first, second = draws["school"].Draws(), draws["clinic"].Draws()
    let home, school, clinic = totals.Draws 0, totals.Draws 1, totals.Draws 2
    for i in 0 .. p.Length - 1 do
        Assert.Equal(10. / (1. + exp first[i] + exp second[i]), p[i], 1e-13)
        Assert.Equal(10., home[i] + school[i] + clinic[i])
