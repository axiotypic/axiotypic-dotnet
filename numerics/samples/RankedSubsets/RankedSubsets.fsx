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

// Each of three groups makes ten attempts at each of three ages.
let age = Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age")
let levels = CategorySet<string>([| "A"; "B"; "C" |])
let group = Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group", categories = levels)
let hits = Series.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "hits")
let counts = Binomial(hits, 10).On(Intercept + Continuous(age, Center.Mean) * Effect group)
let fit = GeneralizedLinearModel.FitBinomial(counts).GetFitOrThrow()

// Keep age in every subset. All columns of a category enter together.
let forced = [| fit.Schema.Term "age" |]
let exact = SubsetSearch.Exact(counts, forced, keep = 2)
let scores = SubsetSearch.Score(counts, forced)
let working = SubsetSearch.WorkingResponse(fit, forced, keep = 2)

let rows =
    [
        for method, search in [ "Exact", exact; "Score", scores; "WorkingResponse", working ] do
            for subset in search.Ranked do
                method, search.Criterion, String.Join(", ", subset.Terms), subset.Value.Value
    ]

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteTable(
        rows,
        ContentColumn("Method", (fun (method, _, _, _) -> method)),
        ContentColumn("Criterion", (fun (_, criterion, _, _) -> criterion)),
        ContentColumn("Terms", (fun (_, _, terms, _) -> terms)),
        ContentColumn("Value", (fun (_, _, _, value) -> $"{value:F3}"))
    )
