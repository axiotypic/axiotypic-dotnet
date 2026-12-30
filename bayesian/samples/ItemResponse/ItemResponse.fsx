#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// How hard is each word, how well does it separate children who know many words from children who know few, and does
// the model fit?
//
// The log odds of a yes are the discrimination of the word times the gap between the ability of the child and the
// difficulty of the word. The answers are simulated from known values.

open System
open System.Numerics.Tensors
open System.Threading.Tasks
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Distributions
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Bayesian.Functions

let childCount = 400
let words = "sun cup leaf boat snow table river ship garden pocket bridge kitchen umbrella mountain butterfly".Split ' '
let boat = Array.IndexOf(words, "boat")
let ship = Array.IndexOf(words, "ship")

// Difficulties are evenly spaced from -1.5 to 1.5. "ship" has the same true values as "boat".
let random = Philox 1446UL
let normalDraw () = NormalDistribution.Standard.Sample random
let trueDifficulty = Array.init words.Length (fun j -> -1.5 + 3. * float j / float (words.Length - 1))
let trueSlope = Array.init words.Length (fun _ -> 1.2 * exp (0.3 * normalDraw ()))
trueDifficulty[ship] <- trueDifficulty[boat]
trueSlope[ship] <- trueSlope[boat]

// Each child was asked for about 70% of the words. A word that was not asked has no row.
let trueAbility = Array.zeroCreate<float> childCount
let rows =
    [|
        for i in 0 .. childCount - 1 do
            trueAbility[i] <- normalDraw ()
            let mutable boatAnswer = None
            for j in 0 .. words.Length - 1 do
                let asked = random.NextDouble() < 0.7
                let chance = 1. / (1. + exp (-(trueSlope[j] * (trueAbility[i] - trueDifficulty[j]))))
                let own = if random.NextDouble() < chance then 1 else 0
                let copies = random.NextDouble() < 0.6
                if asked then
                    // Break the model on purpose. After "boat", 60% of the children repeat that answer for "ship".
                    let yes = if j = ship && copies then defaultArg boatAnswer own else own
                    if j = boat then boatAnswer <- Some yes
                    struct (i, j, yes)
    |]
let child = rows |> Array.map (fun struct (i, _, _) -> i)
let word = rows |> Array.map (fun struct (_, j, _) -> j)
let says = rows |> Array.map (fun struct (_, _, yes) -> yes)
let children = GroupIndex.Create(Series.Create(child, name = "child"), levels = [| 0 .. childCount - 1 |])
let items = GroupIndex.Create(Series.Create(word |> Array.map (fun j -> words[j]), name = "word"), levels = words)

// The prior of ability sets the zero and the unit of the scale. The prior of discrimination allows only positive values,
// so the scale cannot turn around.
let model =
    bayes {
        let! ability = parameterBy "ability" children (normal 0. 1.)
        let! discrimination = parameterBy "discrimination" items (logNormal 0. 0.5)
        let! difficulty = parameterBy "difficulty" items (normal 0. 2.)
        let chance = Logistic(discrimination[items] * (ability[children] - difficulty[items]))
        do! observeSuccesses "says" (binomial chance) (Response.Bernoulli(ReadOnlySpan<int> says))
    }
    |> build
let fit = model.Sample(NutsOptions 1446UL)

// The log probability of all the answers of each child. Multiply the probabilities at each ability on a grid, then
// average the products with the weights of the normal prior.
let logProbabilities (slopes: float array) (difficulties: float array) =
    let grid = [| for i in -20 .. 20 -> float i / 4. |]
    let total = log (grid |> Array.sumBy (fun z -> exp (-0.5 * z * z)))
    let logOdds = Array.init words.Length (fun j -> grid |> Array.map (fun z -> slopes[j] * (z - difficulties[j])))
    let no = logOdds |> Array.map (Array.map (fun x -> -log(1. + exp x)))
    let yes = logOdds |> Array.map (Array.map (fun x -> -log(1. + exp -x)))
    let sums = Array.init childCount (fun _ -> grid |> Array.map (fun z -> -0.5 * z * z - total))
    for r in 0 .. says.Length - 1 do
        let sum = sums[child[r]]
        let answer = if says[r] = 1 then yes[word[r]] else no[word[r]]
        TensorPrimitives.Add(ReadOnlySpan<float> sum, ReadOnlySpan<float> answer, Span<float> sum)

    // Subtract the largest term first, so that the exponentials do not all round to zero.
    sums
    |> Array.map (fun sum ->
        let largest = Array.max sum
        largest + log (sum |> Array.sumBy (fun x -> exp (x - largest))))

let averageOverAbility () =
    let slopes = Array.init words.Length (fun j -> fit["discrimination"].Draws j)
    let difficulties = Array.init words.Length (fun j -> fit["difficulty"].Draws j)
    let draws = fit.Chains * fit.Draws
    let scores = Array.zeroCreate<float>(draws * childCount)
    let score d =
        let terms = logProbabilities (slopes |> Array.map (Array.item d)) (difficulties |> Array.map (Array.item d))
        terms.CopyTo(scores, d * childCount)
    Parallel.For(0, draws, score) |> ignore
    let shape = [| nativeint fit.Chains; nativeint fit.Draws; nativeint childCount |]
    PointwiseLogLikelihood.FromValues(
        fit,
        "says",
        LikelihoodKind.Probability,
        ReadOnlyTensorSpan<float>(ReadOnlySpan<float> scores, ReadOnlySpan<nativeint> shape),
        ReadOnlySpan<float>(says |> Array.map float),
        trials = ReadOnlySpan<int>(Array.replicate says.Length 1),
        groups = ReadOnlySpan<int> child
    )

