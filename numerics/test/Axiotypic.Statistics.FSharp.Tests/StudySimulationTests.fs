// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.StudySimulationTests

open System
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
