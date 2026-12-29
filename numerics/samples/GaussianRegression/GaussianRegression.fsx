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

// Each score includes a known shift. Fit a line to the scores after allowing for those shifts.
let x = Series.Create([| -1.; 0.; 1. |], name = "x")
let y = Series.Create([| 2.; 3.; 6. |], name = "score")
let shifts = Series.Create([| 1.; -1.; 2. |], name = "baseline")
let spec = Gaussian(y).On(Intercept + Effect x, Link.Identity, Offset.Fixed(shifts))
let fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow()
let slope = fit.Schema.Term("x")
let change = Contrast.ForTerm(slope).EqualTo()
let reduced = GeneralizedLinearModel.FitGaussian(spec.Without(slope)).GetFitOrThrow()

// Shuffle the residuals from the reduced fit. Three observations give six permutations.
let residuals =
    RegressionPermutationTest.Compare(
        reduced,
        fit.Specification,
        permutations = 6,
        seed = 17UL,
        scheme = PermutationScheme.FreedmanLane
    )

let tests =
    [
        "t", fit.TTest(change).Statistic
        "Wald F", fit.WaldTest(change).Statistic
        "Nested F", fit.CompareNested(reduced).Statistic
        "Partial F", residuals.Statistic
    ]

let frame = DataFrame()
frame.Add(Series.Create([| 2. |], name = "x"))
let future = fit.Schema.Transform(frame)
let offset = Offset.Fixed(Series.Create([| 0. |], name = "baseline"))
let observation = fit.GetPredictionIntervals(future, offset, level = 0.5)[0]

// Compare with permuting the outcomes in a separate randomized experiment with a binary response.
let assignment = Series.Create([| 0.; 0.; 0.; 1.; 1.; 1. |], name = "treated")
let assigned = DesignMatrixBuilder().Intercept().Continuous(assignment).Build()
let outcomes = Response.Bernoulli(ReadOnlySpan<int>([| 0; 0; 0; 1; 1; 1 |]))
let binary = RegressionSpec(assigned, outcomes, Link.Logit)
let control = GeneralizedLinearModel.Fit(binary.Without(assigned.Schema.Term("treated"))).GetFitOrThrow()
let permuted = RegressionPermutationTest.Compare(control, binary, permutations = 999, seed = 17UL)
let kind = if permuted.IsExact then "exact" else "estimated"

do
    use page = new ConsoleContentWriter(Console.Out)
    page.Write fit
    page.WriteHeading(1, "Is the slope zero?")
    page.WriteTable(
        tests,
        ContentColumn("Test", (fun (name, _) -> name)),
        ContentColumn("Statistic", (fun (_, value) -> value))
    )
    page.WriteLineFormat
        $"The residuals were shuffled in {residuals.Permutations} orders, and {residuals.Failed} of the refits failed."
    page.WriteHeading(1, "A new score at x = 2")
    page.WriteLineFormat
        $"The mean is {observation.Mean:F2}. The 50%% prediction interval is {observation.Lower:F2} to {observation.Upper:F2}."
    page.WriteHeading(1, "The randomized experiment")
    page.WriteLineFormat
        $"In {permuted.Extreme} of {permuted.Permutations} orders, the result is at least as extreme as the one observed."
    page.WriteLineFormat $"The {kind} p-value is {permuted.PValue:F3}."
