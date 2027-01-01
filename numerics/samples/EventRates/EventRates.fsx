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

// Some counts cover twice as much time as others.
let events = Series.Create([| 0; 2; 4; 3; 1; 5; 7; 10 |], name = "events")
let x = Series.Create([| -1.; 0.; 1.; 2.; -1.; 0.; 1.; 2. |], name = "x")
let g = Series.Create([| 0.; 0.; 0.; 0.; 1.; 1.; 1.; 1. |], name = "g")
let time = Offset.LogExposure([| 1.; 2.; 1.; 1.; 1.; 2.; 2.; 1. |])
let spec = Poisson(events).On(Intercept + Effect x + Effect g, offset = time)
let fit = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow()
let rateRatio = exp fit.Coefficients[2]

// Three tests of the same question: do the two groups have the same rate?
let group = spec.Design.Schema.Term "g"
let reduced = GeneralizedLinearModel.Fit(spec.Without group).GetFitOrThrow()
let score = ScoreTest.Compare(reduced, spec)
let ratio = LikelihoodRatioTest.Compare(reduced, fit)
let wald = fit.WaldTest(Contrast.ForTerm(group).EqualTo())

let tests =
    [
        "Score", score.Statistic, score.PValue
        "Likelihood ratio", ratio.Statistic, ratio.PValue
        "Wald", wald.Statistic, wald.PValue
    ]

do
    use page = new ConsoleContentWriter(Console.Out)
    page.Write fit
    page.WriteLineFormat $"Rate in group 1 divided by the rate in group 0, at the same x: {rateRatio:F3}"
    page.WriteTable(
        tests,
        ContentColumn("Test", (fun (name, _, _) -> name)),
        ContentColumn("Statistic", (fun (_, statistic, _) -> statistic)),
        ContentColumn("p-value", (fun (_, _, p) -> p))
    )
