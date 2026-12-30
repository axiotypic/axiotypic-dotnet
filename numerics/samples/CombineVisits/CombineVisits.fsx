#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"
#r "../bin/Axiotypic.Core.dll"

open System
open Axiotypic
open Axiotypic.Content
open Axiotypic.DataFrames

// Each visit has two scores. The second batch arrives in a different order.
let before =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 101; 102; 103 |], "visit"),
        ReadOnlySeries.Create([| "A"; "B"; "A" |], "site"),
        ReadOnlySeries.Create([| "before"; "before"; "before" |], "stage"),
        ReadOnlySeries.Create([| 5.; 6.; 4. |], "score")
    )
let after =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 8.; 7.; 6. |], "score"),
        ReadOnlySeries.Create([| 102; 103; 101 |], "visit"),
        ReadOnlySeries.Create([| "B"; "A"; "A" |], "site"),
        ReadOnlySeries.Create([| "after"; "after"; "after" |], "stage")
    )
let stage = Col.Named<string>("stage")
let score = Col.Named<float>("score")
let visits = before.AppendRows(after).PivotWider(stage, score, maxColumns = 4)

// Only site A has sent a fee. A second fee for A would count two visits twice.
let fees = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "A" |], "code"), ReadOnlySeries.Create([| 12.5 |], "fee"))
let site = Col.Named<string>("site")
let code = Col.Named<string>("code")
let joined = visits.JoinWithPositions(fees, site, code, JoinKind.Left, JoinRelationship.ManyToOne, maxRows = 3)
let matched = visits.Join(fees, site, code, JoinKind.Inner, JoinRelationship.ManyToOne, maxRows = 3)
let rows = joined.Frame.PivotLonger("stage", "score", Col.Named<float>("before"), Col.Named<float>("after"))

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"{matched.RowCount} of the {joined.Frame.RowCount} visits have a fee."
    page.Write rows
    let source = joined.RightRows
    page.WriteLineFormat
        $"The rows of the fee table for visits 101, 102 and 103 are {source[0]}, {source[1]} and {source[2]}."

// Each site numbers its own visits. The report for visit 102 at A does not belong to visit 102 at B.
let reports =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "A"; "A" |], "code"),
        ReadOnlySeries.Create([| 101; 102 |], "visit"),
        ReadOnlySeries.Create([| "North"; "North" |], "region")
    )
let visit = Col.Named<int>("visit")
let regions = reports.WithColumn(Col.Named<string>("region").AllowMissing())
let keys: struct (ColumnRef * ColumnRef) array = [| struct (site, code); struct (visit, visit) |]
let result = visits.JoinWithPositions(regions, keys, JoinKind.Left, JoinRelationship.ManyToOne, maxRows = 3)
let region = result.Frame.Column<NaValue<string>>("region")
if region[0].Value <> "North" || not region[1].IsNa || not region[2].IsNa then
    failwith "Only visit 101 at A has a matching report."
