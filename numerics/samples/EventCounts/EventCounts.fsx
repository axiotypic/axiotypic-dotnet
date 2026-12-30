#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let show (values: float array) = String.Join(", ", [ for value in values -> $"{value:F2}" ])

// The second observation lasted twice as long as the others.
let events = Series.Create([| 0; 2; 4 |], name = "events")
let hours = Series.Create([| 1.; 2.; 1. |], name = "hours")
let x = Series.Create([| -1.; 0.; 1. |], name = "x")
let counts = Poisson(events).On(Intercept + Effect x, offset = Offset.LogExposure hours)

// We supply the coefficients: a rate of three events per hour that does not change with x.
let coefficients = counts.Design.Schema.BindCoefficients(ReadOnlySpan [| log 3.; 0. |])
printfn $"Expected counts: {show (counts.PredictMean coefficients)}"

// The same model over names takes the exposure from a column.
let formula =
    Formula
        .Poisson("events")
        .On(Formula.Intercept + Formula.Continuous<float>("x"), offset = Formula.LogExposure("hours"))

let frame = DataFrame()
frame.Add events
frame.Add hours
frame.Add x
let bound = formula.Bind frame
let same = bound.PredictMean(bound.Design.Schema.BindCoefficients(ReadOnlySpan [| log 3.; 0. |]))
printfn $"By name: {show same}"

// An exposure of one gives the rate.
let later = DataFrame()
later.Add(Series.Create([| 0. |], name = "x"))
let rows = counts.Design.Schema.Transform later
let rate = counts.PredictMean(rows, coefficients, Offset.LogExposure([| 1. |]))
printfn $"Rate per hour: {show rate}"
