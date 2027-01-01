// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module AttendanceStudy

open Axiotypic.DataFrames
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Modeling
open Axiotypic.Statistics

let visits () =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 0.; 2.; 0.; 2.; nan |], "hours"),
        ReadOnlySeries.Create([| " A "; " B "; "B"; "A"; "A" |], "site"),
        ReadOnlySeries.Create([| 5.; 8.; 6.; 7.; 6. |], "score")
    )

// SavedAttendance and ScoreBatches learn the site levels and fit the model on all five visits.
let fitRidge () =
    let features =
        Features.Combine(
            Col.Named<float>("hours").ImputeMean().Standardize(),
            Col.Named<string>("site").Trim().Treatment(reference = "A")
        )

    features.Then(Regressors.Ridge(penalty = 1.)).Fit(visits (), Col.Named<float>("score"))
