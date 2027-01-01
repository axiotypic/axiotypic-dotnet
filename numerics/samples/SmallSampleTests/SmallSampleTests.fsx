#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

// Two to four pupils in each of six schools. Every pupil of schools 4 to 6 had a new lesson.
let scores = [| 0.; 1.; 2.; 2.; 3.; 4.; 5.; 1.; 3.; 4.; 5.; 6.; 6.; 8.; 3.; 5.; 4.; 4. |]
let ids = [| 1; 1; 1; 2; 2; 2; 2; 3; 3; 4; 4; 4; 5; 5; 6; 6; 6; 6 |]
let score = Series.Create(scores, name = "score")
let lesson = Series.Create(Array.map (fun id -> if id > 3 then 1. else 0.) ids, name = "lesson")
let school = Series.Create(ids, name = "school", categories = CategorySet<int>([| 1..6 |]))
let spec = Gaussian(score).On(Intercept + Effect lesson + Varying(Intercept, school))
let fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow()

// Satterthwaite tests of the lesson, of another value of it, and of both coefficients together.
let gain = Contrast.ForColumn fit.Schema.Columns[1]
let both = Contrast.Stack(Contrast.ForColumn fit.Schema.Columns[0], gain)
let usual = fit.GetCoefficientTest 1
let struct (lower, upper) = usual.GetConfidenceInterval()
let isOne = fit.TTest(gain.EqualTo(ReadOnlySpan [| 1. |]))
let areZero = both.EqualTo(ReadOnlySpan [| 0.; 0. |])
let together = fit.WaldTest areZero

// The Kenward-Roger adjustment also allows for the uncertainty of the variances.
let adjusted = fit.KenwardRoger.GetCoefficientTest 1
let joint = fit.KenwardRoger.WaldTest areZero

// Compare the models with and without the lesson. Fit both by maximum likelihood.
let reduced = spec.Without(spec.Design.Schema.Term "lesson")
let small = GeneralizedLinearMixedModel.Fit(reduced, MixedModelMethod.MaximumLikelihood).GetFitOrThrow()
let large = GeneralizedLinearMixedModel.Fit(spec, MixedModelMethod.MaximumLikelihood).GetFitOrThrow()
let comparison = ParametricBootstrapTest.Compare(small, large, replicates = 999, seed = 123UL)

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Gain from the lesson: {usual.Estimate:F2}, 95%% interval {lower:F2} to {upper:F2}"
    page.WriteLineFormat $"Is the gain 1? p = {isOne.PValue:F3}"
    page.WriteLineFormat
        $"Are both coefficients 0? {together.DenominatorDegreesOfFreedom:F2} denominator degrees of freedom"
    page.WriteLineFormat $"Satterthwaite: {usual.DegreesOfFreedom:F2} degrees of freedom, p = {usual.PValue:F3}"
    page.WriteLineFormat $"Kenward-Roger: {adjusted.DegreesOfFreedom:F2} degrees of freedom, p = {adjusted.PValue:F3}"
    page.WriteLineFormat $"Kenward-Roger, both: scaling {joint.Scaling:F2}, singular fit: {adjusted.IsFitSingular}"
    page.WriteLineFormat $"Bootstrap: p = {comparison.PValue:F2}, {comparison.Failed} failed repeats"
