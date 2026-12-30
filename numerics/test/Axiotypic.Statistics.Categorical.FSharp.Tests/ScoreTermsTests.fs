// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.ScoreTermsTests

open System
open Axiotypic.Statistics.Categorical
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
