#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open Axiotypic.Numerics
open Axiotypic.Modeling
open Axiotypic.Numerics.Regression
open type Axiotypic.Modeling.Formulas.SeriesFormula

// Each score includes a known shift. Fit a line to the scores after allowing for those shifts.
let x = Series.Create([| -1.; 0.; 1. |], name = "x")
let y = Series.Create([| 2.; 3.; 6. |], name = "score")
let shifts = Series.Create([| 1.; -1.; 2. |], name = "baseline")
let spec = Gaussian(y).On(Intercept + Effect x, Link.Identity, Offset.Fixed(shifts))
let fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow()
let slope = fit.Schema.Term("x")
let change = Contrast.ForTerm(slope).EqualTo()
let reduced = GeneralizedLinearModel.FitGaussian(spec.Without(slope)).GetFitOrThrow()
printfn "Intercept %.15g" fit.Coefficients[0]
printfn "Slope %.15g" fit.Coefficients[1]
printfn "Slope variance %.15g" fit.Covariance[System.ReadOnlySpan<nativeint>([| 1n; 1n |])]
printfn "Slope t %.15g" (fit.TTest(change).Statistic)
printfn "Wald F %.15g" (fit.WaldTest(change).Statistic)
printfn "Nested F %.15g" (fit.CompareNested(reduced).Statistic)

let frame = DataFrame()
frame.Add(Series.Create([| 2. |], name = "x"))
let future = fit.Schema.Transform(frame)
let offset = Offset.Fixed(Series.Create([| 0. |], name = "baseline"))
let observation = fit.GetPredictionIntervals(future, offset, level = 0.5)[0]
printfn "Mean at x = 2 %.15g" observation.Mean
printfn "50%% prediction interval %.15g %.15g" observation.Lower observation.Upper

// Shuffle the residuals from the reduced fit. Three observations give six permutations.
let residuals =
    RegressionPermutationTest.Compare(
        reduced,
        fit.Specification,
        permutations = 6,
        seed = 17UL,
        scheme = PermutationScheme.FreedmanLane
    )
printfn "Partial F %.15g" residuals.Statistic
printfn "Residual permutations %d failed %d" residuals.Permutations residuals.Failed

// Compare with permuting the outcomes in a separate randomized experiment with a binary response.
let assignment = Series.Create([| 0.; 0.; 0.; 1.; 1.; 1. |], name = "treated")
let assigned = DesignMatrixBuilder().Intercept().Continuous(assignment).Build()
let outcomes = Response.Bernoulli(System.ReadOnlySpan<int>([| 0; 0; 0; 1; 1; 1 |]))
let binary = RegressionSpec(assigned, outcomes, Link.Logit)
let control = GeneralizedLinearModel.Fit(binary.Without(assigned.Schema.Term("treated"))).GetFitOrThrow()
let permutation = RegressionPermutationTest.Compare(control, binary, permutations = 999, seed = 17UL)
printfn
    "Exact %O, extreme %d of %d, p %.15g"
    permutation.IsExact
    permutation.Extreme
    permutation.Permutations
    permutation.PValue
