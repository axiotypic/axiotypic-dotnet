#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../BuildRegression.fs"
#load "../References.fsx"

#r "Axiotypic.Statistics.Regression.dll"
#r "Axiotypic.Causal.Regression.dll"

#load "../TutoringStudy.fs"

open Axiotypic.Causal.Regression

let result = (TutoringStudy.compareTutoring ()).FitGlm()
result.Fit.GetFitOrThrow() |> ignore

for row in result.Summary do
    printfn "%O %.2f" row.Measure row.Value

let difference = result.Summary[2]
printfn "Standard error %.7f" result.StandardError.Value
printfn "95%% confidence interval [%.7f, %.7f]" difference.Lower.Value difference.Upper.Value
