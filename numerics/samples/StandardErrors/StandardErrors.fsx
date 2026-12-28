#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics.Regression
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

// Age is measured in years relative to a reference age. Each school contributes two scores.
let ages = Series.Create([| -3.; -1.; 0.; 2.; 5.; 1.; -2.; 4.; 3.; -4. |], name = "age")
let scores = Series.Create([| -2.; 1.; 3.; 6.; 14.; 2.; -4.; 9.; 11.; -9. |], name = "score")
let schools = Series.Create([| "A"; "A"; "B"; "B"; "C"; "C"; "D"; "D"; "E"; "E" |], name = "school")
let line = GeneralizedLinearModel.FitGaussian(Gaussian(scores).On(Intercept + Effect ages)).GetFitOrThrow()

let row methodName slope error (df: float) (struct (low, high)) =
    {| Method = methodName; Slope = slope; Error = error; Degrees = df; Lower = low; Upper = high |}

// Column 0 is the intercept. Column 1 gives the change in score per year.
let usual = line.GetCoefficientTest(1)

let rows =
    [
        row "Usual" usual.Estimate usual.StandardError usual.DegreesOfFreedom (usual.GetConfidenceInterval(0.95))
        for method in [ ErrorMethod.UnequalVariance(); ErrorMethod.Groups schools ] do
            let test = line.WithErrors(method).GetCoefficientTest(1)
            let df = float test.DegreesOfFreedom.Value
            row test.Method test.Estimate test.StandardError df (test.GetConfidenceInterval(0.95))
    ]

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteTable(
        rows,
        ContentColumn("Method", _.Method),
        ContentColumn("Slope", _.Slope),
        ContentColumn("Std. error", _.Error),
        ContentColumn("df", _.Degrees),
        ContentColumn("Lower 95%", _.Lower),
        ContentColumn("Upper 95%", _.Upper)
    )
