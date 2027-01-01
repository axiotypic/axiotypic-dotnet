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

// One copy of the plan has nine pupils.
let scores = [| 40.; 50.; 60.; 40.; 50.; 60.; 40.; 50.; 60. |]
let lessons = [| 1.; 1.; 1.; 0.; 0.; 0.; 0.; 0.; 0. |]
let means = Array.map2 (fun score lesson -> 20. + 0.6 * score + 5. * lesson) scores lessons

let earlier = Series.Create(scores, name = "earlier")
let lesson = Series.Create(lessons, name = "lesson")
let plan = Gaussian(Series.Create(means, name = "score")).On(Intercept + Effect earlier + Effect lesson)

let planned = PlannedTermTest.Create(plan, plan.Design.Schema.Term "lesson", standardDeviation = 8.0)
let power = planned.GetPower 5
let copies = planned.FindSize(0.8).Size
let result = planned.GetResult 11

// The means can also come from coefficients. These numbers are only a placeholder with one value for each pupil.
let blank = Series.Create(Array.zeroCreate<float> 9, name = "score")
let rows = Gaussian(blank).On(Intercept + Effect earlier + Effect lesson)
let coefficients = rows.Design.Schema.BindCoefficients(ReadOnlySpan [| 20.; 0.6; 5. |])
let fromCoefficients = rows.WithResponse(Response.Gaussian(rows.PredictMean coefficients))
let same = PlannedTermTest.Create(fromCoefficients, rows.Design.Schema.Term "lesson", standardDeviation = 8.0)
let samePower = same.GetPower 11

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Power with 45 pupils: {power:F3}"
    page.WriteLineFormat $"Copies for a power of 0.8: {copies}"
    page.WriteLineFormat $"Power with 99 pupils: {result.Power:F3}"
    page.WriteLineFormat $"Share that the lesson explains: {result.ExplainedShare:F3}"
    page.WriteLineFormat $"Power from the coefficients: {samePower:F3}"
