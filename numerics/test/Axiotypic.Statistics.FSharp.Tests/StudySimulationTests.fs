// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.StudySimulationTests

open System
open System.IO
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics
open Axiotypic.Statistics.Distributions
open Xunit

let private generate size (random: IRandomSource) =
    let stayed = random.NextBinomial(size, 0.9)
    let usual = NormalDistribution(50., 10.).Sample(size, random)
    let lesson = NormalDistribution(55., 15.).Sample(stayed, random)
    SimulatedStudy(struct (usual, lesson), 5.)

[<Fact>]
let ``simulated studies give the power of a plan with unequal groups`` () =
    let reports =
        StudySimulation.Run(
            [| 80; 100; 120 |],
            10_000,
            42UL,
            generate,
            fun (struct (usual, lesson)) _ _ -> TTest.TwoSample(ReadOnlySpan<float> lesson, ReadOnlySpan<float> usual)
        )

    // The guide shows these rates. The allowance is four standard errors, because a runtime can round a draw differently.
    for report, expected in Seq.zip reports [ 0.665; 0.761; 0.824 ] do
        let power = report.GetRate(fun result -> result.PValue <= 0.05)
        Assert.Equal(expected, power.Rate, 0.02)
        Assert.InRange(power.Rate, power.Lower, power.Upper)

[<Fact>]
let ``a goal can read the truth, and a failed study leaves bounds`` () =
    let report =
        StudySimulation.Run(
            [| 10 |],
            100,
            1UL,
            (fun _ _ -> SimulatedStudy((), 2.)),
            fun () study _ ->
                if study.Index = 3 then failwith "The fit did not converge."

                float study.Index
        )
        |> Seq.exactlyOne

    let rate = report.GetRate(fun result truth -> result < 20. * truth)
    Assert.Equal((39, 1), (rate.Met, rate.Missing))
    Assert.True(Double.IsNaN rate.Rate)
    Assert.Equal(0.39, rate.LowestRate, 1e-12)
    Assert.Equal(0.40, rate.HighestRate, 1e-12)
    Assert.Contains("Study 3 failed first with Exception.", report.ToString())

// The guide shows this call.
[<Fact>]
let ``a study without a gain cannot be missing from the claims that are right`` () =
    // The studies with an odd number have no gain. Studies 2 and 3 fail.
    let gains = [| 5.; -5.; 5.; -5.; 5.; -5. |]
    let mutable next = -1

    let generate _ _ =
        next <- next + 1
        SimulatedStudy((), gains[next])

    let report =
        StudySimulation.Run(
            [| 10 |],
            gains.Length,
            1UL,
            generate,
            (fun () study _ -> if study.Index = 2 || study.Index = 3 then failwith "No fit." else study.Index),
            maxDegreeOfParallelism = 1
        )
        |> Seq.exactlyOne

    let claims index = index < 5
    let right = report.GetRate(claims, truth = fun gain -> gain > 0.)
    Assert.Equal((2, 1, 6), (right.Met, right.Missing, right.Studies))
    Assert.Equal(right, report.GetRate(claims, (fun gain -> gain > 0.), 0.95))
    Assert.Equal(2, report.GetRate(fun index gain -> claims index && gain > 0.).Missing)
    Assert.Equal("33.3-50.0% (9.7 to 81.2)", string right)

// The guide shows these calls.
[<Fact>]
let ``the data of a failed study can be made again`` () =
    let seen = ResizeArray()

    let report =
        StudySimulation.Run(
            [| 80 |],
            10,
            42UL,
            generate,
            (fun data study _ ->
                if study.Index = 6 then
                    seen.Add data
                    failwith "The fit did not converge."),
            maxDegreeOfParallelism = 1
        )
        |> Seq.exactlyOne

    let failed = report.Outcomes |> Seq.find (fun outcome -> outcome.Status = StudyStatus.Failed)
    let random = PhiloxStreams.Create(report.Seed, report.Streams.Operation, report.Size, failed.Study.Index)
    Assert.Equal(failed.Study.AnalysisSeed, random.NextUInt64())
    let study = generate report.Size random
    let struct (usual, lesson) = Assert.Single seen
    let struct (usualAgain, lessonAgain) = study.Data
    Assert.Equal<float>(usual, usualAgain)
    Assert.Equal<float>(lesson, lessonAgain)
    Assert.Equal(failed.Truth, Nullable study.Truth)

[<Fact>]
let ``a report compares the results with the truth`` () =
    // The estimates are 1, 2, 3, -4 and 5, and the true effect is 2. Estimates of at least 3 in size are claims.
    let estimates = [| 1.; 2.; 3.; -4.; 5. |]

    let report =
        StudySimulation.Run(
            [| 1 |],
            estimates.Length,
            0UL,
            (fun _ _ -> SimulatedStudy(estimates, 2.)),
            fun data study _ -> data[study.Index]
        )
        |> Seq.exactlyOne

    let isClaim estimate = abs estimate >= 3.
    Assert.Equal(-0.6, report.GetBias(id).Value, 1e-12)
    Assert.Equal(0.4, report.GetCoverage(fun estimate -> struct (estimate - 0.5, estimate + 1.)).Rate, 1e-12)
    Assert.Equal(1.5, report.GetMeanWidth(fun estimate -> struct (estimate - 0.5, estimate + 1.)).Value, 1e-12)
    let wrong = report.GetWrongSignRate(id, isClaim)
    Assert.Equal((1, 3), (wrong.Met, wrong.Studies))
    Assert.Equal(2., report.GetExaggeration(id, isClaim).Value, 1e-12)

// The C# tests made this file from studies with every status.
[<Fact>]
let ``a file from C# has the same studies, and F# writes the same file`` () =
    let bytes = File.ReadAllBytes "SavedFiles/mixed.v1.studies"
    let studies = StudySimulation.Load(new MemoryStream(bytes))
    Assert.Equal<string>([ "p"; "gain" ], studies.ValueNames)
    Assert.Equal("p ≤ 0.05", studies.Settings["claim"])

    let mixed = studies.Reports[0]
    Assert.Equal((3, 9UL), (mixed.Size, mixed.Seed))
    Assert.Equal((2, 2, 1, 1), (mixed.Completed, mixed.Failed, mixed.Canceled, mixed.NotStarted))
    let claim = mixed.GetRate(fun result -> result["p"] <= 0.05)
    Assert.Equal((1, 4), (claim.Met, claim.Missing))
    Assert.Equal(UInt64.MaxValue, studies.Reports[1].Seed)

    for index, outcome in Seq.indexed mixed.Outcomes do
        let random = PhiloxStreams.Create(mixed.Seed, mixed.Streams.Operation, mixed.Size, index)
        Assert.Equal(StudyReplicate(mixed.Size, index, random.NextUInt64()), outcome.Study)

    use copy = new MemoryStream()
    let values =
        [| for name in studies.ValueNames -> StudyValue(name, fun (result: SavedStudyResult) -> result[name]) |]
    StudySimulation.Save(copy, studies.Reports, values, studies.Settings)
    Assert.Equal<byte>(bytes, copy.ToArray())
