// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.IpfTests

open System
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Tables
open Xunit

let private rollover = TableAxis.Create("rollover", [| 0; 1 |])
let private ejection = TableAxis.Create("ejection", [| 0; 1 |])
let private severity = TableAxis.Create("severity", [| "other"; "severe" |])

let private fit (options: IpfOptions) (others: int64[]) =
    let margins =
        [|
            CountTable.Create([| rollover; ejection |], [| 55L; 63L; 51L; 65L |])
            CountTable.Create([| rollover; severity |], others)
            CountTable.Create([| ejection; severity |], [| 78L; 28L; 62L; 66L |])
        |]

    let problem = MarginProblem.Create([| rollover; ejection; severity |], margins)
    Ipf.Fit(problem, options, cancellationToken = TestContext.Current.CancellationToken)

[<Fact>]
let ``three pair margins give the event probabilities without the cells`` () =
    match fit (IpfOptions()) [| 80L; 38L; 60L; 56L |] with
    | :? MarginFitResult.Regular as ok ->
        Assert.Equal(7, ok.Fit.Rank)
        Assert.Equal(1, ok.Fit.DegreesOfFreedom)
        Assert.Equal(ok.Fit.Diagnostics.Sweeps, ok.Fit.Diagnostics.ScaledErrors.Length)
        let expected = [| 0.2; 3.0 / 7.0; 1.0 / 3.0; 0.6 |]
        let actual = ok.Fit.ConditionalProbabilities(severity, "severe")
        Array.iter2 (fun p q -> Assert.Equal(float p, float q, 1e-9)) expected actual
    | _ -> failwith "Expected a regular fit"

[<Fact>]
let ``a forced stop keeps its errors and a conflict names both totals`` () =
    match fit (IpfOptions(MaxSweeps = 2)) [| 80L; 38L; 60L; 56L |] with
    | :? MarginFitResult.Failure as failure ->
        Assert.Equal(MarginFitError.NotConverged, failure.Error)

        match failure.Diagnostics with
        | null -> failwith "Expected the errors of both sweeps"
        | diagnostics -> Assert.Equal(2, diagnostics.Sweeps)
    | _ -> failwith "Expected a failure"

    match fit (IpfOptions()) [| 80L; 39L; 60L; 55L |] with
    | :? MarginFitResult.Failure as failure ->
        Assert.Equal(MarginFitError.IncompatibleMargins, failure.Error)

        match failure.Conflict with
        | null -> failwith "Expected the conflict"
        | conflict -> Assert.Equal((118L, 119L), (conflict.FirstTotal, conflict.SecondTotal))
    | _ -> failwith "Expected a failure"

[<Fact>]
let ``column totals and exposures give fitted counts without observations`` () =
    let design =
        DesignMatrixBuilder(3).Intercept().Continuous<float>("score", ReadOnlySpan [| -1.0; 0.0; 1.0 |]).Build()

    let offset = Offset.LogExposure(ReadOnlySpan [| 1.0; 2.0; 1.0 |])
    let problem = SufficientStatistics.Create(design, ReadOnlySpan [| 9.0; 3.0 |], offset)

    match MatrixIpf.Fit(problem, IpfOptions(), cancellationToken = TestContext.Current.CancellationToken) with
    | :? MatrixFitResult.Regular as fit ->
        Assert.Equal(MatrixIpfMethod.CoordinateSolve, fit.Method)
        Assert.Equal(2, fit.Rank)
        Array.iter2 (fun p q -> Assert.Equal(float p, float q, 1e-9)) [| 1.0; 4.0; 4.0 |] (fit.FittedCounts.ToArray())
    | _ -> failwith "Expected a regular fit"

[<Fact>]
let ``a zero indicator total refuses a finite fit`` () =
    let problem = SufficientStatistics.Create(DesignMatrixBuilder(2).Intercept().Build(), ReadOnlySpan [| 0.0 |])

    match MatrixIpf.Fit problem with
    | :? MatrixFitResult.Failure as failure ->
        Assert.Equal(MatrixIpfMethod.IndicatorUpdates, failure.Method)
        Assert.Equal(MatrixFitError.BoundaryTarget, failure.Error)
        Assert.Equal(Nullable 0, failure.Column)
    | _ -> failwith "Expected a failure"
