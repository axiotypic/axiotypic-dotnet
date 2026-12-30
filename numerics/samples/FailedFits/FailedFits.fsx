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

let x = Series.Create([| -1.; 0.; 1.; 2. |], name = "x")
let twice = Series.Create([| -2.; 0.; 2.; 4. |], name = "twice")
let score = Series.Create([| 2.; 3.; 6.; 7. |], name = "score")
let unknown = Series.Create([| 2.; nan; 6.; 7. |], name = "score")
let passed = Series.Create([| 0; 0; 1; 1 |], name = "passed")

// The last case covers an empty result, or any reason that you have left out.
let explain (spec: RegressionSpec) =
    match GeneralizedLinearModel.Fit(spec).Value with
    | :? RegressionFit as fit -> $"{fit.Rank} coefficients"
    | :? MissingData as missing -> $"Missing input values: {missing.Observations.Count}"
    | :? RankDeficient as deficient ->
        match Option.ofObj deficient.AliasedColumn with
        | Some column -> $"'{column.DisplayName}' repeats the columns before it"
        | None -> "The columns are linearly dependent, or there are too few rows"
    | :? Separated -> "There is no finite estimate"
    | :? NotConverged as stopped -> $"The solver stopped after {stopped.Iterations} iterations"
    | _ -> "The result is empty"

let describe (fit: RegressionFit) =
    match fit with
    | :? GaussianFit as gaussian -> $"Residual variance {gaussian.ResidualVariance:F2}"
    | :? BinomialFit as binomial -> $"First coefficient on the log odds scale {binomial.Coefficients[0]:F2}"
    | :? PoissonFit as poisson -> $"First coefficient on the log count scale {poisson.Coefficients[0]:F2}"
    | other -> failwith $"Unknown fit {other}"

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLine(explain (Gaussian(score).On(Intercept + Effect x)))
    page.WriteLine(explain (Gaussian(unknown).On(Intercept + Effect x)))
    page.WriteLine(explain (Gaussian(score).On(Intercept + Effect x + Effect twice)))
    page.WriteLine(explain (Bernoulli(passed).On(Intercept + Effect x)))

    // Above, everyone below x = 0.5 failed and everyone above it passed. Here one person below it passed and one above it
    // failed.
    let mixed = Series.Create([| 0; 1; 0; 1 |], name = "passed")
    page.WriteLine(describe (GeneralizedLinearModel.Fit(Bernoulli(mixed).On(Intercept + Effect x)).GetFitOrThrow()))
