#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression

// Each score is the mean of a class. The middle class has twice as many pupils, so its mean has half the variance.
let design = DesignMatrixBuilder().Intercept().Continuous("hours", ReadOnlySpan [| 0.; 1.; 2. |]).Build()
let classes = RegressionSpec(design, Response.Gaussian([| 1.; 4.; 4. |]), Link.Identity)
let precisions = ObservationWeights.Precision(ReadOnlySpan [| 1.; 2.; 1. |])
let byPrecision = Glm.Fit(GlmSpec.From(classes, precisions)).GetFitOrThrow()

// Now the same numbers say that two pupils had the middle score, and that there are four pupils.
let frequencies = ObservationWeights.Frequency(ReadOnlySpan [| 1; 2; 1 |])
let byFrequency = Glm.Fit(GlmSpec.From(classes, frequencies)).GetFitOrThrow()
let slopeVariance (fit: ExtendedGlmFit) = fit.Covariance[ReadOnlySpan<nativeint> [| 1n; 1n |]]

// 30 of 40 treated people recovered, and 20 of 40 others.
let treated = DesignMatrixBuilder().Intercept().Continuous("treated", ReadOnlySpan [| 1.; 1.; 0.; 0. |]).Build()
let recovered = Response.Bernoulli(ReadOnlySpan [| 1; 0; 1; 0 |])

let create (counts: int array) =
    let weights = ObservationWeights.Frequency(ReadOnlySpan counts)
    GlmSpec.Create(treated, recovered, MeanLink.Logit, VarianceLaw.Binomial, weights = weights)

let spec = create [| 30; 10; 20; 20 |]
let people = Glm.Fit(spec).GetFitOrThrow()
let oddsRatio = exp people.Coefficients[1]

// If everyone treated had recovered, there would be no finite estimate.
let everyone = create [| 40; 0; 20; 20 |]

let describe (spec: GlmSpec) =
    match Glm.Fit(spec) with
    | :? ExtendedGlmResult.Fitted -> "Fitted"
    | :? ExtendedGlmResult.Failure as failure when failure.Error = ExtendedGlmError.Separated ->
        "There is no finite estimate"
    | :? ExtendedGlmResult.Failure as failure -> $"No fit: {failure}"
    | other -> failwith $"Unknown result {other}"

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteTable(
        [ "Precision", byPrecision; "Frequency", byFrequency ],
        ContentColumn("Weights", (fun (name, _) -> name)),
        ContentColumn("Slope", (fun (_, fit) -> fit.Coefficients[1])),
        ContentColumn("Variance", (fun (_, fit) -> fit.Dispersion)),
        ContentColumn("Variance of the slope", (fun (_, fit) -> slopeVariance fit)),
        ContentColumn("df", (fun (_, fit) -> fit.DegreesOfFreedom))
    )
    page.WriteLineFormat $"Odds ratio: {oddsRatio:F3}"
    page.WriteLine(describe spec)
    page.WriteLine(describe everyone)
