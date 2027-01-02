// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.ResamplingTests

open System
open System.Collections.Generic
open System.Numerics.Tensors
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

[<Fact>]
let ``Pearson pairings infer the sample and generator types`` () =
    let x = [| 0.; 1.; 2.; 3.; 4.; 1e6 |]
    let y = Array.copy x
    let upper = AlternativeHypothesis.Greater
    let token = TestContext.Current.CancellationToken

    let run rng = PermutationTest.PearsonPairings(ReadOnlySpan x, ReadOnlySpan y, 720, rng, upper)

    let test =
        PermutationTest.PearsonPairings(
            ReadOnlySpan x,
            ReadOnlySpan y,
            iterations = 720,
            seed = 42UL,
            maxDegreeOfParallelism = 1,
            alternative = upper
        )

    Assert.Equal(1. / 720., test.PValue)
    Assert.Equal(test, run (Philox 42))
    let progress = ResamplingProgress()

    Assert.Equal(
        test,
        PermutationTest.PearsonPairings(ReadOnlySpan x, ReadOnlySpan y, progress, 720, 42UL, 1, upper, token)
    )

    let a = Series.Create x
    let b = Series.Create y
    Assert.Equal(test, PermutationTest.PearsonPairings(a, b, 720, Philox 42, upper))
    Assert.Equal(test, PermutationTest.PearsonPairings(a, b, 720, 42UL, 1, upper, token))
    Assert.Equal(test, PermutationTest.PearsonPairings(a, b, ResamplingProgress(), 720, 42UL, 1, upper, token))

    let u = ReadOnlyTensorSpan<float>(x)
    let v = ReadOnlyTensorSpan<float>(y)
    Assert.Equal(test, PermutationTest.PearsonPairings(u, v, 720, Philox 42, upper))
    Assert.Equal(test, PermutationTest.PearsonPairings(u, v, 720, 42UL, 1, upper, token))
    Assert.Equal(test, PermutationTest.PearsonPairings(u, v, ResamplingProgress(), 720, 42UL, 1, upper, token))

[<Fact>]
let ``Pearson pairings keep integer and decimal measurements in their original units`` () =
    let rng = Philox 42
    let upper = AlternativeHypothesis.Greater
    let x = [| 0; 1; 2 |]
    let tenths = [| 1; 3; 2 |]
    let whole = PermutationTest.PearsonPairings(ReadOnlySpan x, ReadOnlySpan tenths, 6, rng, upper)
    Assert.Equal(3. / 6., whole.PValue)

    let positions = [| 0M; 1M; 2M |]
    let readings = [| 0.1M; 0.30M; 0.2M |]
    let measured = PermutationTest.PearsonPairings(ReadOnlySpan positions, ReadOnlySpan readings, 6, rng, upper)
    Assert.Equal(whole.PValue, measured.PValue)

    let counts = [| 9007199254740992L; 9007199254740993L; 9007199254740994L |]
    let large = PermutationTest.PearsonPairings<int64>(ReadOnlySpan counts, ReadOnlySpan counts, 6, rng, upper)
    Assert.Equal(1. / 6., large.PValue)

let private correlation (a: ReadOnlySpan<int64>) (b: ReadOnlySpan<int64>) =
    Stats.PearsonCorrelation<int64, int64, float>(a, b)

let private products (a: ReadOnlySpan<int64>) (b: ReadOnlySpan<int64>) =
    let mutable sum = 0I

    for i in 0 .. a.Length - 1 do
        sum <- sum + bigint a[i] * bigint b[i]

    sum

