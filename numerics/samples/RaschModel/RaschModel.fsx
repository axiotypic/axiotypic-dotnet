#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// How hard is each word, and how many words does each child know?
//
// In the Rasch model, the log odds of a yes are the ability of the child minus the difficulty of the word. That is a
// logistic model with one coefficient for each word and an intercept that varies between children.

open System
open System.Numerics.Tensors
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.Distributions
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let at (table: ReadOnlyTensorSpan<float>) row column =
    table[ReadOnlySpan<nativeint> [| nativeint row; nativeint column |]]

let groups name count (rows: int array) =
    Series.Create(rows, name = name, categories = CategorySet<int>([| 0 .. count - 1 |]))

let spread (fit: MixedModelFit) block = sqrt (at fit.Varying[block].Covariance 0 0)

let error (fit: MixedModelFit) i = sqrt (at fit.Covariance i i)

// Each of 1,000 children was asked for four words. The first digit is the answer for "cup", and 1 is a yes.
let four = [| "cup"; "boat"; "bridge"; "umbrella" |]

let children =
    [|
        "0000", 138
        "0001", 19
        "0010", 16
        "0011", 7
        "0100", 52
        "0101", 15
        "0110", 28
        "0111", 16
        "1000", 141
        "1001", 28
        "1010", 47
        "1011", 29
        "1100", 149
        "1101", 58
        "1110", 127
        "1111", 130
    |]
    |> Array.collect (fun (answers, count) ->
        Array.replicate count [| for answer in answers -> if answer = '1' then 1 else 0 |])

// The table has one row for each answer. Leave out the row if a child was not asked for a word. An ordered set keeps the
// words in this order. Other sets sort them, and then coefficient i would not belong to four[i].
let says = Series.Create(Array.concat children, name = "says")
let words4 = Array.concat (Array.replicate children.Length four)
let word = Series.Create(words4, name = "word", categories = CategorySet<string>(four, ordered = true))
let child = groups "child" children.Length (Array.init words4.Length (fun row -> row / four.Length))
let rasch = Bernoulli(says).On(Categorical(word, Coding.Indicators()) + Varying(Intercept, child))

// The likelihood averages over the ability of each child. With four answers for each, one point is too few.
let rough = GeneralizedLinearMixedModel.Fit(rasch, MixedModelMethod.Laplace).GetFitOrThrow()

let fit =
    GeneralizedLinearMixedModel.Fit(rasch, MixedModelMethod.AdaptiveQuadrature, quadratureOrder = 25).GetFitOrThrow()

let inSpreads value = value / spread fit 0

// Next, ask why some children know more words and why some words are harder. These answers are simulated from known
// values. Age is in years from 6, and length is in letters from 6.
let words =
    [|
        "sun"
        "cup"
        "leaf"
        "boat"
        "snow"
        "table"
        "river"
        "bread"
        "plant"
        "garden"
        "window"
        "pocket"
        "bridge"
        "blanket"
        "kitchen"
        "morning"
        "picture"
        "umbrella"
        "mountain"
        "elephant"
        "sandwich"
        "breakfast"
        "butterfly"
        "newspaper"
    |]

let pupils = 400
let schools = 20
let ageEffect = 0.8
let lengthEffect = -0.5

// Between children of one age and school, between schools, and between words of one length.
let spreads = [| 1.; 0.5; 0.5 |]
let random = Philox 1445UL
let normal () = NormalDistribution.Standard.Sample random
let schoolEffects = Array.init schools (fun _ -> spreads[1] * normal ())
let wordEffects = Array.init words.Length (fun _ -> spreads[2] * normal ())

let simulated =
    [|
        for i in 0 .. pupils - 1 do
            let age = 4. * random.NextDouble() - 2.
            let ability = ageEffect * age + schoolEffects[i % schools] + spreads[0] * normal ()
            age,
            [|
                for j in 0 .. words.Length - 1 do
                    let logOdds = ability + lengthEffect * float (words[j].Length - 6) + wordEffects[j]
                    if random.NextDouble() < 1. / (1. + exp -logOdds) then 1 else 0
            |]
    |]

let ages = simulated |> Array.map fst
let knows = Series.Create(simulated |> Array.collect snd, name = "knows")
let pupilRows = Array.init (pupils * words.Length) (fun row -> row / words.Length)
let wordRows = Array.init (pupils * words.Length) (fun row -> row % words.Length)
let pupil = groups "pupil" pupils pupilRows
let item = groups "word" words.Length wordRows
let school = groups "school" schools (pupilRows |> Array.map (fun i -> i % schools))
let age = Series.Create(pupilRows |> Array.map (fun i -> ages[i]), name = "age")
let length = Series.Create(wordRows |> Array.map (fun j -> float (words[j].Length - 6)), name = "length")

