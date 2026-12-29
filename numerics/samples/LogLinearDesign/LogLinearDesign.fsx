#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Tables

let names (spec: LogLinearSpec) isProtected =
    let name (term: TableTerm) =
        if term.IsIntercept then "intercept" else String.Join(" × ", [ for axis in term.Axes -> axis.Name ])

    String.Join(
        ", ",
        [
            for term in spec.Terms do
                if term.IsProtected = isProtected then name term
        ]
    )

let site = TableAxis.Create("site", [| "west"; "east" |])
let group = TableAxis.Create("group", [| 0; 1 |])
let outcome = TableAxis.Create("outcome", [| "no"; "yes" |])
let counts = [| 46L; 9L; 34L; 29L; 32L; 19L; 28L; 37L |]
let table = CountTable.Create([| site; group; outcome |], counts)

// The odds of success depend on site and on group. The study fixed the total of each site and group.
let terms = GeneratorSet.Maximal(Generator.Of(site, outcome), Generator.Of(group, outcome))
let spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(site, group))

printfn $"Protected terms: {names spec true}"
printfn $"Other terms: {names spec false}"

// Compare each site and group with the mean of its axis, and "yes" with "no".
let coding = CodingOptions.Sum.With(outcome, Coding.Treatment "no")
let design = spec.Compile coding
printfn $"Columns: {design.Columns.Count}"
printfn "Intercept: %s" (String.Join(", ", design.GetColumn 0))
printfn "Site: %s" (String.Join(", ", design.GetColumn 1))

// Remove the difference in the odds between the groups.
let reduced = spec.Reduce(Generator.Of(group, outcome))
printfn $"Other terms, reduced: {names reduced false}"
