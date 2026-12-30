// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Regression.FSharp.Tests.LogitDiagnosticsTests

open System
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open Xunit

let private groups (hits: int array) trials =
    let x = ReadOnlySpan [| 0.; 0.; 1.; 1. |]
    let design = DesignMatrixBuilder(4).Intercept().Continuous("x", x).Build()
    let response = Response.Binomial(ReadOnlySpan hits, (trials: int))
    RegressionSpec(design, response, Link.Logit)

[<Fact>]
let ``training diagnostics and deletion count each trial once`` () =
    let spec = groups [| 1; 3; 2; 4 |] 5
    let fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow()
    let diagnostics = LogitDiagnostics fit
    let predictions = diagnostics.Predict(spec.Design, ReadOnlySpan [| 10; 10; 10; 10 |])
    Assert.Equal(4., predictions[0].Expected, 1e-10)
    Assert.Equal(0.6, diagnostics.Association.Auc, 1e-10)
    Assert.Equal(0.5, diagnostics.Rows[0].Leverage, 1e-10)
    Assert.Equal(4L, Calibration.FixedBins(fit, 2).Bins[0].Observed)
    let token = TestContext.Current.CancellationToken
    let step = CaseDeletion.OneStep(fit, 0)
    let exact = CaseDeletion.Refit(fit, 0, cancellationToken = token)
    Assert.Equal(1. / 1.2, step.CoefficientChanges[0], 1e-10)
    Assert.Equal(0.2, exact.ProbabilityChanges[0], 1e-10)
    let estimates = Assert.IsType<CoefficientVector> exact.Coefficients
    Assert.Same(fit.Schema, estimates.Schema)
    let forced = [| fit.Schema.Term "x" |]
    let working = SubsetSearch.WorkingResponse(fit, forced, cancellationToken = token)
    Assert.Equal(SubsetCriterion.Cp, working.Criterion)
    Assert.Equal(1, working.Ranked.Length)
    Assert.Equal(2, SubsetSearch.Exact(spec, cancellationToken = token).Ranked.Length)
    Assert.Equal(0.8, SubsetSearch.Score(spec, cancellationToken = token).Ranked[0].Value.Value, 1e-10)

[<Fact>]
let ``an exact deletion can separate a group`` () =
    let spec = groups [| 0; 1; 0; 1 |] 1
    let fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow()
    let deleted = CaseDeletion.Refit(fit, 0, cancellationToken = TestContext.Current.CancellationToken)
    Assert.Equal(FitStatus.Separated, deleted.Status)
    Assert.Null deleted.Coefficients
    Assert.Empty deleted.CoefficientChanges