let together =
    let varying = Varying(Intercept, pupil) + Varying(Intercept, school) + Varying(Intercept, item)
    GeneralizedLinearMixedModel
        .Fit(Bernoulli(knows).On(Intercept + Effect age + Effect length + varying))
        .GetFitOrThrow()

// For comparison, estimate an ability for each child first and then fit a line to those abilities.
let line =
    let alone =
        GeneralizedLinearMixedModel
            .Fit(
                Bernoulli(knows).On(Categorical(item, Coding.Indicators()) + Varying(Intercept, pupil)),
                MixedModelMethod.AdaptiveQuadrature
            )
            .GetFitOrThrow()
    let ownAge = Series.Create(ages, name = "age")
    let scores = Series.Create(Array.init pupils (fun i -> at alone.Varying[0].Modes i 0), name = "score")
    GeneralizedLinearModel
        .FitGaussian(Gaussian(scores).On(Intercept + Effect ownAge))
        .GetFitOrThrow()
        .GetCoefficientTest(1)

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteHeading(1, "The spread of ability")
    page.WriteTable(
        [ "Laplace", rough; "Quadrature", fit ],
        ContentColumn("Method", (fun (name, _) -> name)),
        ContentColumn("Points", (fun (_, fit) -> fit.QuadratureOrder)),
        ContentColumn("SD of ability", (fun (_, fit) -> spread fit 0), Format = "F5"),
        ContentColumn("Log likelihood", (fun (_, fit) -> fit.LogLikelihood), Format = "F6")
    )

    // A coefficient is the log odds of a yes from an average child, so the difficulty is minus the coefficient.
    page.WriteHeading(1, "How hard is each word?")
    page.WriteTable(
        four
        |> Array.mapi (fun i name ->
            {|
                Name = name
                Yes = children |> Array.sumBy (Array.item i)
                Difficulty = -fit.Coefficients[i]
                Error = error fit i
            |}),
        ContentColumn("Word", _.Name),
        ContentColumn("Yes", _.Yes),
        ContentColumn("Difficulty", _.Difficulty, Format = "F5"),
        ContentColumn("Std. error", _.Error, Format = "F5"),
        ContentColumn("In SDs of ability", (fun row -> inSpreads row.Difficulty), Format = "F5")
    )

    // Every child with the same number of yes answers gets the same ability, whichever words they were.
    page.WriteHeading(1, "How able is each child?")
    page.WriteTable(
        [
            for yes in 0 .. four.Length do
                let first = children |> Array.findIndex (fun answers -> Array.sum answers = yes)
                let count = children |> Array.filter (fun answers -> Array.sum answers = yes) |> Array.length
                {| Yes = yes; Children = count; Ability = at fit.Varying[0].Modes first 0 |}
        ],
        ContentColumn("Yes answers", _.Yes),
        ContentColumn("Children", _.Children),
        ContentColumn("Ability", _.Ability, Format = "F3"),
        ContentColumn("In SDs of ability", (fun row -> inSpreads row.Ability), Format = "F3")
    )

    page.WriteHeading(1, "What do age and length explain?")
    page.WriteTable(
        [
            {|
                Name = "Age, one model"
                Truth = ageEffect
                Estimate = together.Coefficients[1]
                Error = error together 1
            |}
            {|
                Name = "Length, one model"
                Truth = lengthEffect
                Estimate = together.Coefficients[2]
                Error = error together 2
            |}
            {| Name = "Age, from scores"; Truth = ageEffect; Estimate = line.Estimate; Error = line.StandardError |}
        ],
        ContentColumn("Effect", _.Name),
        ContentColumn("True value", _.Truth, Format = "F2"),
        ContentColumn("Estimate", _.Estimate, Format = "F3"),
        ContentColumn("Std. error", _.Error, Format = "F3")
    )
    page.WriteHeading(1, "What is left between children, schools and words?")
    page.WriteTable(
        [ "Children"; "Schools"; "Words" ]
        |> List.mapi (fun i name -> {| Name = name; Truth = spreads[i]; Estimate = spread together i |}),
        ContentColumn("Between", _.Name),
        ContentColumn("True SD", _.Truth, Format = "F2"),
        ContentColumn("Estimate", _.Estimate, Format = "F3")
    )