[<Fact>]
let ``pairings count a score and show the statistic`` () =
    let x = [| 0L; 1L; 2L; 3L; 4L; 1_000_000L |]
    let upper = AlternativeHypothesis.Greater
    let token = TestContext.Current.CancellationToken

    let test =
        PermutationTest.PairingsBy(
            ReadOnlySpan x,
            ReadOnlySpan x,
            correlation,
            products,
            iterations = 720,
            seed = 42UL,
            maxDegreeOfParallelism = 2,
            alternative = upper
        )

    Assert.Equal(1. / 720., test.PValue)
    Assert.Equal(correlation (ReadOnlySpan x) (ReadOnlySpan x), test.Statistic)

    // This compiles only while F# can tell the two forms apart without the type of the generator.
    let run rng = PermutationTest.PairingsBy(ReadOnlySpan x, ReadOnlySpan x, correlation, products, 720, rng, upper)
    Assert.Equal(test, run (Philox 42))

    let series = Series.Create x
    Assert.Equal(test, PermutationTest.PairingsBy(series, series, correlation, products, 720, Philox 42, upper))
    let tensor = ReadOnlyTensorSpan<int64>(x)

    Assert.Equal(
        test,
        PermutationTest.PairingsBy(
            tensor,
            tensor,
            correlation,
            products,
            720,
            42UL,
            1,
            upper,
            progress = ResamplingProgress(),
            cancellationToken = token
        )
    )

    // An inline score states the types of its parameters.
    let first comparer =
        PermutationTest.PairingsBy(
            ReadOnlySpan x,
            ReadOnlySpan x,
            correlation,
            (fun (_: ReadOnlySpan<int64>) (b: ReadOnlySpan<int64>) -> b[0]),
            720,
            Philox 42,
            upper,
            comparer
        )

    Assert.Equal(1., (first null).PValue)
    Assert.Equal(120. / 720., (first (Comparer.Create(fun a b -> compare b a))).PValue)

    // None is null, so it marks a score that is not defined.
    let undefined =
        PermutationTest.PairingsBy(
            ReadOnlySpan x,
            ReadOnlySpan x,
            correlation,
            (fun (_: ReadOnlySpan<int64>) (b: ReadOnlySpan<int64>) -> if b[0] = 0L then Some b[1] else None),
            720,
            Philox 42
        )

    Assert.True(Double.IsNaN undefined.PValue)

let private meanDifference (a: ReadOnlySpan<decimal>) (b: ReadOnlySpan<decimal>) =
    Stats.Mean<decimal, float> a - Stats.Mean<decimal, float> b

let private sumDifference (a: ReadOnlySpan<decimal>) (b: ReadOnlySpan<decimal>) =
    let mutable difference = 0M

    for value in a do
        difference <- difference + value

    for value in b do
        difference <- difference - value

    difference

[<Fact>]
let ``groups and pairs count a decimal score and show the statistic`` () =
    // ScoredSamplesTests counts these groups and pairs by hand.
    let before = [| 10.1M; 10.4M; 10.2M |]
    let after = [| 10.3M; 10.1M; 10.3M |]
    let upper = AlternativeHypothesis.Greater
    let token = TestContext.Current.CancellationToken

    // These compile only while F# can tell the two forms apart without the type of the generator.
    let group rng =
        PermutationTest.TwoSampleBy(
            ReadOnlySpan before,
            ReadOnlySpan after,
            meanDifference,
            sumDifference,
            20,
            rng,
            upper
        )

    let pair rng =
        PermutationTest.PairedBy(ReadOnlySpan before, ReadOnlySpan after, meanDifference, sumDifference, 8, rng, upper)

    let groups = group (Philox 42)
    let pairs = pair (Philox 42)
    Assert.Equal(12. / 20., groups.PValue)
    Assert.Equal(5. / 8., pairs.PValue)
    Assert.Equal(0., groups.Statistic)
    Assert.Equal(0., pairs.Statistic)

    let seededGroups =
        PermutationTest.TwoSampleBy(
            ReadOnlySpan before,
            ReadOnlySpan after,
            meanDifference,
            sumDifference,
            iterations = 20,
            seed = 42UL,
            maxDegreeOfParallelism = 2,
            alternative = upper
        )

    let seededPairs =
        PermutationTest.PairedBy(
            ReadOnlySpan before,
            ReadOnlySpan after,
            meanDifference,
            sumDifference,
            iterations = 8,
            seed = 42UL,
            maxDegreeOfParallelism = 2,
            alternative = upper
        )

    Assert.Equal(groups, seededGroups)
    Assert.Equal(pairs, seededPairs)

    let a = Series.Create before
    let b = Series.Create after
    Assert.Equal(groups, PermutationTest.TwoSampleBy(a, b, meanDifference, sumDifference, 20, Philox 42, upper))
    Assert.Equal(pairs, PermutationTest.PairedBy(a, b, meanDifference, sumDifference, 8, Philox 42, upper))

    let u = ReadOnlyTensorSpan<decimal>(before)
    let v = ReadOnlyTensorSpan<decimal>(after)
    let progress = ResamplingProgress()

    Assert.Equal(
        groups,
        PermutationTest.TwoSampleBy(
            u,
            v,
            meanDifference,
            sumDifference,
            20,
            42UL,
            1,
            upper,
            progress = progress,
            cancellationToken = token
        )
    )

    Assert.Equal(20, progress.Read().CompletedReplicates)

    Assert.Equal(
        pairs,
        PermutationTest.PairedBy(
            u,
            v,
            meanDifference,
            sumDifference,
            8,
            42UL,
            1,
            upper,
            progress = ResamplingProgress(),
            cancellationToken = token
        )
    )

