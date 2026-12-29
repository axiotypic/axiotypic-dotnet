#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Modeling/Axiotypic.Statistics.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

// Six groups of ten students from three schools. The predictor measures years from age 10.
var age10 = Series.Create([-1d, -1, 0, 1, 1, 0], name: "age10");
var school = Series.Create(["B", "A", "C", "B", "C", "A"], name: "school",
    categories: new CategorySet<string>(["C", "A", "B"]));
var counts = Binomial(Series.Create([3, 4, 5, 7, 8, 5], name: "successes"), 10);

// One line for the population, and a deviation from its intercept and slope for each school.
var line = Intercept + age10;
var correlated = counts.On(line + (line | school));
var independent = counts.On(line + Varying(line, school, Covariance.Diagonal));

Console.WriteLine($"Population: {string.Join(", ", correlated.Design.Schema.Columns)}");
foreach (var spec in new[] { correlated, independent })
{
    var block = spec.Varying[0];
    Console.WriteLine($"By {block.Groups.Name}: {string.Join(", ", block.Design.Schema.Columns)}. Covariance: {block.Covariance}");
}

// Each code selects the deviations of one school. New rows use the same codes.
var groups = (GroupIndex<string>)correlated.Varying[0].Groups;
Console.WriteLine($"Schools: {string.Join(", ", groups.Keys)}");
Console.WriteLine($"Codes: {string.Join(", ", groups.Codes.ToArray())}");
Console.WriteLine($"Codes of new rows in C and A: {string.Join(", ", groups.Map(["C", "A"]).Codes.ToArray())}");
