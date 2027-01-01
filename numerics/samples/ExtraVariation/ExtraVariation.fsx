#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression

// Four counts of visits in each of two groups.
let groups =
    DesignMatrixBuilder().Intercept().Continuous("group", ReadOnlySpan [| 0.; 0.; 0.; 0.; 1.; 1.; 1.; 1. |]).Build()

let counts = Response.Poisson(ReadOnlySpan [| 12; 31; 18; 7; 25; 48; 19; 36 |])
let visits = GlmSpec.Create(groups, counts, MeanLink.Log, VarianceLaw.Poisson)
let model = Glm.Fit(visits).GetFitOrThrow()
let strict = model.WithDispersion(Dispersion.Fixed 1.)

// Estimate how much more the counts vary, and allow for it.
let scaled = model.WithDispersion(Dispersion.Pearson)
let interval = scaled.GetConfidenceIntervals(groups)[0]

// The same question as a comparison of two models.
let smaller = Glm.Fit(visits.Without(groups.Schema.Term "group")).GetFitOrThrow()
let comparison = scaled.Compare smaller
let first, second = comparison.NumeratorDegreesOfFreedom, comparison.DenominatorDegreesOfFreedom.Value

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Poisson variance: p = {strict.GetCoefficientTest(1).PValue:F5}"
    page.WriteLineFormat $"Dispersion {scaled.Dispersion:F2}: p = {scaled.GetCoefficientTest(1).PValue:F2}"
    page.WriteLineFormat $"First group: a mean of {interval.Mean:F1}, from {interval.Lower:F1} to {interval.Upper:F1}"
    page.WriteLineFormat
        $"Comparison of models: F = {comparison.Statistic:F2} on {first} and {second} df, p = {comparison.PValue:F2}"
