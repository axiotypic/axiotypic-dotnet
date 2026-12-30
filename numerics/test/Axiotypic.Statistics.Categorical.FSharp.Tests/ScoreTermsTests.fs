// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.ScoreTermsTests

open System
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Tables
open Xunit

[<Fact>]
let ``C26 fixed products and separate layer slopes agree`` () =
    let a = TableAxis.Create("a", [| 0; 1 |])
    let layer = TableAxis.Create("layer", [| 0; 1 |])
    let b = TableAxis.Create("b", [| 0; 1 |])
    let table = CountTable.Create([| a; layer; b |], [| 30L; 10L; 10L; 30L; 10L; 30L; 30L; 10L |])
    let terms = GeneratorSet.Maximal(Generator.Of(a, layer), Generator.Of(b, layer))
    let spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(layer))
    let scores = [| 0.; 1. |]
    let product = ScoreTerms.LinearByLinear(a, scores, b, scores)

    let fit (effect: ScoreTerms) =
        let effects = ReadOnlySpan [| effect |]

        match LogLinear.FitScored(spec, effects, LogLinearOptions(), TestContext.Current.CancellationToken) with
        | :? TableFitResult.Regular as fitted -> fitted.Fit
        | _ -> failwith "Expected a regular fit"

    let common = fit product
    let separate = fit (ScoreTerms.Layered(product, layer))
    let slopes = fit (ScoreTerms.Layered(ScoreTerms.SlopesByLevel(a, scores, b), layer))
    let test = TableComparison.Nested(common, separate, NestedStatistic.LikelihoodRatio)
    Assert.Equal(1, test.DegreesOfFreedom)
    Assert.Equal(8. * (30. * log 1.5 + 10. * log 0.5), test.Statistic, 1e-8)
    Assert.Equal(2, separate.Basis.Scores[0].ColumnCount)
    Assert.Equal(1., separate.Basis.GetColumn(6)[5])

    for i in 0..7 do
        Assert.Equal(20., common.FittedCounts[i], 1e-9)
        Assert.Equal(float table.Counts[i], separate.FittedCounts[i], 1e-9)
        Assert.Equal(float table.Counts[i], slopes.FittedCounts[i], 1e-9)

    Assert.Throws<ArgumentException>(
        "scores",
        fun () -> ScoreTerms.Polynomial(a, ReadOnlySpan [| 0.; 0. |], 1) |> ignore
    )
    |> ignore

let private fit spec term =
    match
        LogLinear.FitScored(spec, ReadOnlySpan [| term |], LogLinearOptions(), TestContext.Current.CancellationToken)
    with
    | :? TableFitResult.Regular as result -> result.Fit
    | _ -> failwith "Expected a regular fit"

[<Fact>]
let ``C26 product and separate slopes keep the unordered main effects`` () =
    let row = TableAxis.Create("row", [| 1; 2; 3; 4 |])
    let column = TableAxis.Create("column", [| 1; 2; 3; 4 |])
    let counts = [| 41L; 30L; 24L; 13L; 19L; 38L; 27L; 20L; 26L; 23L; 33L; 29L; 14L; 21L; 31L; 37L |]
    let table = CountTable.Create([| row; column |], counts)
    let main = GeneratorSet.Maximal(Generator.Of row, Generator.Of column)
    let spec = LogLinearSpec.Create(table, main, SamplingPlan.FixedTotal)
    let scores = [| 1.; 2.; 3.; 4. |]
    let product = ScoreTerms.LinearByLinear(row, ReadOnlySpan scores, column, ReadOnlySpan scores, false)
    let common = fit spec product
    let slopes = fit spec (ScoreTerms.SlopesByLevel(column, ReadOnlySpan scores, row))
    let test = TableComparison.Nested(common, slopes, NestedStatistic.LikelihoodRatio)
    let coefficient = Contrast.ForColumn common.Basis.ColumnRank.Schema.Columns[7]
    let inference = SamplingInference.From(common, TestContext.Current.CancellationToken)
    Assert.Equal(8, common.Rank)
    Assert.Equal(7.982140638513715, common.Deviance, 1e-8)
    Assert.Equal(0.2241868470335935, inference.Estimate(coefficient).Values[0], 1e-9)
    Assert.Equal(16., common.Basis.GetColumn(7)[15])
    Assert.Equal(2, test.DegreesOfFreedom)
    Assert.Equal(6.905840784052171, slopes.Deviance, 1e-8)

[<Fact>]
let ``a pooled trend leaves each profile in the table`` () =
    let layer = TableAxis.Create("layer", [| 1; 2; 3 |])
    let row = TableAxis.Create("row", [| 0; 1 |])
    let column = TableAxis.Create("column", [| 0; 1 |])
    let counts = [| 24L; 12L; 12L; 24L; 9L; 18L; 18L; 9L; 24L; 6L; 6L; 24L |]
    let table = CountTable.Create([| layer; row; column |], counts)
    let terms = GeneratorSet.Maximal(Generator.Of(column, layer))
    let spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(row, layer))
    let trend = ScoreTerms.SlopesByLevel(row, ReadOnlySpan [| 0.; 1. |], column)
    let pooled = ScoreTerms.Layered(trend, layer, ReadOnlySpan [| 1; 0; 1 |])
    let result = fit spec pooled
    Assert.Equal(2, pooled.ColumnCount)
    Assert.Equal(6, result.Spec.Sample.FixedTotals.Length)
    Assert.Equal(36. * 48. / 66., result.FittedCounts[0], 1e-8)
    Assert.Equal(30. * 48. / 66., result.FittedCounts[8], 1e-8)

    Assert.Throws<ArgumentException>("layer", fun () -> ScoreTerms.Layered(trend, row) |> ignore) |> ignore