// The row of each child and word, or -1 if the child was not asked for the word.
let rowOf = Array.create (childCount * words.Length) -1
for r in 0 .. says.Length - 1 do
    rowOf[child[r] * words.Length + word[r]] <- r

// Count the children who gave each pair of answers. Adding a half to each count keeps the logarithm finite.
let logOddsRatio first second =
    DataStatistic(fun values ->
        let mutable both = 0.5
        let mutable onlyFirst = 0.5
        let mutable onlySecond = 0.5
        let mutable neither = 0.5
        for i in 0 .. childCount - 1 do
            let a = rowOf[i * words.Length + first]
            let b = rowOf[i * words.Length + second]
            if a >= 0 && b >= 0 then
                match values[a] = 1., values[b] = 1. with
                | true, true -> both <- both + 1.
                | true, false -> onlyFirst <- onlyFirst + 1.
                | false, true -> onlySecond <- onlySecond + 1.
                | false, false -> neither <- neither + 1.
        log (both * neither / (onlyFirst * onlySecond)))

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Answers: {says.Length}"
    page.WriteLineFormat $"Every check passed: {fit.CheckSampling().Passed}"

    let writeEstimates (name: string) (truth: float array) =
        page.WriteTable(
            words |> Array.mapi (fun j label -> {| Label = label; Truth = truth[j]; Summary = fit[name].Summary j |}),
            ContentColumn("Word", _.Label),
            ContentColumn("True value", _.Truth, Format = "F2"),
            ContentColumn("Mean", _.Summary.Mean, Format = "F2"),
            ContentColumn("SD", _.Summary.StandardDeviation, Format = "F2")
        )
    page.WriteHeading(1, "How well does each word separate children?")
    writeEstimates "discrimination" trueSlope
    page.WriteHeading(1, "How hard is each word?")
    writeEstimates "difficulty" trueDifficulty
    page.WriteHeading(1, "How able are the first five children?")
    page.WriteTable(
        [
            for i in 0..4 do
                let own = rows |> Array.filter (fun struct (c, _, _) -> c = i)
                {|
                    Child = i + 1
                    Asked = own.Length
                    Yes = own |> Array.sumBy (fun struct (_, _, yes) -> yes)
                    Truth = trueAbility[i]
                    Summary = fit["ability"].Summary i
                |}
        ],
        ContentColumn("Child", _.Child),
        ContentColumn("Asked", _.Asked),
        ContentColumn("Yes", _.Yes),
        ContentColumn("True value", _.Truth, Format = "F2"),
        ContentColumn("Mean", _.Summary.Mean, Format = "F2"),
        ContentColumn("SD", _.Summary.StandardDeviation, Format = "F2")
    )

    // How well does the model predict all the answers of a child it has not seen? The first score still uses the ability
    // that was fitted to those answers. The second averages over the abilities that a new child could have.
    page.WriteHeading(1, "How well does the model predict a new child?")
    page.WriteTable(
        [
            {|
                Method = "Fitted ability"
                Score = model.LogLikelihood(fit, "says").ByGroup(ReadOnlySpan<int> child).Loo()
            |}
            {| Method = "Average over ability"; Score = averageOverAbility().Loo() |}
        ],
        ContentColumn("Method", _.Method),
        ContentColumn("Log score", _.Score.Elpd, Format = "F1"),
        ContentColumn("Std. error", _.Score.StandardError, Format = "F1"),
        ContentColumn("Children", _.Score.Pointwise.Count),
        ContentColumn("Warnings", _.Score.WarningCount)
    )
    page.WriteLineFormat $"Log score of the true values: {Array.sum (logProbabilities trueSlope trueDifficulty):F1}"

    // Two words can be more alike than ability explains. Compare the log odds ratio of each pair with the values that the
    // model simulates.
    let check = model.CheckPredictions(fit, "says", seed = 1447UL)
    let pairs =
        [|
            for first in 0 .. words.Length - 1 do
                for second in first + 1 .. words.Length - 1 do
                    let result = check.Statistic(logOddsRatio first second)
                    {|
                        Pair = $"{words[first]}, {words[second]}"
                        Observed = result.Observed
                        Simulated = result.Replicated.Quantile 0.5
                        Share = result.AtLeastObserved
                    |}
        |]
        |> Array.sortBy (fun pair -> struct (pair.Share, -pair.Observed))
    let few = pairs |> Array.filter (fun pair -> pair.Share < 0.01) |> Array.length
    page.WriteHeading(1, "Which pairs are too alike?")
    page.WriteLineFormat $"Pairs: {pairs.Length}"
    page.WriteLineFormat $"Pairs with a share below 0.01: {few}"
    page.WriteTable(
        Array.truncate 4 pairs,
        ContentColumn("Pair", _.Pair),
        ContentColumn("Log odds ratio", _.Observed, Format = "F2"),
        ContentColumn("Simulated median", _.Simulated, Format = "F2"),
        ContentColumn("Share at least as large", _.Share, Format = "F4")
    )
