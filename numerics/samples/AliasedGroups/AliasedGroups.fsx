#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression

// An intercept and a column for every group. The intercept is the sum of the other two columns.
let design =
    DesignMatrixBuilder()
        .Intercept()
        .Continuous("A", ReadOnlySpan [| 1.; 1.; 0.; 0.; 0. |])
        .Continuous("B", ReadOnlySpan [| 0.; 0.; 1.; 1.; 1. |])
        .Build()

let spec = RegressionSpec(design, Response.Gaussian([| 1.; 3.; 4.; 6.; 8. |]), Link.Identity)
let fit = GeneralizedLinearModel.FitEstimable(spec).GetFitOrThrow()
let single = fit.DesignRank.IsEstimable(Contrast.ForColumn design.Schema.Columns[1])

// Group B averages 6 and A averages 2.
let gap = Contrast.Linear(design.Schema, ReadOnlySpan [| 0.; -1.; 1. |], "B - A")

do
    use page = new ConsoleContentWriter(Console.Out)
    page.Write fit
    page.WriteLineFormat $"Column that repeats others: {fit.DesignRank.AliasedColumns[0].DisplayName}"
    page.WriteLineFormat $"Does the coefficient of A have one value? {single}"

    if fit.DesignRank.IsEstimable gap then
        let estimate = fit.Estimate(gap)[0]
        page.WriteLineFormat $"B less A: {estimate.Estimate:F2}"
