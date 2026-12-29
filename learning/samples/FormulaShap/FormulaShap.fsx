#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

#load "../AgeAndGroup.fs"

open System.Globalization
open Axiotypic.MachineLearning.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture
let fit = GeneralizedLinearModel.FitBinomial(AgeAndGroup.spec, tolerance = 1e-13).GetFitOrThrow()
let result = FormulaShap.Exact(fit, AgeAndGroup.reference, AgeAndGroup.queries, PredictionScale.Probability)

// The reference mean plus the two contributions gives the prediction for each row.
let ages = AgeAndGroup.queries.Column(Col.Named<float>("age"))
let groups = AgeAndGroup.queries.Column(Col.Named<string>("group"))

for row in 0 .. result.Predictions.Length - 1 do
    printfn "Age %g, group %s" ages[row] groups[row]
    printfn "Reference mean %.2f%%" (100. * result.BaseValues[row])
    let changes = result.GetValues(row)
    for i in 0 .. changes.Length - 1 do
        printfn "%s %+.2f percentage points" result.InputNames[i] (100. * changes[i])

    printfn "Prediction %.2f%%" (100. * result.Predictions[row])

System.Console.Write(result)
