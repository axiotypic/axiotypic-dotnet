// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.ResamplingTests

open System
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Numerics.RandomNumbers
open Xunit

let private x = [| 4.0; 9.0; 1.0; 5.0; 7.0; 2.0; 8.0; 3.0 |]
let private y = [| 2.0; 2.0; 1.0; 3.0; 6.0; 2.0; 4.0; 1.0 |]

let private difference (a: ReadOnlySpan<float>) (b: ReadOnlySpan<float>) = Stats.Mean<float> a - Stats.Mean<float> b

[<Fact>]
let ``a seed gives the same result for any number of workers`` () =
    let interval workers =
        Bootstrap.ConfidenceInterval(
            ReadOnlySpan x,
            (fun sample -> Stats.Median<float> sample),
            999,
            seed = 811UL,
            maxDegreeOfParallelism = workers
        )

    let test workers =
        PermutationTest.TwoSample(
            ReadOnlySpan x,
            ReadOnlySpan y,
            difference,
            999,
            seed = 292UL,
            maxDegreeOfParallelism = workers,
            alternative = AlternativeHypothesis.Greater
        )

    Assert.Equal(interval 1, interval -1)
    Assert.Equal(test 1, test -1)
    Assert.InRange((test 1).PValue, 0.001, 0.5)

[<Fact>]
let ``blocks take a generator or a seed`` () =
    let dates = Array.init 8 (fun i -> DateTime(2024, 1, 1).AddMonths i)
    let months = PeriodSequence.Create(ReadOnlySpan dates, ResamplingFrequency.Monthly)

    let seeded workers =
        Bootstrap.BlockConfidenceInterval(
            ReadOnlySpan x,
            (fun sample -> Stats.Mean<float> sample),
            months,
            2,
            999,
            seed = 811UL,
            maxDegreeOfParallelism = workers
        )

    // This compiles only while F# can tell the two forms apart without the type of the generator.
    let single rng =
        Bootstrap.BlockConfidenceInterval(ReadOnlySpan x, (fun sample -> Stats.Mean<float> sample), months, 2, 20, rng)

    Assert.Equal(seeded 1, seeded -1)
    Assert.Equal(Nullable 2, (seeded 1).BlockLength)
    Assert.Equal(20, (single (Philox 5)).Iterations)

[<Fact>]
let ``a helper need not state the type of its generator`` () =
    // Each of these compiles only while F# can tell the two forms apart without the type of the generator. A helper that
    // also leaves out the type of the level has to state one of them.
    let means rng = Bootstrap.Mean(ReadOnlySpan x, 20, rng)

    let interval rng = Bootstrap.ConfidenceInterval(ReadOnlySpan x, (fun sample -> Stats.Mean<float> sample), 20, rng)

    let intervalAt (level: float) rng =
        Bootstrap.ConfidenceInterval(ReadOnlySpan x, (fun sample -> Stats.Mean<float> sample), 20, rng, level = level)

    let twoSample rng = PermutationTest.TwoSample(ReadOnlySpan x, ReadOnlySpan y, difference, 20, rng)

    let oneSided rng alternative =
        PermutationTest.TwoSample(ReadOnlySpan x, ReadOnlySpan y, difference, 20, rng, alternative)

    let paired rng = PermutationTest.Paired(ReadOnlySpan x, ReadOnlySpan y, difference, 20, rng)

    let pairings rng = PermutationTest.Pairings(ReadOnlySpan x, ReadOnlySpan y, difference, 20, rng)

    Assert.Equal(20, (means (Philox 5)).Length)
    Assert.Equal(20, (interval (Philox 5)).Iterations)
    Assert.Equal(0.8, (intervalAt 0.8 (Philox 5)).Level)
    Assert.Equal(20, (twoSample (Philox 5)).Permutations)
    Assert.Equal(AlternativeHypothesis.Less, (oneSided (Philox 5) AlternativeHypothesis.Less).Alternative)
    Assert.Equal(20, (paired (Philox 5)).Permutations)
    Assert.Equal(20, (pairings (Philox 5)).Permutations)

[<Fact>]
let ``a helper can still infer the level of a seeded interval`` () =
    let interval level =
        Bootstrap.ConfidenceInterval(ReadOnlySpan x, (fun sample -> Stats.Mean<float> sample), 20, 42UL, 1, level)

    Assert.Equal(0.8, (interval 0.8).Level)

[<Fact>]
let ``progress counts draws and exact assignments separately from interval work`` () =
    let draws = ResamplingProgress()
    let assignments = ResamplingProgress()
    let token = TestContext.Current.CancellationToken
    Assert.False(draws.Read().TotalReplicates.HasValue)

    let interval =
        Bootstrap.ConfidenceInterval(
            ReadOnlySpan x,
            (fun sample -> Stats.Median<float> sample),
            iterations = 99,
            seed = 811UL,
            maxDegreeOfParallelism = 2,
            progress = draws,
            cancellationToken = token
        )

    Assert.Equal(interval.Iterations, draws.Read().CompletedReplicates)
    Assert.True(draws.Read().IntervalStarted)

    let result =
        PermutationTest.Paired(
            ReadOnlySpan x,
            ReadOnlySpan y,
            difference,
            iterations = 999,
            seed = 292UL,
            maxDegreeOfParallelism = 2,
            progress = assignments,
            cancellationToken = token
        )

    Assert.True(result.IsExact)
    Assert.Equal(256, assignments.Read().TotalReplicates.Value)
    Assert.Equal(result.Permutations, assignments.Read().CompletedReplicates)
    Assert.False(assignments.Read().IntervalStarted)
