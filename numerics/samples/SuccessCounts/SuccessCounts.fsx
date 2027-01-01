#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.Globalization
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Formulas

// printfn uses the culture of the machine.
CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture

// Ten trials in each of nine rows.
let age = Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age")
let levels = CategorySet<string>([| "A"; "B"; "C" |])
let group = Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group", categories = levels)
let hits = Series.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "hits")
let trials = Series.Create(Array.create 9 10, name = "trials")

// Specify the model with the builder, with a formula over series and with a formula over names.
let design =
    DesignMatrixBuilder().Intercept().Continuous(age, Center.Mean).Categorical(group).Interaction(age, group).Build()

let built = RegressionSpec(design, Response.Binomial(hits, trials), Link.Logit)
let seriesTerms = SeriesFormula.Continuous(age, Center.Mean) * SeriesFormula.Categorical(group)
let direct = SeriesFormula.Binomial(hits, trials).On(SeriesFormula.Intercept + seriesTerms)
let namedTerms = Formula.Continuous<float>("age", Center.Mean) * Formula.Categorical<string>("group")
let recipe = Formula.Binomial("hits", "trials").On(Formula.Intercept + namedTerms)
let frame = DataFrame()
frame.Add hits
frame.Add trials
frame.Add age
frame.Add group
let bound = recipe.Bind frame

// We supply the coefficients, on the scale of the log odds. Row 1 is group A at age 10.
let coefficients = [| 0.; 0.25; 1.; -0.5; 0.5; -0.25 |]

for name, spec in [ "Builder", built; "Series", direct; "Names", bound ] do
    let eta = spec.LinearPredictor(spec.Design.Schema.BindCoefficients(ReadOnlySpan coefficients))
    let probabilities = Array.map spec.InverseLink eta
    printfn $"{name}: log odds {eta[1]}, probability {probabilities[1]}, expected count {10. * probabilities[1]}"
