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

let score = Series.Create([| 0.; 1.; 2.; 2.; 3.; 4.; 4.; 5.; 6.; 6.; 7.; 8. |], name = "score")
let ids = Array.init 12 (fun i -> 1 + i / 3)
let school = Series.Create(ids, name = "school", categories = CategorySet<int>([| 1; 2; 3; 4 |]))
let spec = Gaussian(score).On(Intercept + Varying(Intercept, school))

// The fit chooses a factorization, unless you do.
let chosen = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow()
let sparse = GeneralizedLinearMixedModel.Fit(spec, factorization = MixedModelFactorization.Sparse).GetFitOrThrow()
let dense = GeneralizedLinearMixedModel.Fit(spec, factorization = MixedModelFactorization.Dense).GetFitOrThrow()

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Chosen: {chosen.Factorization}"

    for fit in [ sparse; dense ] do
        page.WriteLineFormat $"{fit.Factorization}: log likelihood {fit.LogLikelihood:F3}, singular {fit.IsSingular}"
