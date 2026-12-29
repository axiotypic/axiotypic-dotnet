#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.DataFrames/Axiotypic.DataFrames.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic;
using Axiotypic.DataFrames;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// Each visit has two scores. The second batch arrives in a different order.
ReadOnlyDataFrame before =
[
    ReadOnlySeries.Create([101, 102, 103], "visit"),
    ReadOnlySeries.Create(["A", "B", "A"], "site"),
    ReadOnlySeries.Create(["before", "before", "before"], "stage"),
    ReadOnlySeries.Create([5d, 6, 4], "score"),
];
ReadOnlyDataFrame after =
[
    ReadOnlySeries.Create([8d, 7, 6], "score"),
    ReadOnlySeries.Create([102, 103, 101], "visit"),
    ReadOnlySeries.Create(["B", "A", "A"], "site"),
    ReadOnlySeries.Create(["after", "after", "after"], "stage"),
];
var stage = Col.Named<string>("stage");
var score = Col.Named<double>("score");
var visits = before.AppendRows(after).PivotWider(stage, score, maxColumns: 4);

// Only site A has sent a fee. A second fee for A would count two visits twice.
ReadOnlyDataFrame fees =
[
    ReadOnlySeries.Create(["A"], "code"),
    ReadOnlySeries.Create([12.5], "fee"),
];
var site = Col.Named<string>("site");
var code = Col.Named<string>("code");
var joined = visits.JoinWithPositions(fees, site, code, JoinKind.Left, JoinRelationship.ManyToOne, maxRows: 3);
var matched = visits.Join(fees, site, code, JoinKind.Inner, JoinRelationship.ManyToOne, maxRows: 3);
Console.WriteLine($"Visits with a fee {matched.RowCount} of {joined.Frame.RowCount}");

var rows = joined.Frame.PivotLonger("stage", "score", Col.Named<double>("before"), Col.Named<double>("after"));
var ids = rows.Column<int>("visit");
var stages = rows.Column(stage);
var scores = rows.Column(score);
var charges = rows.Column<double>("fee");
for (int i = 0; i < rows.RowCount; i++)
{
    var fee = double.IsNaN(charges[i]) ? "unknown" : charges[i].ToString("F2", CultureInfo.InvariantCulture);
    Console.WriteLine($"{ids[i]} {stages[i]} {scores[i]} fee {fee}");
}

Console.WriteLine($"Fee source rows {string.Join(", ", joined.RightRows)}");

// Each site numbers its own visits. The report for visit 102 at A does not belong to visit 102 at B.
ReadOnlyDataFrame reports =
[
    ReadOnlySeries.Create(["A", "A"], "code"),
    ReadOnlySeries.Create([101, 102], "visit"),
    ReadOnlySeries.Create(["North", "North"], "region"),
];
var visit = Col.Named<int>("visit");
var regions = reports.WithColumn(Col.Named<string>("region").AllowMissing());
var result = visits.JoinWithPositions(regions, [(site, code), (visit, visit)],
    JoinKind.Left, JoinRelationship.ManyToOne, maxRows: 3);
var region = result.Frame.Column<NaValue<string>>("region");
if (region[0].Value != "North" || !region[1].IsNa || !region[2].IsNa)
{
    throw new InvalidOperationException("Only visit 101 at A has a matching report.");
}
