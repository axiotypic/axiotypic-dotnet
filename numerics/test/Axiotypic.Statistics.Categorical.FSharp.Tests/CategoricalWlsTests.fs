// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.CategoricalWlsTests

open System
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Tables
open Axiotypic.Statistics.Regression
open Xunit

let private near (expected: float) (actual: float) = Assert.Equal(expected, actual, 1e-10 + 1e-8 * abs expected)

let private regular (result: TableFitResult) =
    match result with
    | :? TableFitResult.Regular as ok -> ok.Fit
    | _ -> failwith "Expected a regular fit"

[<Fact>]
let ``log counts are fitted from observed counts or from a larger model`` () =
    let token = TestContext.Current.CancellationToken
    let a = TableAxis.Create("a", [| 0; 1 |])
    let b = TableAxis.Create("b", [| 0; 1 |])
    let c = TableAxis.Create("c", [| 0; 1 |])

    let spec counts terms =
        let table = CountTable.Create([| a; b; c |], counts)
        LogLinearSpec.Create(table, GeneratorSet.Maximal(terms), SamplingPlan.FixedTotal)

    let complete = [| 9L; 21L; 4L; 7L; 5L; 8L; 12L; 10L |]
    let table = spec complete [| Generator.Of(a, b); Generator.Of(c) |]
    let options = LogLinearOptions(Coding = CodingOptions.Sum)
    let full = CategoricalWls.Fit(table, options, token).GetFitOrThrow()
    near 3.1860403753103447 full.SumOfSquares
    Assert.Equal(WlsReference.ObservedCounts, full.Reference)

    let reduced = CategoricalWls.Fit(spec complete [| Generator.Of(a); Generator.Of(b) |]).GetFitOrThrow()
    let test = CategoricalWls.Compare(reduced, full)
    near 12.752819323312513 test.Statistic
    Assert.Equal(2, test.NumeratorDegreesOfFreedom)

    // A limit that is too small is a result, not an exception.
    match CategoricalWls.Fit(table, LogLinearOptions(MaxWorkspaceBytes = 1L), token) with
    | :? TableWlsResult.Failure as failure -> Assert.Equal(TableFitError.WorkspaceLimit, failure.Error)
    | _ -> failwith "Expected a failure"

    // The last cell has no log until a larger model gives it a positive mean.
    let sparse = [| 9L; 21L; 4L; 7L; 5L; 8L; 12L; 0L |]
    let small = spec sparse [| Generator.Of(a, b); Generator.Of(c) |]

    let error = Assert.Throws<ArgumentException>("spec", (fun () -> CategoricalWls.Fit(small) |> ignore))

    Assert.StartsWith("Cell 7 has a count of zero", error.Message, StringComparison.Ordinal)

    let larger = LogLinear.Fit(spec sparse [| Generator.Of(a, b); Generator.Of(b, c) |], options, token) |> regular

    let within = CategoricalWls.FitWithin(larger, small, token).GetFitOrThrow()
    near 7.7674654392704093 within.SumOfSquares
    Assert.Equal(1, within.DegreesOfFreedom)

[<Fact>]
let ``proportions and log odds are fitted by weighted least squares`` () =
    let profile = TableAxis.Create("profile", [| 0..3 |])
    let severity = TableAxis.Create("severity", [| "other"; "severe" |])
    let table = CountTable.Create([| profile; severity |], [| 46L; 9L; 34L; 29L; 32L; 19L; 28L; 37L |])
    let sample = SamplingPlan.FixedBy(profile).Apply(table)
    let weights = Array.init 16 (fun i -> if i % 5 = 0 then 1.0 else 0.0)

    let shares = GskTransform.Proportions(sample, ReadOnlySpan [| 1; 3; 5; 7 |], ReadOnlySpan weights)

    let design =
        DesignMatrixBuilder(4)
            .Intercept()
            .Continuous<float>("rollover", ReadOnlySpan [| 0.0; 0.0; 1.0; 1.0 |])
            .Continuous<float>("ejection", ReadOnlySpan [| 0.0; 1.0; 0.0; 1.0 |])
            .Build()

    let linear = CategoricalWls.Fit(shares, design).GetFitOrThrow()
    near 0.67623863681863587 linear.SumOfSquares

    let severe = Response.Binomial(ReadOnlySpan [| 9; 29; 19; 37 |], ReadOnlySpan [| 55; 63; 51; 65 |])
    let logistic = RegressionSpec(design, severe, Link.Logit)
    near 1.3164999243990401 (EmpiricalLogits.Fit(logistic).GetFitOrThrow().SumOfSquares)
    near 1.2527548808625456 (EmpiricalLogits.Fit(logistic, 0.5).GetFitOrThrow().SumOfSquares)

    // One step from a model to itself does not move the estimates.
    let fit = GeneralizedLinearModel.FitBinomial(logistic).GetFitOrThrow()
    let step = CategoricalWls.OneStep(fit, logistic).GetFitOrThrow()
    let slope = step.Estimate(Contrast.ForColumn(step.ColumnRank.Schema.Columns[1]))[0]
    near (fit.Coefficients.AsReadOnlySpan()[1]) slope.Estimate
    Assert.Equal(WlsReference.OneStep, step.Reference)

[<Fact>]
let ``correlated shares preserve their fixed sum`` () =
    let level = TableAxis.Create("level", [| 1; 2; 3 |])
    let table = CountTable.Create([| level |], [| 50L; 30L; 20L |])
    let sample = SamplingPlan.FixedTotal.Apply(table)
    let weights = Array.init 9 (fun i -> if i % 4 = 0 then 1.0 else 0.0)
    let shares = GskTransform.Proportions(sample, ReadOnlySpan [| 0; 1; 2 |], ReadOnlySpan weights)

    let design =
        DesignMatrixBuilder()
            .Continuous<float>("first", ReadOnlySpan [| 1.; 1.; 0. |])
            .Continuous<float>("last", ReadOnlySpan [| 0.; 0.; 1. |])
            .Build()

    let fit = CategoricalWls.FitCorrelated(shares, design).GetFitOrThrow()
    Assert.Equal(2, fit.CovarianceRank)
    Assert.Equal(1, fit.DegreesOfFreedom)
    near (100. / 19.) fit.SumOfSquares
    near (15. / 38.) fit.FittedValues[0]
    let total = fit.Estimate(Contrast.Linear(design.Schema, ReadOnlySpan [| 2.; 1. |]))
    near 1. total.Values[0]
    Assert.Equal(0., total[0].StandardError)
    let impossible = DesignMatrixBuilder().Continuous("x", ReadOnlySpan [| 1.; 0.; -1. |]).Build()
    Assert.Throws<ArgumentException>("design", fun () -> CategoricalWls.FitCorrelated(shares, impossible) |> ignore)
    |> ignore
