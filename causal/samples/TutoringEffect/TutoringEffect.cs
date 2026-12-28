#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal.Regression/Axiotypic.Causal.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal;
using Axiotypic.Causal.Modeling;
using Axiotypic.Causal.Regression;
using Axiotypic.Modeling;
using Axiotypic.Numerics;

// Prior attainment affects both the choice of tutoring and the chance of passing.
var builder = new DagBuilder();
var prior = builder.Observed("prior");
var tutoring = builder.Observed("tutoring");
var passed = builder.Observed("passed");
var graph = builder.Arrow(prior, tutoring).Arrow(prior, passed).Arrow(tutoring, passed).Build();
var question = graph.TotalEffect(tutoring, passed);

// Expand the four groups to one row per student.
var rows = new List<(int Prior, int Tutoring, int Passed)>();
foreach (var (high, tutored, passes, count) in new[] { (0, 0, 4, 20), (0, 1, 32, 80), (1, 0, 56, 80), (1, 1, 16, 20) })
{
    for (int i = 0; i < count; i++)
    {
        rows.Add((high, tutored, i < passes ? 1 : 0));
    }
}

DataFrame students = [
    Series.Create(rows.Select(row => row.Prior).ToArray(), name: "prior"),
    Series.Create(rows.Select(row => row.Tutoring).ToArray(), name: "tutoring"),
    Series.Create(rows.Select(row => row.Passed).ToArray(), name: "passed")
];

// Allow the effect to vary with prior attainment. Predict twice for each of the same 200 students.
var terms = Formula.Continuous<int>("tutoring") * Formula.Continuous<int>("prior");
var recipe = Formula.Bernoulli("passed").On(Formula.Intercept + terms);
var plan = question.AdjustFor(prior).BindOutcome(recipe, students).RequirePlan();
var result = plan.Compare(treated: 1, control: 0).FitGlm();
result.Fit.GetFitOrThrow();

foreach (var row in result.Summary)
{
    Console.WriteLine(FormattableString.Invariant($"{row.Measure} {row.Value:F2}"));
}

var difference = result.Summary[2];
Console.WriteLine(FormattableString.Invariant($"Standard error {result.StandardError:F7}"));
Console.WriteLine(FormattableString.Invariant($"95% confidence interval [{difference.Lower:F7}, {difference.Upper:F7}]"));
