#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"
#load "ReferencePopulation.fs"

// How much do success rates differ between groups, and what is each group's rate?
//
// A small group's own rate is a noisy estimate. This model also learns how far groups vary, and uses that to pull
// each estimate toward the average: a long way for small groups, hardly at all for large ones.

open System
open System.IO
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Content
open Axiotypic.Statistics.Modeling

let trials = [| 12; 45; 8; 110; 30; 22; 64; 5 |]
let successes = [| 3; 21; 1; 62; 9; 14; 25; 4 |]

let model =
    bayes {
        // The average is on the log odds scale, where 0 means a rate of one half. The spread says how far groups vary.
        let! average = parameter "average" (Normal(0., 1.5))
        let! spread = parameter "spread" (HalfNormal 1.)

        // Each group gets a standard normal deviation. Multiplying by the shared spread gives its effect on the log
        // odds. The sampler finds this form easier than a prior on the effect itself when the spread is small.
        let! deviation = parameterOn "deviation" (Dimension("group", trials.Length)) (Normal(0., 1.))
        let! rate = deterministic "rate" (Functions.Logistic(average + spread * deviation))
        let counts = Response.Binomial(ReadOnlySpan<int> successes, ReadOnlySpan<int> trials)
        do! observeSuccesses "successes" (Binomial rate) counts
    }
    |> build

// Use the same calculation before and after fitting. No new observations change the weights of the draws.
let predict (draws: ParameterDraws) =
    let next = draws.BeginUpdate()
    let average = next.Fitted "average"
    let spread = next.Fitted "spread"
    next.Retain "rate" |> ignore
    next.Deterministic("zeroRate", Functions.Logistic average) |> ignore

    // One fresh deviation per joint draw. The interval includes the variation between groups.
    let deviation = next.Parameter("newDeviation", Normal(0., 1.))
    next.Deterministic("newRate", Functions.Logistic(average + spread * deviation)) |> ignore

    // Integrate within each draw. On this evenly spaced grid the weights are proportional to the normal
    // density. The interval for the resulting mean reflects uncertainty about the population alone.
    let grid = [| for i in -80 .. 80 -> float i / 10. |]
    let z = Expr.Constant(ReadOnlySpan<float> grid)
    let density = Functions.Exp(-0.5 * z * z)
    let weights = density / Functions.Sum density
    let p = Functions.Logistic(average + spread * z)
    next.Deterministic("populationRate", Functions.Sum(weights * p)) |> ignore

    // All ten trials share one group. Compute p^10 + (1-p)^10 before averaging over groups.
    let all = Functions.Exp(10. * Functions.Log p)
    let none = Functions.Exp(10. * Functions.Log(1. - p))
    next.Deterministic("allOrNone", Functions.Sum(weights * (all + none))) |> ignore
    next.Update()

let rows (draws: DrawSet) = List.ofSeq (draws.Summary())

// SamplePrior ignores the observed counts.
let prior = model.SamplePrior(20_000, seed = 2UL)

// A higher target acceptance makes the sampler take smaller steps, which can prevent divergences.
let fit = model.Sample(NutsOptions(1UL, Chains = 4, Warmup = 1000, Draws = 1000, TargetAcceptance = 0.95))

// Compare rate[0], which uses the first group's fitted deviation, with three rates based on average and spread.
let prediction = predict fit
let rates =
    [ prediction["zeroRate"].Summary(); prediction["newRate"].Summary(); prediction["populationRate"].Summary() ]

// Now choose a population of trials and average the rate over it within each draw. The study has the 296 trials above.
// The plan has 200, half of them in new groups. Index 8 stands for every group that the model did not fit.
let study = Array.indexed trials
let plan = [| 2, 60; 4, 40; 8, 100 |]
let planned = Array.sumBy snd plan

let averageRates (draws: UpdatedPosterior) =
    let next = draws.BeginUpdate()
    let fitted = next.Fitted "rate"
    next.Deterministic("studyRate", ReferencePopulation.ratePerTrial fitted None study) |> ignore

    // Average over possible new groups within each draw.
    let planRate = ReferencePopulation.ratePerTrial fitted (Some(next.Fitted "populationRate")) plan
    next.Deterministic("planRate", planRate) |> ignore
    next.Deterministic("planCount", float planned * planRate) |> ignore

    // Keep the same counts, but let all 100 trials in group 8 share one fresh effect per draw.
    let shared = ReferencePopulation.ratePerTrial fitted (Some(next.Fitted "newRate")) plan
    next.Deterministic("oneGroupRate", shared) |> ignore
    next.Deterministic("oneGroupCount", float planned * shared) |> ignore
    next.Update()

let populations = averageRates prediction

let unfitted = plan |> Array.filter (fun (group, _) -> group >= trials.Length) |> Array.sumBy snd

// Cell counts weight the groups within a draw. Draw weights then average the results across draws.
let example = (ReferencePopulation.twoDraws [| 0, 1; 1, 3 |]).["average"]
let draws = example.Draws()

// Summary takes the weighted mean across draws after predict has averaged over groups within each draw.
let before = (predict prior).["allOrNone"].Summary().Mean
let after = prediction["allOrNone"].Summaries(SummaryOptions(interval = SummaryInterval.Shortest))

// Read back the saved draws without fitting again. Close and remove the example file even if loading fails.
let loaded =
    let path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())
    use file =
        new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose)
    fit.Save file
    file.Position <- 0L
    ParameterDraws.Load<Posterior> file

let replay = predict loaded
let same = rows loaded = rows fit && rows replay = rows prediction && rows (averageRates replay) = rows populations

do
    use page = new ConsoleContentWriter(Console.Out)
    // RankNormalizedRHat can detect differences in spread even when the chains have the same mean.
    // RHat is the classic split statistic on the original scale.
    page.WriteTable(
        rows fit @ rates @ rows populations,
        ContentColumn("Variable", _.Name),
        ContentColumn("Mean", _.Mean, Format = "F4"),
        ContentColumn("SD", _.StandardDeviation, Format = "F4"),
        ContentColumn("5%", _.Lower, Format = "F4"),
        ContentColumn("95%", _.Upper, Format = "F4"),
        ContentColumn("R-hat", _.RankNormalizedRHat, Format = "F3"),
        ContentColumn("Bulk ESS", _.BulkEffectiveSampleSize, Format = "F0"),
        ContentColumn("Tail ESS", _.TailEffectiveSampleSize, Format = "F0"),
        ContentColumn("Mean ESS", _.EffectiveSampleSize, Format = "F0")
    )
    page.WriteLineFormat $"{fit.Chains} chains of {fit.Draws} draws, {fit.Divergences} divergences"
    page.WriteLineFormat $"{unfitted} of the {planned} planned trials are in groups that the model did not fit"
    page.WriteLineFormat $"Cell counts 1 and 3 give {draws[0]:F4} in the first draw and {draws[1]:F4} in the second."
    page.WriteLineFormat
        $"Equal draw weights give {Array.average draws:F4}. Weights of 3 and 1 give {example.Summary().Mean:F4}."
    page.WriteLine "Probability of zero or ten successes in ten trials in one new group"
    page.WriteTable(
        [ "Prior", before; "Posterior", after[0].Mean ],
        ContentColumn("Stage", fun (stage, _) -> stage),
        ContentColumn("Probability", (fun (_, probability) -> probability), Format = "F4")
    )
    page.WriteLine "Uncertainty about this probability after fitting"
    page.Write after
    page.WriteLineFormat $"Same answers from the saved file: {same}"
