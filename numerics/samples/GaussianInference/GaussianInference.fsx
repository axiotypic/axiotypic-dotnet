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

let x = Series.Create([| -1.; 0.; 1. |], name = "x")
let y = Series.Create([| 2.; 3.; 6. |], name = "score")
let spec = Gaussian(y).On(Intercept + Effect x, offset = Offset.Fixed([| 1.; -1.; 2. |]))
let fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow()

// Encode the new row with the training schema, and give its offset.
let frame = DataFrame()
frame.Add(Series.Create([| 2. |], name = "x"))
let rows = fit.Schema.Transform frame
let offset = Offset.Fixed([| 0. |])
let prediction = fit.PredictMean(rows, offset)[0]
let mean = fit.GetConfidenceIntervals(rows, offset, level = 0.95)[0]
let observation = fit.GetPredictionIntervals(rows, offset, level = 0.95)[0]

// Could the slope be 1, or 0?
let term = fit.Schema.Term "x"
let contrast = Contrast.ForTerm term
let estimate = fit.Estimate(contrast)[0]
let struct (lower, upper) = estimate.GetConfidenceInterval(level = 0.95)
let test = fit.TTest(contrast.EqualTo(ReadOnlySpan [| 1. |]))
let joint = fit.WaldTest(contrast.EqualTo())
let reduced = GeneralizedLinearModel.FitGaussian(spec.Without term).GetFitOrThrow()
let comparison = fit.CompareNested reduced

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Mean score at x = 2: {prediction:F2}"
    page.WriteLineFormat $"95%% interval for the mean: {mean.Lower:F2} to {mean.Upper:F2}"
    page.WriteLineFormat $"95%% interval for a new score: {observation.Lower:F2} to {observation.Upper:F2}"
    page.WriteLineFormat $"Slope: {estimate.Estimate:F2}, 95%% interval {lower:F2} to {upper:F2}"
    page.WriteLineFormat $"Is the slope 1? t = {test.Statistic:F3}, p = {test.PValue:F3}"
    page.WriteLineFormat
        $"Is the slope 0? Wald F = {joint.Statistic:F3}, nested F = {comparison.Statistic:F3}, p = {comparison.PValue:F3}"
