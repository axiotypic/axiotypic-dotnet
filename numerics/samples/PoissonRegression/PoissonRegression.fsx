#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

// Counts come from observation periods of different lengths. Model the rate per unit of time.
let events = Series.Create([| 0; 2; 4; 3; 1; 5; 7; 10 |], name = "events")
let x = Series.Create([| -1.; 0.; 1.; 2.; -1.; 0.; 1.; 2. |], name = "x")
let g = Series.Create([| 0.; 0.; 0.; 0.; 1.; 1.; 1.; 1. |], name = "g")
let time = Series.Create([| 1.; 2.; 1.; 1.; 1.; 2.; 2.; 1. |], name = "time")
let offset = Offset.LogExposure(time)
let design = DesignMatrixBuilder().Intercept().Continuous(x).Continuous(g).Build()
let built = RegressionSpec(design, Response.Poisson(events), Link.Log, offset)
let direct = Poisson(events).On(Intercept + Effect x + Effect g, offset = offset)
let frame = DataFrame()
frame.Add events
frame.Add x
frame.Add g
frame.Add time
let terms = Formula.Intercept + Formula.Continuous<float>("x") + Formula.Continuous<float>("g")
let named = Formula.Poisson("events").On(terms, offset = Formula.LogExposure("time")).Bind(frame)

let results =
    [
        for name, spec in [ "Builder", built; "Series", direct; "Frame", named ] do
            let full = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow()
            let reduced = GeneralizedLinearModel.Fit(spec.Without(full.Schema.Term("g"))).GetFitOrThrow()
            let score = ScoreTest.Compare(reduced, spec)
            let ratio = LikelihoodRatioTest.Compare(reduced, full)
            {| Name = name; Full = full; Reduced = reduced; Score = score; Ratio = ratio |}
    ]

// Small runs illustrate what happens when a resampled fit fails.
let fit = results[0].Full
let group = Contrast.ForTerm(fit.Schema.Term("g"))
let bootstrap = ParametricBootstrapTest.Compare(results[0].Reduced, fit, replicates = 32, seed = 173UL)
let pairs = PairsBootstrap.ConfidenceIntervals(fit, replicates = 64, seed = 173UL, contrast = group)
let sparse = pairs.Intervals[0]

// Two groups with equal exposure and 12 independent observations each.
let counts =
    Series.Create([| 2; 1; 3; 4; 2; 1; 5; 2; 3; 4; 2; 1; 4; 5; 3; 6; 4; 3; 2; 7; 5; 4; 3; 6 |], name = "events")
let treated = Series.Create(Array.init 24 (fun i -> if i < 12 then 0. else 1.), name = "treated")
let rates = GeneralizedLinearModel.FitPoisson(Poisson(counts).On(Intercept + Effect treated)).GetFitOrThrow()
let effect = Contrast.ForTerm(rates.Schema.Term("treated"))
let intervals = PairsBootstrap.ConfidenceIntervals(rates, replicates = 1999, seed = 173UL, contrast = effect)
if intervals.Failed <> 0 then failwithf "%d failed pairs refits" intervals.Failed
let interval = intervals.Intervals[0]

do
    use page = new ConsoleContentWriter(Console.Out)
    page.Write fit
    page.WriteHeading(1, "Do the rates differ between the groups?")
    page.WriteTable(
        results,
        ContentColumn("Model", _.Name),
        ContentColumn("Deviance", _.Full.Deviance),
        ContentColumn("Score statistic", _.Score.Statistic),
        ContentColumn("Likelihood ratio", _.Ratio.Statistic),
        ContentColumn("Last fitted count", _.Full.FittedValues[7]),
        ContentColumn("Last leverage", _.Full.Leverage[7])
    )
    page.WriteHeading(1, "Small runs in which a fit can fail")
    page.WriteLineFormat
        $"The parametric bootstrap made {bootstrap.Replicates.Count} runs. {bootstrap.Failed} failed, and {bootstrap.Extreme} had a likelihood ratio of {bootstrap.Statistic:F3} or more."
    page.WriteLineFormat $"The p-value is {bootstrap.PValue:F4}."
    page.WriteLineFormat $"The pairs bootstrap made {pairs.Replicates.Count} runs. {pairs.Failed} failed."
    page.WriteLineFormat $"The log rate ratio is {sparse.Estimate:F3}, with a lower limit of {sparse.Lower:F3}."
    page.WriteHeading(1, "Two groups with equal exposure")
    page.WriteLineFormat
        $"The log rate ratio is {interval.Estimate:F3}. The 95%% pairs interval is {interval.Lower:F3} to {interval.Upper:F3}."
