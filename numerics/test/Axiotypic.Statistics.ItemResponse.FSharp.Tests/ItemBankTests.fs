// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Calls the library from F#, with the examples of its README. The C# tests cover the calculations.
module Axiotypic.Statistics.ItemResponse.FSharp.Tests.ItemBankTests

open System
open Axiotypic.DataFrames
open Axiotypic.Statistics.ItemResponse
open Xunit

let private words = [| "ball"; "dog"; "milk"; "car"; "jump"; "tree"; "think"; "because" |]

let private discrimination = [| 1.2; 1.5; 1.8; 2.0; 1.6; 1.4; 1.9; 1.3 |]
let private difficulty = [| -1.6; -1.2; -0.7; -0.3; 0.2; 0.6; 1.1; 1.7 |]
let private bank = ItemBank.FromDifficulty(words, discrimination, difficulty)

[<Fact>]
let ``a table of answers gives a score for each person`` () =
    let child = Series.Create [| "Zoe"; "Zoe"; "Zoe"; "Adam"; "Adam"; "Adam"; "Adam"; "Adam" |]

    let word = Series.Create [| "milk"; "jump"; "think"; "ball"; "dog"; "milk"; "car"; "jump" |]

    let says = Series.Create [| 1; 1; 0; 1; 1; 1; 1; 1 |]
    let answers = ItemResponses.Create(child, word, says)

    let scores = bank.Score answers
    let zoe = scores["Zoe"]
    let struct (lower, upper) = zoe.GetInterval 0.95

    Assert.Equal("0.44 with an error of 0.64", string zoe)
    Assert.Equal(-0.81, Math.Round(lower, 2))
    Assert.Equal(1.69, Math.Round(upper, 2))
    Assert.Equal(5, scores[1].AnswerCount)
    Assert.Equal<string>([ "Zoe"; "Adam" ], scores.People)

[<Fact>]
let ``simulated people can be scored`` () =
    let simulated = bank.Simulate(people = 1_000, seed = 42UL)

    let held =
        Seq.zip (bank.Score simulated) (nonNull simulated.TrueAbilities)
        |> Seq.filter (fun (score, truth) ->
            let struct (low, high) = score.GetInterval 0.95
            low <= truth && truth <= high)
        |> Seq.length

    Assert.Equal(950, held)

[<Fact>]
let ``one person can be scored with another method and prior`` () =
    let group = bank.WithPrior(AbilityPrior.Mixture([| 1.0; 1.0 |], [| -0.8; 0.8 |], [| 0.6; 0.6 |]))
    let everyYes = Array.create words.Length 1

    let score = group.ScorePerson(words, everyYes)
    let likeliest = group.ScorePerson(words, everyYes, ScoreMethod.MaximumLikelihood)

    Assert.True score.HasValue
    Assert.False likeliest.HasValue

[<Fact>]
let ``simulated answers can be fitted`` () =
    let sample = bank.Simulate(people = 1_000, seed = 42UL)

    let text =
        match ItemResponseModel.Fit(sample, ItemModel.TwoParameter) with
        | :? ItemFitResult.Fitted as result -> string result.Fit.Items[2]
        | :? ItemFitResult.Failure as failure -> string failure.Error
        | _ -> ""

    Assert.Equal("milk: discrimination 1.78 with an error of 0.19, difficulty -0.63 with an error of 0.07", text)

[<Fact>]
let ``answers that give no fit name the reason`` () =
    let child = Series.Create [| "Zoe"; "Zoe"; "Adam"; "Adam" |]
    let word = Series.Create [| "milk"; "jump"; "milk"; "jump" |]
    let answers = ItemResponses.Create(child, word, Series.Create [| 1; 0; 1; 1 |])

    match ItemResponseModel.Fit(answers, ItemModel.Rasch) with
    | :? ItemFitResult.Failure as failure ->
        Assert.Equal(ItemFitError.TooFewItems, failure.Error)
        Assert.Equal<string>([ "milk"; "jump" ], failure.Unresolved |> Seq.map _.Name)
    | _ -> Assert.Fail "Two people cannot place an item."
