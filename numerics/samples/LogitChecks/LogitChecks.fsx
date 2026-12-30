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

// Each of three groups makes ten attempts at each of three ages.
let age = Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age")
let levels = CategorySet<string>([| "A"; "B"; "C" |])
let group = Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group", categories = levels)
let hits = Series.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "hits")
let counts = Binomial(hits, 10).On(Intercept + Continuous(age, Center.Mean) * Effect group)
let fit = GeneralizedLinearModel.FitBinomial(counts).GetFitOrThrow()
let check = LogitDiagnostics fit
let first = check.Rows[0]
let residual = first.StandardizedPearson.Value

// Expected successes in five trials instead of ten.
let predictions = check.Predict(counts.Design, ReadOnlySpan(Array.create 9 5))

// Compare observed and expected successes in five intervals of the predicted probability.
let calibration = Calibration.FixedBins(fit, 5)

// Leave out the first row, by one scoring step and by a new fit. Without a success, there are no changes to read.
let deletions = [ CaseDeletion.OneStep(fit, 0); CaseDeletion.Refit(fit, 0) ]

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Area under the ROC curve: {check.Association.Auc:F3}"
    page.WriteLineFormat $"First row: leverage {first.Leverage:F3}, standardized Pearson residual {residual:F3}"
    page.WriteLineFormat $"Expected successes of row 0 in five trials: {predictions[0].Expected:F2}"
    page.WriteTable(
        [
            for bin in calibration.Bins do
                if bin.Trials > 0L then bin
        ],
        ContentColumn("From", (fun bin -> bin.Lower)),
        ContentColumn("To", (fun bin -> bin.Upper)),
        ContentColumn("Trials", (fun bin -> bin.Trials)),
        ContentColumn("Observed", (fun bin -> bin.Observed)),
        ContentColumn("Fitted", (fun bin -> $"{bin.Fitted:F2}")),
        ContentColumn("Midpoint", (fun bin -> $"{bin.Midpoint:F2}"))
    )
    page.WriteLineFormat
        $"Discrepancy: fitted {calibration.FittedDiscrepancy:F3}, midpoint {calibration.MidpointDiscrepancy:F3}"

    for deletion in deletions do
        let method = if deletion.IsOneStep then "One step" else "Refit"

        if deletion.Status = FitStatus.Success then
            page.WriteLineFormat $"{method}: the coefficient of age changes by {deletion.CoefficientChanges[1]:F5}"
        else
            page.WriteLineFormat $"{method}: {deletion.Status}"
