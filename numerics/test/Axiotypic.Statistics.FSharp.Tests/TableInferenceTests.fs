// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.TableInferenceTests

open System
open Axiotypic.Statistics
open Axiotypic.Statistics.Distributions
open Xunit

let private analyze (counts: int array) rows columns = TwoWayTable.Analyze(ReadOnlySpan counts, rows, columns)

[<Fact>]
let ``C04 survey reports the pooled score and unpooled interval separately`` () =
    let survey = analyze [| 309; 191; 319; 281 |] 2 2
    let score = survey.CompareProportions(pooled = true)
    let wald = survey.CompareProportions(pooled = false)
    let struct (lower, upper) = wald.Interval
    let odds = survey.LocalOdds(0, 0, 1, 1)
    Assert.Equal(8.297921389758537, score.Z * score.Z, 1e-10)
    Assert.Equal(7.949241943754723, survey.Independence(continuityCorrection = true).Statistic, 1e-10)
    Assert.Equal(1.425084934924256, odds.OddsRatio, 1e-10)
    Assert.Equal(0.123147728961552, odds.LogStandardError, 1e-10)
    Assert.Equal(wald.Difference, (lower + upper) / 2., 1e-10)

[<Fact>]
let ``C05 fitted counts and partition agree with the margins`` () =
    let table = analyze [| 10; 6; 4; 3; 6; 11; 8; 6; 6 |] 3 3
    let struct (count, expected, residual, _) = table.Cell(0, 0)
    Assert.Equal(10, count)
    Assert.Equal(7., expected)
    Assert.Equal(3. / sqrt 7., residual, 1e-10)
    let sum = table.Partition() |> Array.sumBy _.Statistic
    Assert.Equal(table.PowerDivergence(0.).Statistic, sum, 1e-10)
    Assert.Throws<ArgumentException>(fun () -> analyze [| 1; 2 |] 2 2 |> ignore) |> ignore

[<Fact>]
let ``C06 paired tests use discordant counts`` () =
    let pairs = analyze [| 60; 28; 20; 97 |] 2 2
    let test = PairedTable.McNemar(pairs, continuityCorrection = false)
    Assert.Equal(64. / 48., test.Statistic, 1e-10)
    Assert.Equal(test.Statistic, PairedTable.Symmetry(pairs).Statistic, 1e-10)
    Assert.Equal(test.Statistic, PairedTable.MarginalHomogeneity(pairs).Statistic, 1e-10)

[<Fact>]
let ``C06 exact tests name the tail and report the evidence`` () =
    let knees = analyze [| 3; 2; 7; 1 |] 2 2
    let test = FisherExact.Test(knees, ExactTail.ProbabilityOrder)
    let struct (lower, upper) = test.Support
    Assert.Equal((3, 2, 5), (test.Observed, lower, upper))
    Assert.Equal(80. / 286., test.ObservedProbability, 1e-15)
    Assert.Equal(146. / 286., test.PValue, 1e-15)
    Assert.Equal(90. / 286., FisherExact.Test(knees, ExactTail.Lower).PValue, 1e-15)
    let pairs = McNemar.Exact(analyze [| 60; 28; 20; 97 |] 2 2, ExactTail.Doubled)
    let struct (_, discordant) = pairs.Support
    Assert.Equal((28, 48), (pairs.Observed, discordant))
    Assert.Equal(BinomialDistribution(48, 0.5).UpperProbability 27 * 2., pairs.PValue, 1e-15)

[<Fact>]
let ``C06 exact tests refuse a table that is not two by two and an unknown tail`` () =
    let wide = analyze [| 1; 2; 3; 4; 5; 6 |] 2 3
    let square = analyze [| 1; 2; 3; 4 |] 2 2
    let unknown = enum<ExactTail> 4
    Assert.Throws<ArgumentException>(fun () -> FisherExact.Test(wide, ExactTail.Upper) |> ignore) |> ignore
    Assert.Throws<ArgumentException>(fun () -> McNemar.Exact(wide, ExactTail.Upper) |> ignore) |> ignore
    Assert.Throws<ArgumentOutOfRangeException>(fun () -> FisherExact.Test(square, unknown) |> ignore) |> ignore
    Assert.Throws<ArgumentOutOfRangeException>(fun () -> McNemar.Exact(square, unknown) |> ignore) |> ignore

[<Fact>]
let ``C08 stratified tests agree for binary outcomes`` () =
    let strata = [| analyze [| 3; 1; 10; 5 |] 2 2; analyze [| 2; 4; 1; 3 |] 2 2 |]
    let struct (odds, _, _, test) = StratifiedTable.MantelHaenszel(ReadOnlySpan strata, continuityCorrection = false)
    Assert.Equal(1.5, odds, 1e-10)
    Assert.Equal(test.Statistic, StratifiedTable.GeneralAssociation(ReadOnlySpan strata).Statistic, 1e-10)
    let tables = [| analyze [| 2; 0; 0; 0; 1; 1 |] 2 3; analyze [| 1; 1; 0; 0; 1; 1 |] 2 3 |]
    Assert.Equal(2, StratifiedTable.GeneralAssociation(ReadOnlySpan tables).DegreesOfFreedom)
