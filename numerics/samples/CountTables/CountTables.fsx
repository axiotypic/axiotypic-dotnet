#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Statistics.Modeling.Tables

// Declare every level, including those absent from the observations. The last axis varies fastest.
let site = TableAxis.Create("site", [| "west"; "east"; "north" |])
let outcome = TableAxis.Create("outcome", [| 0; 1 |])
let table = CountTable.Create([| site; outcome |], [| 3L; 7L; 0L; 5L; 0L; 0L |])
printfn "Trials by site: %s" (String.Join(", ", table.Margin site))

// The study fixed the number of trials at each site.
let sample = SamplingPlan.FixedBy(site).Apply(table)
printfn "Active cells: %s" (String.Join(", ", sample.ActiveCells.ToArray()))
printfn $"North has no trials: {sample.IsEmptyStratum 2}"
