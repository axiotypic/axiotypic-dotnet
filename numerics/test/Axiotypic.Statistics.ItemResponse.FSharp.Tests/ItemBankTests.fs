// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Calls the library from F#, with the examples of its README. The C# tests cover the calculations.
module Axiotypic.Statistics.ItemResponse.FSharp.Tests.ItemBankTests

open System
open System.Collections.Generic
open System.IO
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
let ``the items of a fit can be checked`` () =
    let rows = bank.Simulate(people = 2_000, seed = 42UL).ToDataFrame()
    let asked = rows.Column<string> "item"

    // One child in five says yes to this word without knowing it.
    let said =
        rows.Column<int> "answer"
        |> Seq.mapi (fun row answer -> if asked[row] = "think" && row / words.Length % 5 = 0 then 1 else answer)
        |> Array.ofSeq

    let guesses = ItemResponses.Create(rows.Column<string> "person", asked, Series.Create said)
    let fit = ItemResponseModel.Fit(guesses, ItemModel.TwoParameter).GetFitOrThrow()

    let doubtful =
        [
            for check in fit.CheckItems guesses do
                if check.PValue < 0.05 then string check
        ]

    Assert.Equal<string>([ "think: a gap of 0.066, with a p-value of 2.5E-05" ], doubtful)

[<Fact>]
let ``the pairs of items of a fit can be checked`` () =
    let rows = bank.Simulate(people = 1_000, seed = 42UL).ToDataFrame()
    let asked = rows.Column<string> "item"
    let ticks = rows.Column<int> "answer" |> Array.ofSeq

    // One parent in four gives "dog" the answer to the word before it.
    let copied =
        ticks
        |> Array.mapi (fun row tick ->
            if asked[row] = "dog" && row / words.Length % 4 = 0 then ticks[row - 1] else tick)

    let lists = ItemResponses.Create(rows.Column<string> "person", asked, Series.Create copied)
    let fit = ItemResponseModel.Fit(lists, ItemModel.TwoParameter).GetFitOrThrow()

    let alike =
        [
            for pair in fit.CheckPairs lists do
                if pair.PValue < 0.001 then string pair
        ]

    Assert.Equal<string>(
        [
            "ball and dog: an extra correlation of 0.24, with a p-value of 1.1E-09"
            "ball and milk: an extra correlation of -0.12, with a p-value of 0.00065"
        ],
        alike
    )

[<Fact>]
let ``the shape of ability can be checked`` () =
    let twoAges = AbilityPrior.Mixture([| 0.3; 0.7 |], [| 1.4; -0.6 |], [| 0.4; 0.4 |])

    let getWrongCurves (answers: ItemResponses) =
        let fit = ItemResponseModel.Fit(answers, ItemModel.TwoParameter).GetFitOrThrow()

        [
            for check in fit.CheckAbility answers do
                if check.PValue < 0.05 then string check
        ]

    Assert.Empty(getWrongCurves (bank.Simulate(people = 1_000, seed = 42UL)))

    Assert.Equal<string>(
        [ "everyone: a gap of 0.128, with a p-value of 8.9E-06" ],
        getWrongCurves (bank.WithPrior(twoAges).Simulate(people = 1_000, seed = 42UL))
    )

[<Fact>]
let ``an item can be checked in two groups`` () =
    // The second group finds "car" harder by 1, and it knows fewer of the words.
    let simulate (group: string) (average: float) (added: float) seed =
        let places =
            [| for place, word in Seq.indexed words -> difficulty[place] + (if word = "car" then added else 0.0) |]

        let table =
            ItemBank
                .FromDifficulty(words, discrimination, places)
                .WithPrior(AbilityPrior.Normal(average, 1.0))
                .Simulate(people = 800, seed = seed)
                .ToDataFrame()

        Seq.zip3 (table.Column<string> "person") (table.Column<string> "item") (table.Column<int> "answer")
        |> Seq.map (fun (person, item, answer) -> $"{group} {person}", item, answer)
        |> List.ofSeq

    let people, items, ticks =
        simulate "north" 0.4 0.0 1UL @ simulate "south" -0.4 1.0 2UL |> Array.ofList |> Array.unzip3
    let answers = ItemResponses.Create(Series.Create people, Series.Create items, Series.Create ticks)
    let groups = dict [ for person in answers.People -> person, person.Split(' ')[0] ] |> Dictionary

    let getUnequal (fit: ItemFit) (links: string list) =
        [
            for check in fit.CheckGroups(answers, groups, links) do
                if check.PValue < 0.01 then
                    Assert.InRange(check.DifficultyDifference, 0.6, 1.2)
                    check.Name
        ]

    match ItemResponseModel.Fit(answers, ItemModel.Rasch, groups) with
    | :? ItemFitResult.Fitted as result ->
        Assert.Equal<string>([ "car" ], getUnequal result.Fit [ "dog"; "milk"; "jump" ])
    | result -> failwith (string result)

    // Nobody asks the second group about "ball".
    let asked =
        Array.zip3 people items ticks
        |> Array.filter (fun (person, item, _) -> item <> "ball" || person.StartsWith "north")

    let fewer =
        let people, items, ticks = Array.unzip3 asked
        ItemResponses.Create(Series.Create people, Series.Create items, Series.Create ticks)

    let blanks =
        let fit = ItemResponseModel.Fit(fewer, ItemModel.Rasch, groups).GetFitOrThrow()

        [
            for check in fit.CheckGroups(fewer, groups, [ "dog"; "milk"; "jump" ]) do
                match Option.ofNullable check.BlankReason with
                | Some ItemGroupBlankReason.TooFewAnswers -> $"{check.Name} needs more answers"
                | Some _ -> string check
                | None -> ()
        ]

    Assert.Equal<string>([ "ball needs more answers" ], blanks)

