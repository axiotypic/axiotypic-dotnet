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

// Each of four schools has two groups of students. Each group answered 20 questions after some hours of practice.
let correct = Series.Create([| 18; 19; 17; 17; 3; 2; 3; 10 |], name = "correct")
let hours = Series.Create([| 14.; 10.; 10.; 12.; 4.; 0.; 6.; 3. |], name = "hours")
let schools = [| 1..4 |]
let school = Series.Create([| 1; 1; 2; 2; 3; 3; 4; 4 |], name = "school", categories = CategorySet<int>(schools))
let scores = Binomial(correct, 20).On(Intercept + Effect hours + Varying(Intercept, school))

let usual = GeneralizedLinearMixedModel.Fit(scores).GetFitOrThrow()
let options = MixedFitOptions(UseSeveralStarts = true)
let wider = GeneralizedLinearMixedModel.Fit(scores, options).GetFitOrThrow()
let spread (fit: MixedModelFit) = sqrt fit.Varying[0].Covariance[ReadOnlySpan<nativeint> [| 0n; 0n |]]

do
    use page = new ConsoleContentWriter(Console.Out)

    for name, fit in [ "One start", usual; "Several starts", wider ] do
        page.WriteLineFormat $"{name}: log likelihood {fit.LogLikelihood:F2}, slope {fit.Coefficients[1]:F2}"
        page.WriteLineFormat $"  Standard deviation between schools: {spread fit:F2}"
