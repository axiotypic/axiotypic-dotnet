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

// Two groups with equal exposure and 12 independent counts each.
let values = [| 2; 1; 3; 4; 2; 1; 5; 2; 3; 4; 2; 1; 4; 5; 3; 6; 4; 3; 2; 7; 5; 4; 3; 6 |]
let counts = Series.Create(values, name = "events")
let treated = Series.Create(Array.init 24 (fun i -> if i < 12 then 0. else 1.), name = "treated")
let spec = Poisson(counts).On(Intercept + Effect treated)
let rates = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow()
let group = rates.Schema.Term "treated"

// Simulate counts from the model without the group, and refit both models to them. The suffix UL gives the seed its type.
let reduced = GeneralizedLinearModel.Fit(spec.Without group).GetFitOrThrow()
let test = ParametricBootstrapTest.Compare(reduced, rates, replicates = 999, seed = 17UL)

// Draw whole rows with replacement, and refit the model to each sample.
let effect = Contrast.ForTerm group
let pairs = PairsBootstrap.ConfidenceIntervals(rates, 1999, 173UL, contrast = effect)
let interval = pairs.Intervals[0]

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat
        $"Nested test: statistic {test.Statistic:F3}, p = {test.PValue:F3}, {test.Failed} failed repeats"
    page.WriteLineFormat
        $"Log rate ratio: {interval.Estimate:F3}, 95%% interval {interval.Lower:F3} to {interval.Upper:F3}"
    page.WriteLineFormat $"Failed refits: {pairs.Failed}"