[<Fact>]
let ``the answers of each person can be checked`` () =
    let quiz =
        ItemBank.FromDifficulty(
            [ for number in 1..20 -> $"question {number}" ],
            Array.create 20 1.4,
            [| for place in 0..19 -> -1.9 + 0.2 * float place |]
        )

    let sheets = quiz.Simulate(people = 500, seed = 42UL).ToDataFrame()
    let marks = sheets.Column<int> "answer" |> Array.ofSeq

    // The computer read the sheet of the seventh pupil from the bottom up.
    System.Array.Reverse(marks, 6 * 20, 20)

    let marked = ItemResponses.Create(sheets.Column<string> "person", sheets.Column<string> "item", Series.Create marks)

    let unusual =
        [
            for person in quiz.CheckPeople marked do
                if person.PValue < 0.0001 then string person
        ]

    Assert.Equal<string>([ "person 7: an agreement of -1.29, with a p-value of 7.2E-11" ], unusual)

[<Fact>]
let ``a bank can be saved to a file and loaded`` () =
    let save (path: string) (bank: ItemBank) =
        use file = File.Create path
        bank.Save file

    let load (path: string) =
        use file = File.OpenRead path
        ItemBank.Load file

    let path = Path.GetTempFileName()

    try
        save path bank
        let loaded = load path

        let score (bank: ItemBank) = bank.ScorePerson([| "milk"; "jump"; "think" |], [| 1; 1; 0 |])

        Assert.Equal((score bank).Value, (score loaded).Value)
        Assert.Equal((score bank).StandardError, (score loaded).StandardError)
    finally
        File.Delete path

[<Fact>]
let ``a test can choose each item from the answers so far`` () =
    let vocabulary =
        ItemBank.FromDifficulty(
            [ for i in 0..199 -> $"word {i}" ],
            [ for i in 0..199 -> 1.5 + 0.1 * float (i % 10) ],
            [ for i in 0..199 -> -2.5 + 0.025 * float i ]
        )

    let rules = AdaptiveTestOptions(MinimumItems = 10, MaximumItems = 40, StandardError = 0.25)

    let rec run (test: AdaptiveTest) says =
        match test.Next with
        | null -> test
        | next ->
            test.Record(next, says next)
            run test says

    let finished = run (AdaptiveTest(vocabulary, rules)) (fun word -> int (word.Substring 5) < 120)
    Assert.Equal(
        "0.52 with an error of 0.25, after 14 words",
        $"{finished.Score}, after {finished.Answers.Count} words"
    )

    let continued = AdaptiveTest.Resume(vocabulary, finished.AnsweredItems, finished.Answers, rules)
    Assert.Null continued.Next
    Assert.Equal(finished.Score.Value, continued.Score.Value)

    let pupils = vocabulary.Simulate(people = 2_000, seed = 7UL)
    let replay = AdaptiveTest.Replay(vocabulary, pupils, rules)
    Assert.Equal(14.9, Math.Round(replay.MeanLength, 1))
    Assert.Equal(0.976, Math.Round(replay.Correlation, 3))
    Assert.Equal(0.970, Math.Round(replay.TrueCorrelation.Value, 3))

[<Fact>]
let ``a fit can give each group its own curve`` () =
    let simulate (age: string) average (range: string array) seed =
        let isAsked = words |> Array.map (fun word -> Array.contains word range)
        let take values = Array.zip isAsked values |> Array.filter fst |> Array.map snd

        let form =
            ItemBank
                .FromDifficulty(range, take discrimination, take difficulty)
                .WithPrior(AbilityPrior.Normal(average, 0.6))

        let rows = form.Simulate(people = 1_000, seed = seed).ToDataFrame()

        Seq.zip3 (rows.Column<string> "person") (rows.Column<string> "item") (rows.Column<int> "answer")
        |> Seq.map (fun (number, item, answer) -> $"{age} {number}", item, answer)

    let children, asked, said =
        Seq.append (simulate "younger" -0.8 words[..4] 1UL) (simulate "older" 0.8 words[3..] 2UL)
        |> Array.ofSeq
        |> Array.unzip3

    let twoAges = ItemResponses.Create(Series.Create children, Series.Create asked, Series.Create said)
    let ages = dict [ for child in twoAges.People -> child, child.Split(' ')[0] ] |> Dictionary

    let text =
        match ItemResponseModel.Fit(twoAges, ItemModel.TwoParameter, ages) with
        | :? ItemFitResult.Fitted as result -> string result.Fit.Groups[0]
        | :? ItemFitResult.Failure as failure -> $"{failure.Error} {failure.Group}"
        | _ -> ""

    Assert.Equal("younger: 1000 people, with a mean of -0.76 and a standard deviation of 0.65", text)

[<Fact>]
let ``a fit can estimate the shape of ability`` () =
    let sample = bank.Simulate(people = 1_000, seed = 42UL)

    match ItemResponseModel.Fit(sample, ItemModel.TwoParameter, AbilityShape.Estimated) with
    | :? ItemFitResult.Failure as failure -> Assert.Equal(ItemFitError.UnresolvedShape, failure.Error)
    | _ -> Assert.Fail "Eight items do not settle the shape."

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
