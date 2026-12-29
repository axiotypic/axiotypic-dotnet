#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Modeling/Axiotypic.Statistics.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

var site = TableAxis.Create("site", ["west", "east"]);
var group = TableAxis.Create("group", [0, 1]);
var outcome = TableAxis.Create("outcome", ["no", "yes"]);
var table = CountTable.Create([site, group, outcome], [46, 9, 34, 29, 32, 19, 28, 37]);

// The odds of success depend on site and on group. The study fixed the total of each site and group.
var terms = GeneratorSet.Maximal(Generator.Of(site, outcome), Generator.Of(group, outcome));
var spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(site, group));
Console.WriteLine($"Protected terms: {Names(spec, isProtected: true)}");
Console.WriteLine($"Other terms: {Names(spec, isProtected: false)}");

// Compare each site and group with the mean of its axis, and "yes" with "no".
var coding = CodingOptions.Sum.With(outcome, Coding.Treatment("no"));
var design = spec.Compile(coding);
Console.WriteLine($"Columns: {design.Columns.Count}");
Console.WriteLine($"Intercept: {string.Join(", ", design.GetColumn(0))}");
Console.WriteLine($"Site: {string.Join(", ", design.GetColumn(1))}");

// Remove the difference in the odds between the groups.
var reduced = spec.Reduce(Generator.Of(group, outcome));
Console.WriteLine($"Other terms, reduced: {Names(reduced, isProtected: false)}");

static string Names(LogLinearSpec spec, bool isProtected) =>
    string.Join(", ", spec.Terms.Where(term => term.IsProtected == isProtected)
        .Select(term => term.IsIntercept ? "intercept" : string.Join(" × ", term.Axes.Select(axis => axis.Name))));
