// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.SamplingInferenceTests

open System
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Tables
open Axiotypic.Statistics.Categorical
open Xunit

let private infer counts =
    let a = TableAxis.Create("rollover", [| 0; 1 |])
    let b = TableAxis.Create("ejection", [| 0; 1 |])
    let c = TableAxis.Create("severity", [| "other"; "severe" |])
    let table = CountTable.Create([| a; b; c |], counts)
    let terms = GeneratorSet.Maximal(Generator.Of(a, c), Generator.Of(b, c))
    let spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(a, b))

    match LogLinear.Fit(spec, LogLinearOptions(), TestContext.Current.CancellationToken) with
    | :? TableFitResult.Regular as ok -> Ok(SamplingInference.From(ok.Fit, TestContext.Current.CancellationToken))
    | other -> Error other

[<Fact>]
let ``a fixed profile total has no variance`` () =
    match infer [| 46L; 9L; 34L; 29L; 32L; 19L; 28L; 37L |] with
    | Ok inference ->
        Assert.Equal(3, inference.Fit.ParameterCount)
        let counts = inference.ExpectedCovariance(ReadOnlySpan [| 0; 1 |])
        Assert.Equal(5.776925202652911, counts[0, 0], 1e-7)
        Assert.Equal(0., counts[0, 0] + counts[0, 1], 1e-9)
        let logs = inference.ExpectedCovariance(ReadOnlySpan [| 0 |], MeanScale.Log)
        Assert.Equal(5.776925202652911 / (44. * 44.), logs[0, 0], 1e-10)
    | Error _ -> failwith "Expected a regular fit"

[<Fact>]
let ``an empty profile keeps its cells but has no log means`` () =
    match infer [| 46L; 9L; 34L; 29L; 32L; 19L; 0L; 0L |] with
    | Ok inference ->
        Assert.Equal(0., inference.ExpectedCovariance(ReadOnlySpan [| 6 |])[0, 0])

        Assert.Throws<ArgumentException>(
            "cells",
            fun () -> inference.ExpectedCovariance(ReadOnlySpan [| 6 |], MeanScale.Log) |> ignore
        )
        |> ignore
    | Error _ -> failwith "Expected a regular fit"

[<Fact>]
let ``a table without a finite maximum gives no inference`` () =
    match infer [| 0L; 1L; 1L; 1L; 1L; 1L; 1L; 0L |] with
    | Error(:? TableFitResult.Failure as failure) -> Assert.Equal(TableFitError.Separated, failure.Error)
    | _ -> failwith "Expected separation"

[<Fact>]
let ``contrasts, coefficients and probabilities follow the sampling plan`` () =
    match infer [| 46L; 9L; 34L; 29L; 32L; 19L; 28L; 37L |] with
    | Ok inference ->
        let ratio = inference.Contrast(ReadOnlySpan [| 0; 1; 4; 5 |], ReadOnlySpan [| 1.; -1.; -1.; 1. |])

        Assert.Equal(log 2., ratio.Values[0], 1e-8)
        Assert.Equal(sqrt (27331. / 347392.), ratio[0].StandardError, 1e-8)

        let gradient = ReadOnlySpan [| -11. / 3025.; 44. / 3025. |]
        let severe = inference.Delta(ReadOnlySpan [| 0; 1 |], ReadOnlySpan [| 0.2 |], gradient)
        Assert.Equal(sqrt (5183. / 2714000.), severe[0].StandardError, 1e-8)

        // The intercept is the log mean of the first cell for this coding.
        let intercept = inference.Estimate(Contrast.ForColumn inference.Fit.Basis.ColumnRank.Schema.Columns[0])

        Assert.Equal(log 44., intercept.Values[0], 1e-8)
        Assert.Equal(5.776925202652911 / (44. * 44.), intercept[0].StandardError ** 2., 1e-9)
        Assert.Throws<ArgumentException>(
            "weights",
            fun () -> inference.Contrast(ReadOnlySpan [| 0; 1 |], ReadOnlySpan [| 1. |]) |> ignore
        )
        |> ignore
    | Error _ -> failwith "Expected a regular fit"
