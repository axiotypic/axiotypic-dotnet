#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.Globalization
open Axiotypic.Content
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture

// At each of five doses, 20 subjects were tested.
let doses = [| 0.5; 1.; 2.; 4.; 8. |]
let logDoses = DesignMatrixBuilder().Intercept().Continuous("log dose", ReadOnlySpan(Array.map log doses)).Build()
let responses = Response.Binomial(ReadOnlySpan [| 1; 4; 9; 15; 19 |], trials = 20)
let curve = Glm.Fit(GlmSpec.Create(logDoses, responses, MeanLink.Logit, VarianceLaw.Binomial)).GetFitOrThrow()

// At which dose do half of the subjects respond?
let line = LinearEstimatePair.From(curve.WithDispersion(Dispersion.Fixed 1.))
let target = MeanLink.Logit.GetPredictor 0.5
let median = InverseResponse.Estimate(line, target, DoseTransform.Log).Dose
let critical = line.GetCriticalValue 0.95
let fieller = InverseResponse.Fieller(line, target, critical, DoseTransform.Log)

let describe (set: ConfidenceSet) =
    match set.Kind with
    | ConfidenceSetKind.Interval -> $"from {set.Ranges[0].Lower:F2} to {set.Ranges[0].Upper:F2}"
    | ConfidenceSetKind.All -> "the data exclude no dose"
    | _ -> $"not an interval: {set}"

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Median dose: {median:F2}"
    page.WriteLine $"Fieller: {describe fieller}"

    for scale in [ DoseScale.Transformed; DoseScale.Original ] do
        let set = InverseResponse.Delta(line, target, critical, DoseTransform.Log, scale)
        page.WriteLine $"Delta, {scale}: {describe set}"
