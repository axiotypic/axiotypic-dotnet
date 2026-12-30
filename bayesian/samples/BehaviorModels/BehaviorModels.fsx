#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// Models of memory, choice and learning. README.md describes each model and explains the output.
open System
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Numerics.Optimization
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Distributions
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Bayesian.Functions

let report (page: ContentWriter) (heading: string) (shown: string array) (fit: Posterior) =
    let table = if shown.Length = 0 then fit else fit.Keep shown
    page.WriteHeading(1, RichText.FromString heading)
    page.WriteLineFormat $"Divergences: {fit.Divergences}"
    page.Write(table.Summary())
    page.Write(fit.CheckSampling())

let chance logOdds = 1. / (1. + exp -logOdds)

// Fit the curve to the average shares, first with the start itself and then with its log odds.
let leastSquares (page: ContentWriter) (tests: float array) (shares: float array array) =
    let random = Philox 1434UL
    let average (people: float array array) =
        tests |> Array.mapi (fun t _ -> people |> Array.averageBy (fun person -> person[t]))

    // LevenbergMarquardt has no bounds. Both versions fit the logarithms of b and the rate, so those stay positive.
    // If the solver stops before it converges, its last point is not a fit, so return None.
    let start (first: float) toStart (observed: float array) =
        let curve =
            ResidualFunction(fun point residuals ->
                for t in 0 .. tests.Length - 1 do
                    let power = exp (-exp point[2] * log (exp point[1] * tests[t] + 1.))
                    residuals[t] <- toStart point[0] * power - observed[t])
        let fit = LevenbergMarquardt.Minimize(curve, ReadOnlySpan [| first; 0.; -1. |], tests.Length)
        if fit.Converged then Some(toStart fit.Point.Span[0]) else None

    let all = average shares
    let resampled =
        Array.init 200 (fun _ -> average (Array.init shares.Length (fun _ -> shares[random.NextInt32 shares.Length])))
    page.WriteHeading(1, "The start of the same curve by least squares")
    page.WriteTable(
        [ "Start itself", start 0.9 id; "Log odds of the start", start 2. chance ]
        |> List.map (fun (fitted, find) ->
            let starts = Array.choose find resampled
            let failed = resampled.Length - starts.Length
            {| Fitted = fitted; Data = Option.toNullable (find all); Failed = failed; Starts = starts |}),
        ContentColumn("Fitted", _.Fitted),
        ContentColumn("All people", _.Data, Format = "F3"),
        ContentColumn("Refits", fun _ -> Array.length resampled),
        ContentColumn("Failed", _.Failed),
        ContentColumn("Above 1", fun row -> Array.length (Array.filter (fun start -> start > 1.) row.Starts)),
        ContentColumn("Largest", (fun row -> Array.max row.Starts), Format = "F2")
    )

// How fast does each person forget a list of 20 words?
let forgetting (page: ContentWriter) =
    let words, stayed = 20, 16
    let tests = [| 1.; 2.; 4.; 7.; 14.; 28. |]

    // Simulate one row per person and test. The last eight people leave after two tests, so they have fewer rows.
    let random = Philox 1432UL
    let trueRate = Array.init 24 (fun _ -> 0.5 * exp (0.5 * NormalDistribution.Standard.Sample random))
    let trueShare i time = 0.95 * Math.Pow(0.8 * time + 1., -trueRate[i])
    let rows =
        [|
            for i in 0 .. trueRate.Length - 1 do
                for test in (if i < stayed then tests else tests[..1]) do
                    let hits =
                        Array.init words (fun _ -> random.NextDouble()) |> Array.filter (fun u -> u < trueShare i test)
                    {| Person = $"P{i + 1:``00``}"; Day = test; Recalled = hits.Length |}
        |]
    let person = rows |> Array.map _.Person
    let day = rows |> Array.map _.Day
    let recalled = rows |> Array.map _.Recalled

    // A column of text has no list of its groups, so supply one. Without it, Create throws an exception.
    let people = GroupIndex.Create(Series.Create(person, name = "person"), levels = Array.distinct person)
    let fit =
        bayes {
            let! start = parameter "start" (Beta(4., 1.))
            let! b = parameter "b" (LogNormal(0., 1.))
            let! center = parameter "center" (Normal(-1., 1.))
            let! spread = parameter "spread" (HalfNormal 1.)
            let! z = parameterBy "z" people (Normal(0., 1.))
            let rate = Exp(center + spread * z)

            // The power (b t + 1)^-rate, with the rate of the person in each row.
            let share = start * Exp(-rate[people] * Log(b * day + 1.))
            do! observeSuccesses "recalled" (Binomial share) (Response.Binomial(recalled, words))

            // What share would each person recall on day 28? Compare with someone who has the typical rate.
            let! typical = deterministic "typical" (Exp center)
            let last = Log(b * Array.last tests + 1.)
            let! _ = deterministic "own" (start * Exp(-rate * last))
            let! _ = deterministic "anyone" (start * Exp(-typical * last))
            return ()
        }
        |> build
        |> _.Sample(NutsOptions(1433UL, Draws = 2000))
    fit |> report page "Forgetting, with one rate per person" [| "start"; "b"; "typical"; "spread" |]
    let own = fit["own"].Summaries()
    let anyone = fit["anyone"].Summary().Mean
    for taken, members in [ tests.Length, [| 0 .. stayed - 1 |]; 2, [| stayed .. trueRate.Length - 1 |] ] do
        let error estimate = members |> Array.averageBy (fun i -> abs (estimate i - trueShare i (Array.last tests)))
        let ownError = error (fun i -> own[i].Mean)
        let typicalError = error (fun _ -> anyone)
        page.WriteLineFormat
            $"Mean error on day 28 after {taken} tests: {ownError:F3} with their own rates, {typicalError:F3} with the typical rate"

    // Least squares often uses averages over people. Take those who came to every test.
    recalled
    |> Array.take (stayed * tests.Length)
    |> Array.map (fun count -> float count / float words)
    |> Array.chunkBySize tests.Length
    |> leastSquares page tests

