#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.IO
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression

// Site a had two visits in 4 hours, and site b had nine in 3 hours.
let fitAndSave path =
    let records = DataFrame()
    records.Add(Series.Create([| "a"; "b" |], name = "site", categories = CategorySet<string>([| "a"; "b" |])))
    records.Add(Series.Create([| 4; 3 |], name = "hours"))
    records.Add(Series.Create([| 2; 9 |], name = "events"))
    let terms = Formula.Intercept + Formula.Categorical<string>("site")
    let visits = Formula.Poisson("events").On(terms, offset = Formula.LogExposure<int>("hours"))
    let fit = GeneralizedLinearModel.Fit(visits.Bind records).GetFitOrThrow()
    use file = File.Create path
    fit.ToPredictor().Save file

let load path =
    use file = File.OpenRead path
    RegressionPredictor.Load file

// Other models have the same interface.
let score (model: IFramePredictor) (frame: IReadOnlyDataFrame) = model.Predict frame

let show (values: float array) = String.Join(", ", [ for value in values -> $"{value:F2}" ])

let folder = Directory.CreateTempSubdirectory()

try
    let path = Path.Combine(folder.FullName, "visits.predictor")
    fitAndSave path

    // From here on, a program needs only Axiotypic.Statistics.Modeling.
    let predictor = load path

    let days =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| "b"; "a" |], name = "site"),
            ReadOnlySeries.Create([| 2; 10 |], name = "hours")
        )

    printfn $"Scale: {predictor.DefaultScale}"
    printfn $"Visits: {show (score predictor days)}"
    printfn $"Visits per hour: {show (predictor.Predict(days, PredictionScale.Rate))}"
    let intervals = predictor.PredictIntervals(days, level = 0.9)
    let limits = [ for i in 0 .. intervals.RowCount - 1 -> $"{intervals.Lower[i]:F2} to {intervals.Upper[i]:F2}" ]
    printfn $"""{intervals.Kind} intervals: {String.Join(", ", limits)}"""
    printfn $"Training data in the file: {predictor.TrainingData}"
finally
    folder.Delete(recursive = true)
