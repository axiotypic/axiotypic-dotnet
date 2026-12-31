#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// How many pupils do we need to find out whether a new lesson raises test scores, if the analysis is Bayesian?
//
// Make up many studies, analyze each one as we will analyze the real one, and count how many reach a goal.

open System
open System.Threading
open Axiotypic.Content
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Distributions

// What we keep from the analysis of one study.
type Answer = { ProbabilityOfGain: float; Width: float }

// Met looks at the answer of a study. A goal can also need a true gain, which the analysis does not know.
type Goal =
    {
        Name: string
        Met: Answer -> bool
        NeedsGain: bool
    }

    member goal.Allows gain = not goal.NeedsGain || gain > 0.

let sureEnough = 0.975 // Claim a gain if its probability is above this.
let narrow = 7. // An interval no wider than this, in points, would tell us enough about the gain.
let sizes = [| 50; 70 |] // Pupils in each group.

// 200 studies give a first idea in less than a minute. Pass a larger number to plan a real study.
let studies = fsi.CommandLineArgs |> Array.tryItem 1 |> Option.map int |> Option.defaultValue 200

// The analysis that we plan to use. Its priors state what a reader should accept, not what we hope for.
let analysis (usual: float array) (lesson: float array) =
    bayes {
        let! gain = parameter "gain" (normal 0. 5.)
        let! noise = parameter "noise" (halfNormal 20.)

        // The center is halfway between the two groups. The sampler moves more easily than with the mean of one group.
        let! center = parameter "center" (normal 50. 20.)
        do! observeValues "usual" (normal (center - gain / 2.) noise) usual
        do! observeValues "lesson" (normal (center + gain / 2.) noise) lesson
    }
    |> build

let claims answer = answer.ProbabilityOfGain > sureEnough

// A study without an answer could have met the goal, unless its true gain rules that out. If any could have, give the
// lowest and the highest share that are possible instead of one number.
let describe (report: StudySimulationReport<Answer>) (goal: Goal) =
    let share = report.GetRate(fun answer gain -> goal.Allows gain && goal.Met answer)
    let ruledOut =
        report.Outcomes
        |> Seq.filter (fun outcome ->
            outcome.Status <> StudyStatus.Completed && outcome.Truth.HasValue && not (goal.Allows outcome.Truth.Value))
        |> Seq.length
    let most = share.Met + share.Missing - ruledOut
    let struct (_, upper) = ProportionInterval.Wilson(most, share.Studies)
    let lowest = $"{100. * share.LowestRate:F1}"
    let percent = if most = share.Met then lowest else $"{lowest}-{100. * float most / float share.Studies:F1}"
    $"{percent}%% ({100. * share.Lower:F1} to {100. * upper:F1})"

let goals =
    [|
        { Name = "Claim a gain"; Met = claims; NeedsGain = false }
        { Name = "Claim a gain that is there"; Met = claims; NeedsGain = true }
        { Name = "Narrow interval"; Met = (fun answer -> answer.Width <= narrow); NeedsGain = false }
        {
            Name = "Claim and narrow interval"
            Met = fun answer -> claims answer && answer.Width <= narrow
            NeedsGain = false
        }
    |]

let plan (page: ConsoleContentWriter) (heading: string) (drawTruth: IRandomSource -> struct (float * float * float)) =
    let generate (size: int) (random: IRandomSource) =
        let struct (center, gain, noise) = drawTruth random
        let usual = NormalDistribution(center - gain / 2., noise)
        let lesson = NormalDistribution(center + gain / 2., noise)
        let usualScores = usual.Sample(size, random)
        SimulatedStudy(struct (usualScores, lesson.Sample(size, random)), gain)

    let analyze (struct (usual, lesson)) (study: StudyReplicate) (cancellationToken: CancellationToken) =
        // The simulation already runs several studies at once, so give each fit one worker.
        let options = NutsOptions(study.AnalysisSeed, Warmup = 500, Draws = 1000, MaxDegreeOfParallelism = 1)
        let fit = (analysis usual lesson).Sample(options, cancellationToken = cancellationToken)

        // A study without a sound fit has no answer. It counts as missing.
        if not (fit.CheckSampling().Passed) then invalidOp "The fit did not pass its checks."

        let gain = fit["gain"]
        {
            ProbabilityOfGain = gain.Probability(fun points -> points > 0.)
            Width = gain.Quantile 0.975 - gain.Quantile 0.025
        }

    let reports = StudySimulation.Run(sizes, studies, 1702UL, generate, analyze)
    page.WriteHeading(1, heading)
    page.WriteTable(
        goals,
        [|
            ContentColumn("Goal", _.Name)
            for report in reports do
                ContentColumn($"{report.Size} in each group", (fun goal -> describe report goal))
        |]
    )
    page.WriteLineFormat $"Studies without an answer: {reports |> Seq.sumBy _.Failed} of {sizes.Length * studies}"

do
    use page = new ConsoleContentWriter(Console.Out)

    // An earlier study had 12 pupils in each group. The data are made up.
    let usualBefore = [| 46.; 58.; 39.; 51.; 62.; 44.; 55.; 48.; 35.; 53.; 60.; 47. |]
    let lessonBefore = [| 57.; 49.; 66.; 52.; 71.; 45.; 60.; 55.; 40.; 63.; 58.; 54. |]
    let earlier = (analysis usualBefore lessonBefore).Sample(NutsOptions(1701UL, Draws = 2000))
    page.WriteHeading(1, "What the earlier study says")
    let check = earlier.CheckSampling()
    page.Write check
    if check.Passed then
        page.WriteTable(
            [ "center"; "gain"; "noise" ] |> List.map (fun name -> name, earlier[name].Summary()),
            ContentColumn("Quantity", (fun (name, _) -> name)),
            ContentColumn("Mean", (fun (_, summary) -> summary.Mean), Format = "F1"),
            ContentColumn("SD", (fun (_, summary) -> summary.StandardDeviation), Format = "F1")
        )

    // Plan with four ideas of what is true. The analysis sees none of them.
    page.WriteHeading(1, "The goals")
    page.WriteLineFormat $"Claim a gain: its probability is above {sureEnough}."
    page.WriteLineFormat $"Narrow interval: the 95%% interval is no wider than {narrow} points."
    page.WriteLineFormat $"Each share below comes from {studies} simulated studies, with a 95%% interval in brackets."
    plan page "If there is no gain" (fun _ -> 50., 0., 10.)
    plan page "If the gain is 5 points" (fun _ -> 50., 5., 10.)

    // We expect 5 points but are unsure.
    let belief = NormalDistribution(mean = 5., standardDeviation = 3.)
    plan page "If the gain is uncertain" (fun random -> 50., belief.Sample random, 10.)

    let guide = "If the earlier study is the guide"
    if check.Passed then
        // Take all three values from the same draw, because the fit may link them.
        let centers, gains, noises = earlier["center"].Draws(), earlier["gain"].Draws(), earlier["noise"].Draws()
        plan page guide (fun random ->
            let draw = random.NextInt32 gains.Length
            centers[draw], gains[draw], noises[draw])
    else
        page.WriteHeading(1, guide)
        page.WriteLine "There is no plan, because the fit of the earlier study did not pass its checks."
