// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.LogLinearTests

open System
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Tables
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Regression
open Xunit

[<Fact>]
let ``the count controls and coding belong to the table request`` () =
    let counts = CountFitOptions(RankTolerance = Nullable 1e-13)
    let options = LogLinearOptions(Counts = counts, Coding = CodingOptions.Sum)
    Assert.Same(counts, options.Counts)
    Assert.Same(CodingOptions.Sum, options.Coding)
    Assert.Equal(268435456L, options.MaxWorkspaceBytes)

let private fit counts options =
    let a = TableAxis.Create("rollover", [| 0; 1 |])
    let b = TableAxis.Create("ejection", [| 0; 1 |])
    let c = TableAxis.Create("severity", [| "other"; "severe" |])
    let table = CountTable.Create([| a; b; c |], counts)
    let terms = GeneratorSet.Maximal(Generator.Of(a, c), Generator.Of(b, c))
    let spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(a, b))
    c, LogLinear.Fit(spec, options, cancellationToken = TestContext.Current.CancellationToken)

[<Fact>]
let ``synthetic injury profiles retain the declared event under sum coding`` () =
    let options = LogLinearOptions(Counts = CountFitOptions(RankTolerance = Nullable 1e-13), Coding = CodingOptions.Sum)
    let c, result = fit [| 46L; 9L; 34L; 29L; 32L; 19L; 28L; 37L |] options
    let ordinary = result.GetRegularFitOrThrow()

    match result with
    | :? TableFitResult.Regular as ok ->
        Assert.Same(ok.Fit, ordinary)
        Assert.Equal(7, ok.Fit.Rank)
        Assert.Equal(3, ok.Fit.ParameterCount)
        Assert.Equal(1, ok.Fit.DegreesOfFreedom)
        Assert.Equal(1e-13, ok.Fit.Basis.ColumnRank.Tolerance)
        let expected = [| 0.2; 3.0 / 7.0; 1.0 / 3.0; 0.6 |]
        let actual = ok.Fit.ConditionalProbabilities(c, "severe")
        Array.iter2 (fun p q -> Assert.Equal(float p, float q, 1e-9)) expected actual
    | _ -> failwith "Expected a regular fit"

[<Fact>]
let ``a separating direction is a failure with its solver record`` () =
    let _, result = fit [| 0L; 1L; 1L; 1L; 1L; 1L; 1L; 0L |] (LogLinearOptions())
    let error = Assert.Throws<InvalidOperationException>(fun () -> result.GetRegularFitOrThrow() |> ignore)
    Assert.Contains("Separated", error.Message, StringComparison.Ordinal)

    match result with
    | :? TableFitResult.Failure as failure ->
        Assert.Equal(TableFitError.Separated, failure.Error)
        match failure.Record with
        | null -> failwith "Expected the solver record"
        | record -> Assert.Equal(FitStatus.Separated, record.Status)
    | _ -> failwith "Expected separation"
