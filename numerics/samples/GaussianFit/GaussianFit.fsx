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

// Each score includes a known adjustment. Fit a line to the scores after allowing for it.
let x = Series.Create([| -1.; 0.; 1. |], name = "x")
let y = Series.Create([| 2.; 3.; 6. |], name = "score")
let shifts = Offset.Fixed([| 1.; -1.; 2. |])
let spec = Gaussian(y).On(Intercept + Effect x, offset = shifts)
let fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow()
let slopeVariance = fit.Covariance[ReadOnlySpan<nativeint> [| 1n; 1n |]]

// The formula decides whether there is an intercept.
let x3 = Series.Create([| 1.; 2.; 3. |], name = "x")
let y3 = Series.Create([| 3.; 4.; 5. |], name = "y")
let line = GeneralizedLinearModel.FitGaussian(Gaussian(y3).On(Intercept + Effect x3)).GetFitOrThrow()
let throughZero = GeneralizedLinearModel.FitGaussian(Gaussian(y3).On(Effect x3)).GetFitOrThrow()

let ages = Series.Create([| -3.; -1.; 0.; 2.; 5.; 1.; -2.; 4.; 3.; -4. |], name = "age")
let scores = Series.Create([| -2.; 1.; 3.; 6.; 14.; 2.; -4.; 9.; 11.; -9. |], name = "score")
let result = GeneralizedLinearModel.FitGaussian(Gaussian(scores).On(Intercept + Effect ages))

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Intercept {fit.Coefficients[0]:F2}, slope {fit.Coefficients[1]:F2}"
    page.WriteLineFormat $"Variance of the slope {slopeVariance:F2}, of the noise {fit.ResidualVariance:F2}"
    page.WriteLineFormat
        $"Slope with an intercept {line.Coefficients[1]:F2}, without one {throughZero.Coefficients[0]:F2}"

    // Print a result directly.
    page.WriteHeading(1, "Scores by age")
    page.Write result

    // Change the digits.
    page.WriteHeading(1, "With four digits")
    let text = TextContentWriter.Render(result, ContentOptions(MaxDigits = 4))
    let lines = text.Split '\n'
    page.WriteLine(lines[4].TrimEnd())
