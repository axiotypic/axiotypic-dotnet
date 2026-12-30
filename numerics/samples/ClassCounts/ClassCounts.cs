#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Modeling/Axiotypic.Statistics.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

// Each person chooses one of three ways to travel. Each row has the counts at one distance.
var choice = TableAxis.Create("choice", ["bus", "car", "walk"]);
var response = Response.Multinomial([[4, 1, 5], [3, 6, 0]]);
var design = new DesignMatrixBuilder().Intercept().Continuous<double>("distance", [0.5, 4.0]).Build();
Show("By distance", CategoricalResponseSpec.Create(choice, response, design));

// The same counts in a table. The classes are one axis, and the other axis labels the profiles.
var region = TableAxis.Create("region", ["north", "south"]);
var table = CountTable.Create([region, choice], [4, 1, 5, 3, 6, 0]);
var byRegion = new DesignMatrixBuilder().Intercept()
    .Categorical<string>("region", ["north", "south"], ["north", "south"]).Build();
Show("By region", CategoricalResponseSpec.FromTable(table, choice, byRegion));

static void Show(string name, CategoricalResponseSpec spec)
{
    Console.WriteLine($"{name}: classes of {spec.Classes.Name}, columns {string.Join(", ", spec.Design.Schema.Columns)}");
    Console.WriteLine($"  Counts: {string.Join(", ", spec.Response.Counts.ToArray())}");
    Console.WriteLine($"  People: {string.Join(", ", spec.Response.Trials.ToArray())}");
}
