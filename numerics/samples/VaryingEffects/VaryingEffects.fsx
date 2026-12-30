#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

// Six groups of ten students from three schools. The predictor measures years from age 10.
let age10 = Series.Create([| -1.; -1.; 0.; 1.; 1.; 0. |], name = "age10")
let levels = CategorySet<string>([| "C"; "A"; "B" |])
let school = Series.Create([| "B"; "A"; "C"; "B"; "C"; "A" |], name = "school", categories = levels)
let counts = Binomial(Series.Create([| 3; 4; 5; 7; 8; 5 |], name = "successes"), 10)

// One line for the population, and a deviation from its intercept and slope for each school.
let line = Intercept + Effect age10
let correlated = counts.On(line + Varying(line, school))
let independent = counts.On(line + Varying(line, school, Covariance.Diagonal))

printfn "Population: %s" (String.Join(", ", correlated.Design.Schema.Columns))

for spec in [ correlated; independent ] do
    let block = spec.Varying[0]
    let columns = String.Join(", ", block.Design.Schema.Columns)
    printfn $"By {block.Groups.Name}: {columns}. Covariance: {block.Covariance}"

// Each code selects the deviations of one school. New rows use the same codes.
let groups = correlated.Varying[0].Groups :?> GroupIndex<string>
let later = groups.Map(ReadOnlySpan [| "C"; "A" |])
printfn "Schools: %s" (String.Join(", ", groups.Keys))
printfn "Codes: %s" (String.Join(", ", groups.Codes.ToArray()))
printfn "Codes of new rows in C and A: %s" (String.Join(", ", later.Codes.ToArray()))
