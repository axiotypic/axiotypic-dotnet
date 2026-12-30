#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Tables

let show name (spec: CategoricalResponseSpec) =
    let columns = String.Join(", ", spec.Design.Schema.Columns)
    printfn $"{name}: classes of {spec.Classes.Name}, columns {columns}"
    printfn "  Counts: %s" (String.Join(", ", spec.Response.Counts.ToArray()))
    printfn "  People: %s" (String.Join(", ", spec.Response.Trials.ToArray()))

// Each person chooses one of three ways to travel. Each row has the counts at one distance.
let choice = TableAxis.Create("choice", [| "bus"; "car"; "walk" |])
let response = Response.Multinomial(ReadOnlySpan [| [| 4; 1; 5 |]; [| 3; 6; 0 |] |])
let design = DesignMatrixBuilder().Intercept().Continuous("distance", ReadOnlySpan [| 0.5; 4.0 |]).Build()
show "By distance" (CategoricalResponseSpec.Create(choice, response, design))

// The same counts in a table. The classes are one axis, and the other axis labels the profiles.
let region = TableAxis.Create("region", [| "north"; "south" |])
let table = CountTable.Create([| region; choice |], [| 4L; 1L; 5L; 3L; 6L; 0L |])
let keys = [| "north"; "south" |]
let byRegion = DesignMatrixBuilder().Intercept().Categorical("region", ReadOnlySpan keys, ReadOnlySpan keys).Build()
show "By region" (CategoricalResponseSpec.FromTable(table, choice, byRegion))