// Both models of the same answers use this. Someone said "yes" in 60 of 100 trials with a signal, and in 11 of 100
// trials without one.
let answers (hit: Expr) (falseAlarm: Expr) =
    bayes {
        do! observeSuccesses "hits" (Binomial hit) (Response.Binomial([| 60 |], 100))
        do! observeSuccesses "falseAlarms" (Binomial falseAlarm) (Response.Binomial([| 11 |], 100))
        let! _ = deterministic "hit rate" hit
        let! _ = deterministic "false alarm rate" falseAlarm
        return ()
    }

// EstimateEvidence needs a label for each row. Both models get the same labels, because they have the same data.
let identified (model: Model) =
    model.IdentifyObservations(ObservationTarget("hits", ReadOnlySpan [| "trials with a signal" |], "count", "none"))
    model.IdentifyObservations(
        ObservationTarget("falseAlarms", ReadOnlySpan [| "trials without one" |], "count", "none")
    )
    model

// A larger d separates the two kinds of trial better. A larger b means fewer answers of "yes" to both.
let signalDetection (sd: float) =
    bayes {
        let! d = parameter "d" (Normal(1., sd))
        let! b = parameter "b" (Normal(0., 1.))
        do! answers (Phi(d / 2. - b)) (Phi(-d / 2. - b))
    }
    |> build
    |> identified

// The person notices a signal with chance t. Otherwise they guess, and say "yes" with chance g.
let threshold () =
    bayes {
        let! t = parameter "t" (Uniform(0., 1.))
        let! g = parameter "g" (Uniform(0., 1.))
        do! answers (t + (1. - t) * g) g
    }
    |> build
    |> identified

let detection (page: ContentWriter) =
    signalDetection(1.).Sample(NutsOptions 1435UL) |> report page "Signal detection" [||]
    threshold().Sample(NutsOptions 1436UL) |> report page "Threshold" [||]

    let evidence seed (model: Model) = model.Compile().EstimateEvidence(1 <<< 20, seed, "identity")
    let other = threshold () |> evidence 1437UL
    page.WriteHeading(1, "Signal detection against the threshold model")

    // ProbabilityAgainst throws if the labels differ, and returns null if either estimate failed a check.
    page.WriteTable(
        [ 1., 1438UL; 2., 1439UL ]
        |> List.map (fun (sd, seed) ->
            let evidence = signalDetection sd |> evidence seed
            let factor = exp (evidence.LogEvidence - other.LogEvidence)
            let error = factor * Double.Hypot(evidence.LogEvidenceStandardError, other.LogEvidenceStandardError)
            {| Sd = sd; Evidence = evidence; Factor = factor; Error = error |}),
        ContentColumn("Prior SD of d", _.Sd, Format = "F0"),
        ContentColumn("Log evidence", _.Evidence.LogEvidence, Format = "F4"),
        ContentColumn("Threshold", (fun _ -> other.LogEvidence), Format = "F4"),
        ContentColumn("Bayes factor", _.Factor, Format = "F3"),
        ContentColumn("Error", _.Error, Format = "F3"),
        ContentColumn("Probability", (fun row -> row.Evidence.ProbabilityAgainst(other, 0.5)), Format = "F3")
    )

