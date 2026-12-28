#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../BuildRegression.fs"
#load "../References.fsx"

#r "Axiotypic.Numerics.Regression.dll"
#r "Axiotypic.Causal.Regression.dll"

open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.Causal.Regression
open Axiotypic.Modeling
open Axiotypic.Numerics

// Prior attainment affects both the choice of tutoring and the chance of passing.
let builder = DagBuilder()
let prior = builder.Observed "prior"
let tutoring = builder.Observed "tutoring"
let passed = builder.Observed "passed"
let graph = builder.Arrow(prior, tutoring).Arrow(prior, passed).Arrow(tutoring, passed).Build()
let question = graph.TotalEffect(tutoring, passed)

// Expand the four groups to one row per student.
let group high tutored passes count = Array.init count (fun i -> high, tutored, if i < passes then 1 else 0)

let rows = Array.concat [ group 0 0 4 20; group 0 1 32 80; group 1 0 56 80; group 1 1 16 20 ]
let high, tutored, outcomes = Array.unzip3 rows
let students = DataFrame()
students.Add(Series.Create(high, name = "prior"))
students.Add(Series.Create(tutored, name = "tutoring"))
students.Add(Series.Create(outcomes, name = "passed"))

// Allow the effect to vary with prior attainment. Predict twice for each of the same 200 students.
let terms = Formula.Cross(Formula.Continuous<int>("tutoring"), Formula.Continuous<int>("prior"))
let recipe = Formula.Bernoulli("passed").On(Formula.Intercept + terms)
let plan = question.AdjustFor([| prior |]).BindOutcome(recipe, students).RequirePlan()
let comparison = plan.Compare(treated = SeriesValue.FromInt32 1, control = SeriesValue.FromInt32 0)
let result = comparison.FitGlm()
result.Fit.GetFitOrThrow() |> ignore

for row in result.Summary do
    printfn "%O %.2f" row.Measure row.Value

let difference = result.Summary[2]
printfn "Standard error %.7f" result.StandardError.Value
printfn "95%% confidence interval [%.7f, %.7f]" difference.Lower.Value difference.Upper.Value
