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

// Three pupils in each of four schools. Each school can have its own starting level. The categories make the school
// numbers identify groups.
let score = Series.Create([| 0.; 1.; 2.; 2.; 3.; 4.; 4.; 5.; 6.; 6.; 7.; 8. |], name = "score")
let ids = Array.init 12 (fun i -> 1 + i / 3)
let school = Series.Create(ids, name = "school", categories = CategorySet<int>([| 1; 2; 3; 4 |]))
let spec = Gaussian(score).On(Intercept + Varying(Intercept, school))
let fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow()
let schools = fit.Varying[0]
let variance = schools.Covariance[ReadOnlySpan<nativeint> [| 0n; 0n |]]
let deviation = schools.Modes[ReadOnlySpan<nativeint> [| 0n; 0n |]]
let error = schools.ModeErrors[ReadOnlySpan<nativeint> [| 0n; 0n |]]

// Predict for one pupil of school 4 and two of school 1.
let subset = spec.SelectRows(ReadOnlySpan [| 9; 1; 0 |])
let local = subset.Varying[0]
let mapped = schools.ForRows(local.Design, local.Groups)
let known = fit.PredictMean(subset.Design, ReadOnlySpan [| mapped |])
let shared = fit.PredictPopulationMean subset.Design

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Mean of the population: {fit.Coefficients[0]:F2}"
    page.WriteLineFormat $"Variance between schools: {variance:F2}, within schools: {fit.Dispersion:F2}"
    page.WriteLineFormat $"Deviation of school 1: {deviation:F2}, with an error of {error:F2}"
    page.WriteLineFormat $"Fitted mean of school 1: {fit.FittedValues[0]:F2}"
    page.WriteLineFormat $"With the school: {known[0]:F2}, {known[1]:F2}, {known[2]:F2}"
    page.WriteLineFormat $"Without it: {shared[0]:F2}, {shared[1]:F2}, {shared[2]:F2}"
