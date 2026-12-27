#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open Axiotypic.Numerics
open Axiotypic.Modeling
open Axiotypic.Numerics.Regression
open type Axiotypic.Modeling.Formulas.SeriesFormula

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

for name, spec in [ "Builder", built; "Series", direct; "Frame", named ] do
    let full = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow()
    let group = full.Schema.Term("g")
    let reduced = GeneralizedLinearModel.Fit(spec.Without(group)).GetFitOrThrow()
    printfn "%s" name
    printfn "Deviance %.12f" full.Deviance
    printfn "Score statistic %.12f" (ScoreTest.Compare(reduced, spec).Statistic)
    printfn "Likelihood ratio %.12f" (LikelihoodRatioTest.Compare(reduced, full).Statistic)
    printfn "Last fitted count %.12f" full.FittedValues[7]
    printfn "Last leverage %.12f" full.Leverage[7]

    // Small runs illustrate what happens when a resampled fit fails.
    let bootstrap = ParametricBootstrapTest.Compare(reduced, full, replicates = 32, seed = 173UL)
    printfn "Bootstrap statistic %.12f" bootstrap.Statistic
    printfn
        "Bootstrap runs %d failed %d extreme %d p %.12f"
        bootstrap.Replicates.Count
        bootstrap.Failed
        bootstrap.Extreme
        bootstrap.PValue
    let pairs =
        PairsBootstrap.ConfidenceIntervals(full, replicates = 64, seed = 173UL, contrast = Contrast.ForTerm(group))
    printfn "Pairs runs %d failed %d" pairs.Replicates.Count pairs.Failed
    printfn "Log rate ratio %.12f lower limit %.12f" pairs.Intervals[0].Estimate pairs.Intervals[0].Lower

// Two groups with equal exposure and 12 independent observations each.
let counts =
    Series.Create([| 2; 1; 3; 4; 2; 1; 5; 2; 3; 4; 2; 1; 4; 5; 3; 6; 4; 3; 2; 7; 5; 4; 3; 6 |], name = "events")
let treated = Series.Create(Array.init 24 (fun i -> if i < 12 then 0. else 1.), name = "treated")
let rates = GeneralizedLinearModel.FitPoisson(Poisson(counts).On(Intercept + Effect treated)).GetFitOrThrow()
let effect = Contrast.ForTerm(rates.Schema.Term("treated"))
let intervals = PairsBootstrap.ConfidenceIntervals(rates, replicates = 1999, seed = 173UL, contrast = effect)
if intervals.Failed <> 0 then failwithf "%d failed pairs refits" intervals.Failed
let interval = intervals.Intervals[0]
printfn "Equal exposure log rate ratio %.12f" interval.Estimate
printfn "95%% pairs interval %.12f %.12f" interval.Lower interval.Upper
