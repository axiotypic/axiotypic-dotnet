#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

#load "../AgeAndGroup.fs"

open System
open Axiotypic.Content
open Axiotypic.MachineLearning.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression

let fit = GeneralizedLinearModel.FitBinomial(AgeAndGroup.spec, tolerance = 1e-13).GetFitOrThrow()
let result = FormulaShap.Exact(fit, AgeAndGroup.reference, AgeAndGroup.queries, PredictionScale.Probability)

// The reference mean plus the two contributions gives the prediction for each row.
let ages = AgeAndGroup.queries.Column(Col.Named<float>("age"))
let groups = AgeAndGroup.queries.Column(Col.Named<string>("group"))

do
    use page = new ConsoleContentWriter(Console.Out)
    for row in 0 .. result.Predictions.Length - 1 do
        page.WriteHeading(1, page.Options.Format $"Age {ages[row]}, group {groups[row]}")
        page.WriteLineFormat $"The reference mean is {100. * result.BaseValues[row]:F2}%%."
        page.WriteLineFormat $"The prediction is {100. * result.Predictions[row]:F2}%%."
        page.WriteTable(
            [ for i in 0 .. result.InputNames.Length - 1 -> result.InputNames[i], 100. * result.GetValues(row)[i] ],
            ContentColumn("Input", fun (input, _) -> input),
            ContentColumn(
                "Contribution (percentage points)",
                (fun (_, contribution) -> contribution),
                Format = "+0.00;-0.00;0.00"
            )
        )
    page.WriteHeading(1, "Both predictions")
    page.Write result
