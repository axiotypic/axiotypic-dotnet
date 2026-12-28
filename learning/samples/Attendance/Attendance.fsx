#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.Globalization
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture
let hours = Col.Named<float>("hours")
let site = Col.Named<string>("site")
let score = Col.Named<float>("score")

let visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 0.; 2.; 0.; 2.; nan |], name = "hours"),
        ReadOnlySeries.Create([| " A "; " B "; "B"; "A"; "A" |], name = "site"),
        ReadOnlySeries.Create([| 5.; 8.; 6.; 7.; 6. |], name = "score")
    )

let features =
    Features.Combine(hours.ImputeMean().Standardize(), site.Trim().Treatment(reference = "A", levels = [| "A"; "B" |]))

let plan = features.Then(Regressors.Ridge(penalty = 1.))

// Keep the first four visits for training. Only case 005 belongs to test fold 0.
let split = Splits.FromAssignments([| -1; -1; -1; -1; 0 |])
let rmse = RegressionMetric(fun y p -> Metrics.RootMeanSquaredError(y, p))
let report = FrameValidation.CrossValidate(plan, visits, score, split, rmse)
printfn "Case 005 prediction %.2f" report.Predictions[4]
printfn "Root mean squared error %.2f" report.PooledScore

// Fit on the same four visits and predict without a score column.
let fitted = plan.Fit(visits.SliceRows(0, 4), target = score)

let next =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| " B " |], name = "site"),
        ReadOnlySeries.Create([| 2. |], name = "hours")
    )

printfn "Two hours at site B %.2f" (fitted.Predict(next)[0])