let private first (_: ReadOnlySpan<int64>) (b: ReadOnlySpan<int64>) = float b[0]

[<Fact>]
let ``pairings infer a progress monitor from its position`` () =
    // Each of these compiles and runs only while no other overload of Pairings has a parameter in the monitor's place.
    let x = [| 1L; 2L |]
    let statistic = Func<ReadOnlySpan<int64>, ReadOnlySpan<int64>, float>(first)
    let series = Series.Create x
    let run progress = PermutationTest.Pairings(ReadOnlySpan x, ReadOnlySpan x, first, progress, 2, 42UL, 1)
    let runDelegate p = PermutationTest.Pairings(ReadOnlySpan x, ReadOnlySpan x, statistic, p, 20, 42UL, 2)
    let runSeries p = PermutationTest.Pairings(series, series, statistic, p, 20, 42UL, 2)

    let runTensor p =
        PermutationTest.Pairings(ReadOnlyTensorSpan<int64>(x), ReadOnlyTensorSpan<int64>(x), statistic, p, 20, 42UL, 2)

    let unobserved = PermutationTest.Pairings(ReadOnlySpan x, ReadOnlySpan x, first, null, 2, 42UL, 1)
    Assert.Equal(1., unobserved.Statistic)
    Assert.Equal(2, unobserved.Permutations)

    let withDelegate = PermutationTest.Pairings(ReadOnlySpan x, ReadOnlySpan x, statistic, null, 20, 42UL, 2)
    Assert.Equal(unobserved, withDelegate)
    let withSeries = PermutationTest.Pairings(series, series, statistic, null, 20, 42UL, 2)
    Assert.Equal(unobserved, withSeries)

    let withTensor =
        PermutationTest.Pairings(
            ReadOnlyTensorSpan<int64>(x),
            ReadOnlyTensorSpan<int64>(x),
            statistic,
            null,
            20,
            42UL,
            2
        )

    Assert.Equal(unobserved, withTensor)

    for run in [ run; runDelegate; runSeries; runTensor ] do
        let progress = ResamplingProgress()
        Assert.Equal(unobserved, run progress)
        Assert.Equal(2, progress.Read().CompletedReplicates)

[<Fact>]
let ``an inline statistic still needs no types beside the overloads that take a score`` () =
    let test = PermutationTest.Pairings(ReadOnlySpan x, ReadOnlySpan y, (fun a b -> float b.Length), 20, Philox 5)
    Assert.Equal(8., test.Statistic)
