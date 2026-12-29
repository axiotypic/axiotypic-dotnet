#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Modeling/Axiotypic.Statistics.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;

// Compare the log odds of success in B with those in A at age 12.
var years = Formula.Continuous<double>("age", Center.At(10));
var arm = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
var at12 = Profile.Empty.With("age", 12d);

var plan = AnalysisPlan.Create("task-success-v1",
        Formula.Binomial("successes", "trials").On(Formula.Intercept + years * arm))
    .WithUnit("age", "year")
    .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
    .WithEstimand(Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A")));

var folder = Directory.CreateTempSubdirectory();
try
{
    // Save the plan once. Each study loads the same file.
    var path = Path.Combine(folder.FullName, "study.plan.json");
    using (var file = File.Create(path))
    {
        plan.Save(file);
    }

    using var saved = File.OpenRead(path);
    plan = AnalysisPlan.Load(saved);
}
finally
{
    folder.Delete(recursive: true);
}

// The study protocol calls for three groups at each of three ages, with 20 trials in each of the nine rows.
DataFrame frame =
[
    Series.Create([1, 2, 3, 4, 5, 6, 7, 8, 9], name: "cell"),
    Series.Create([10d, 12, 14, 10, 12, 14, 10, 12, 14], name: "age"),
    Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], name: "group"),
    Series.Create([5, 8, 11, 7, 10, 13, 9, 12, 15], name: "successes"),
    Series.Create([20, 20, 20, 20, 20, 20, 20, 20, 20], name: "trials")
];
var request = RunRequest.Original(9203).WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], [10, 12, 14], 20));
var data = StudyData.FromFrame("replication", "v1", frame).WithUnit("age", "year");

Console.WriteLine($"Issues: {plan.Check(data, request).Issues.Count}");
var bound = plan.Bind(data, request);
var effect = bound.Resolve("B-A-at-12");
Console.WriteLine($"Columns: {string.Join(", ", bound.Specification.Design.Schema.Columns)}");
Console.WriteLine($"Contrast: {string.Join(", ", effect.Contrast.RowSpan(0).ToArray())}");
Console.WriteLine($"Variance before any data: {effect.UnitPriorVariance}");

// A protocol that also calls for age 16 shows that three rows are absent.
var wider = RunRequest.Original(9203).WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], [10, 12, 14, 16], 20));
foreach (var issue in plan.Check(data, wider).Issues)
{
    Console.WriteLine($"{issue.Code}: {issue.Message}");
}
