#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

// The mean number of points is 3 in team A, 6 in B and 9 in C.
let points = Series.Create([| 2.; 4.; 5.; 7.; 8.; 10. |], name = "points")
let levels = CategorySet<string>([| "A"; "B"; "C" |])
let team = Series.Create([| "A"; "A"; "B"; "B"; "C"; "C" |], name = "team", categories = levels)

let fromA = Gaussian(points).On(Intercept + Effect team)
let fromB = Gaussian(points).On(Intercept + Categorical(team, Coding.Treatment "B"))
let fromMean = Gaussian(points).On(Intercept + Categorical(team, Coding.Sum()))
let each = Gaussian(points).On(Categorical(team, Coding.Indicators()))

let show name (spec: RegressionSpec) (coefficients: float array) =
    let schema = spec.Design.Schema
    let means = spec.PredictMean(schema.BindCoefficients(ReadOnlySpan coefficients))
    printfn "%s: %s" name (String.Join(", ", schema.Columns))
    printfn "  Fitted values: %s" (String.Join(", ", means))

// These are the least squares coefficients of each model. All four give the mean of the team in every row.
show "fromA" fromA [| 3.; 3.; 6. |]
show "fromB" fromB [| 6.; -3.; 3. |]
show "fromMean" fromMean [| 6.; -3.; 0. |]
show "each" each [| 3.; 6.; 9. |]
