// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.TableComparisonTests

open System
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling.Tables
open Xunit

[<Fact>]
let ``nested models are compared and others are refused`` () =
    let a = TableAxis.Create("rollover", [| 0; 1 |])
    let b = TableAxis.Create("ejection", [| 0; 1 |])
    let c = TableAxis.Create("severity", [| "other"; "severe" |])
    let table = CountTable.Create([| a; b; c |], [| 46L; 9L; 34L; 29L; 32L; 19L; 28L; 37L |])

    let fit (terms: Generator list) =
        let spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(List.toArray terms), SamplingPlan.FixedBy(a, b))

        match LogLinear.Fit(spec, LogLinearOptions(), TestContext.Current.CancellationToken) with
        | :? TableFitResult.Regular as ok -> ok.Fit
        | _ -> failwith "Expected a regular fit"

    let smaller = fit [ Generator.Of(a, b); Generator.Of(a, c) ]
    let larger = fit [ Generator.Of(a, b); Generator.Of(a, c); Generator.Of(b, c) ]
    let test = TableComparison.Nested(smaller, larger, NestedStatistic.Pearson)
    Assert.Equal(453818. / 29925., test.Statistic, 1e-7)
    Assert.Equal(1, test.DegreesOfFreedom)
    Assert.Equal(9.850320090293233e-05, test.PValue, 1e-10)

    Assert.Throws<ArgumentException>(
        "reduced",
        fun () -> TableComparison.Nested(larger, smaller, NestedStatistic.Score) |> ignore
    )
    |> ignore
