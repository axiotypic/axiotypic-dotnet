#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Modeling/Axiotypic.Statistics.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

// Declare every level, including those absent from the observations. The last axis varies fastest.
var site = TableAxis.Create("site", ["west", "east", "north"]);
var outcome = TableAxis.Create("outcome", [0, 1]);
var table = CountTable.Create([site, outcome], [3, 7, 0, 5, 0, 0]);
Console.WriteLine($"Trials by site: {string.Join(", ", table.Margin(site))}");

// The study fixed the number of trials at each site.
var sample = SamplingPlan.FixedBy(site).Apply(table);
Console.WriteLine($"Active cells: {string.Join(", ", sample.ActiveCells.ToArray())}");
Console.WriteLine($"North has no trials: {sample.IsEmptyStratum(2)}");
