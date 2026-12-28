#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open Axiotypic.Modeling
open Axiotypic.Numerics
open Axiotypic.Numerics.Regression
open type Axiotypic.Modeling.Formulas.SeriesFormula

// Age is measured in years relative to a reference age. Each school contributes two scores.
let ages = Series.Create([| -3.; -1.; 0.; 2.; 5.; 1.; -2.; 4.; 3.; -4. |], name = "age")
let scores = Series.Create([| -2.; 1.; 3.; 6.; 14.; 2.; -4.; 9.; 11.; -9. |], name = "score")
let schools = Series.Create([| "A"; "A"; "B"; "B"; "C"; "C"; "D"; "D"; "E"; "E" |], name = "school")
let line = GeneralizedLinearModel.FitGaussian(Gaussian(scores).On(Intercept + Effect ages)).GetFitOrThrow()

let print methodName slope error df (struct (low, high)) =
    printfn "%-7s %10.6f %11.6f %3d %11.6f %11.6f" methodName slope error df low high

// Column 0 is the intercept. Column 1 gives the change in score per year.
let usual = line.GetCoefficientTest(1)
printfn "Method       Slope   Std error  df   Lower 95%%   Upper 95%%"
print "Usual" usual.Estimate usual.StandardError (int usual.DegreesOfFreedom) (usual.GetConfidenceInterval(0.95))

for method in [ ErrorMethod.UnequalVariance(); ErrorMethod.Groups schools ] do
    let test = line.WithErrors(method).GetCoefficientTest(1)
    print test.Method test.Estimate test.StandardError test.DegreesOfFreedom.Value (test.GetConfidenceInterval(0.95))