// What one group of people did in a task with two options. Each array has one row per trial and one element per person.
// TookFirst is 1 for a choice of the first option. Reward is 1 for a choice that paid.
type Choices = { TookFirst: float array array; Reward: float array array }

// Every person starts with a value of 0.5 for both options. Only the option that they take changes its value.
let learn (data: Choices) (rate: Expr) (sensitivity: Expr) =
    let half = Expr.Constant(Array.create data.Reward[0].Length 0.5)
    let value = [| half; half |]
    let logOdds = Array.create data.Reward.Length half
    for t in 0 .. logOdds.Length - 1 do
        // The choice comes before the reward, so it depends on the values from the earlier trials.
        logOdds[t] <- sensitivity * (value[0] - value[1])
        let took = [| data.TookFirst[t]; data.TookFirst[t] |> Array.map (fun first -> 1. - first) |]
        for k in 0..1 do
            value[k] <- value[k] + took[k] * rate * (data.Reward[t] - value[k])
    Concat logOdds

let learningModel (data: Choices) =
    bayes {
        let! center = parameter "center" (Normal(-1., 1.))
        let! spread = parameter "spread" (HalfNormal 1.)
        let! sensitivity = parameter "sensitivity" (LogNormal(1., 0.5))
        let! z = parameterOn "z" (Dimension("person", data.Reward[0].Length)) (Normal(0., 1.))
        let! rate = deterministic "rate" (Logistic(center + spread * z))
        let! _ = deterministic "typical" (Logistic center)
        let tookFirst = data.TookFirst |> Array.concat |> Array.map int
        do!
            observeSuccesses
                "tookFirst"
                (Binomial(Logistic(learn data rate sensitivity)))
                (Response.Bernoulli tookFirst)
    }
    |> build

// Play the task. The first option pays with this chance on each trial, and the second with the rest.
let play (rate: float array) sensitivity (firstPays: float array) (random: IRandomSource) =
    let value = [| Array.create rate.Length 0.5; Array.create rate.Length 0.5 |]
    let trials =
        firstPays
        |> Array.map (fun pays ->
            rate
            |> Array.mapi (fun i rate ->
                let first = random.NextDouble() < chance (sensitivity * (value[0][i] - value[1][i]))
                let reward = if random.NextDouble() < (if first then pays else 1. - pays) then 1. else 0.
                let k = if first then 0 else 1
                value[k][i] <- value[k][i] + rate * (reward - value[k][i])
                (if first then 1. else 0.), reward))
    { TookFirst = trials |> Array.map (Array.map fst); Reward = trials |> Array.map (Array.map snd) }

// How fast does each person learn which of two options pays more often? The better option changes every 20 trials.
let learning (page: ContentWriter) =
    let random = Philox 1440UL
    let center = log (0.3 / (1. - 0.3))
    let trueRate = Array.init 20 (fun _ -> chance (center + 0.8 * NormalDistribution.Standard.Sample random))
    let firstPays = Array.init 60 (fun t -> if t / 20 % 2 = 0 then 0.8 else 0.2)
    let model = play trueRate 4. firstPays random |> learningModel
    let fit = model.Sample(NutsOptions 1441UL)
    fit |> report page "Learning from rewards" [| "typical"; "spread"; "sensitivity" |]

    let rates = Seq.zip (fit["rate"].Summaries()) trueRate |> Seq.toArray
    let held = rates |> Array.filter (fun (rate, truth) -> rate.Lower <= truth && truth <= rate.Upper)
    let error = rates |> Array.averageBy (fun (rate, truth) -> abs (rate.Mean - truth))
    page.WriteLineFormat $"Mean error of the learning rates: {error:F3}"
    page.WriteLineFormat $"90%% intervals that contain the true rate: {held.Length} of {rates.Length}"

    // The model calculates the log likelihoods. fit.LogLikelihood returns only those that you have added to the fit.
    let scores = model.LogLikelihood(fit, "tookFirst").Loo().Pointwise

    // Loo leaves out one choice at a time, but that choice still changes the values behind the person's later choices.
    // Only the last trial has none after it, so score that one.
    let last = scores |> Seq.skip (scores.Count - trueRate.Length) |> Seq.toArray
    let unreliable = last |> Array.filter _.HasWarning |> Array.length
    let average = exp (last |> Array.averageBy _.Elpd)
    page.WriteLineFormat $"Last choices with an unreliable score: {unreliable} of {last.Length}"
    page.WriteLineFormat $"Average chance that the model gave to a last choice it had not seen: {average:F3}"

do
    use page = new ConsoleContentWriter(Console.Out)
    forgetting page
    detection page
    learning page
