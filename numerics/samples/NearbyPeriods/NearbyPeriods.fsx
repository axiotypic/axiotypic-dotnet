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

let ages = Series.Create([| -3.; -1.; 0.; 2.; 5.; 1.; -2.; 4.; 3.; -4. |], name = "age")
let scores = Series.Create([| -2.; 1.; 3.; 6.; 14.; 2.; -4.; 9.; 11.; -9. |], name = "score")
let line = GeneralizedLinearModel.FitGaussian(Gaussian(scores).On(Intercept + Effect ages)).GetFitOrThrow()

// Suppose that each row is a month. The sequence checks that none is out of order, skipped or repeated.
let dates = Array.init 10 (fun i -> DateTime(2024, 1, 1).AddMonths i)
let months = PeriodSequence.Create(ReadOnlySpan dates, ResamplingFrequency.Monthly)

let drift = line.WithErrors(ErrorMethod.NearbyPeriods months).GetCoefficientTest 1
let struct (lower, upper) = drift.GetConfidenceInterval(level = 0.95)

// Draw runs of three neighboring months instead, and refit the line to each sample.
let blocks = BlockBootstrap.ConfidenceIntervals(line, months, blockLength = 3, replicates = 1999, seed = 236UL)
let slope = blocks.Intervals[1]

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Method: {drift.Method}, {drift.DegreesOfFreedom} degree of freedom"
    page.WriteLineFormat $"Slope: {drift.Estimate:F3}, 95%% interval {lower:F2} to {upper:F2}"
    page.WriteLineFormat
        $"Blocks: {blocks.Method}, {blocks.Failed} failed refits, 95%% interval {slope.Lower:F2} to {slope.Upper:F2}"
