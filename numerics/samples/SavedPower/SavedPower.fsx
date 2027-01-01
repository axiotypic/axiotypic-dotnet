#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// Simulate a study of a new lesson many times, save the results, and ask a new question of the file later.

open System
open System.IO
open Axiotypic.Content
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics
open Axiotypic.Statistics.Distributions

let simulate seed =
    let usual = NormalDistribution(50., 10.)
    let lesson = NormalDistribution(55., 15.)

    let generate (size: int) (random: IRandomSource) =
        let usualScores = usual.Sample(size, random)
        SimulatedStudy(struct (usualScores, lesson.Sample(random.NextBinomial(size, 0.9), random)), 5.)

    let analyze (struct (usual: float array, lesson: float array)) _ _ =
        if lesson.Length < 33 then invalidOp "Too few pupils stayed in the new lesson."

        TTest.TwoSample(ReadOnlySpan<float> lesson, ReadOnlySpan<float> usual)

    StudySimulation.Run([| 40; 80 |], 1000, seed, generate, analyze)

let lower (result: TTestResult) =
    let struct (lower, _) = result.GetConfidenceInterval()
    lower

let upper (result: TTestResult) =
    let struct (_, upper) = result.GetConfidenceInterval()
    upper

let save path =
    // The second run adds studies to the first. It needs another seed, or it would make the same studies again.
    let reports = [| yield! simulate 11UL; yield! simulate 12UL |]

    let values =
        [|
            StudyValue("p", fun (result: TTestResult) -> result.PValue)
            StudyValue("lower", lower)
            StudyValue("upper", upper)
        |]

    let settings =
        readOnlyDict
            [
                "true gain", "5 points"
                "leavers", "1 pupil in 10 leaves the new lesson"
                "analysis", "Welch's t-test, if at least 33 pupils stay"
                "claim", "p <= 0.05"
            ]

    use file = File.Create path
    StudySimulation.Save(file, reports, values, settings)

// This needs only the file.
let show path =
    use saved = File.OpenRead path
    let studies = StudySimulation.Load saved
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteTable(studies.Settings, ContentColumn("Setting", _.Key), ContentColumn("Value", _.Value))

    // Nobody asked about a narrow interval before the file was saved.
    page.WriteTable(
        studies.Reports,
        ContentColumn("In each group", _.Size),
        ContentColumn("Seed", _.Seed),
        ContentColumn("No result", _.Failed),
        ContentColumn("Claim", _.GetRate(fun result -> result["p"] <= 0.05)),
        ContentColumn("Narrow", _.GetRate(fun result -> result["upper"] - result["lower"] <= 11.)),
        ContentColumn("Holds the true gain", _.GetCoverage(fun result -> struct (result["lower"], result["upper"])))
    )

// Name a file to keep it. If the file is there, the script reads it and simulates nothing.
match Array.tryItem 1 fsi.CommandLineArgs with
| Some path ->
    if not (File.Exists path) then save path

    show path
| None ->
    let path = Path.GetTempFileName()

    try
        save path
        show path
    finally
        File.Delete path
