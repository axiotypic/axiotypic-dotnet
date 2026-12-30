#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;
using Axiotypic.Statistics.Regression;

using var page = new ConsoleContentWriter(Console.Out);

// Compare the log odds of success in B with those in A at age 12.
var years = Formula.Continuous<double>("age", Center.At(10));
var arm = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
var at12 = Profile.Empty.With("age", 12d);
var plan = AnalysisPlan.Create("task-success-v1",
        Formula.Binomial("successes", "trials").On(Formula.Intercept + years * arm))
    .WithUnit("age", "year")
    .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
    .WithEstimand(Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A")))
    .WithMethod(WaldLogit.Plan("wald", new CountFitOptions(), 0.95, "B-A-at-12"));

var first = CreateStudy("original", [8, 10, 12], [2, 3, 4, 3, 5, 7, 4, 6, 8], 10);
var firstRequest = RunRequest.Original(4101).WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], [8, 10, 12], 10));
var original = Run(plan.Bind(first, firstRequest));

var second = CreateStudy("replication", [10, 12, 14], [5, 8, 11, 7, 10, 13, 9, 12, 15], 20);
var secondRequest = RunRequest.Replicate(original, 9203, "Other schools, and no pupil took part in both")
    .WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], [10, 12, 14], 20));
var replication = Run(original.Plan.Bind(second, secondRequest));

foreach (var record in new[] { original, replication })
{
    if (record.MethodSucceeded("wald"))
    {
        var effect = record.Effect("wald", "B-A-at-12");
        page.WriteLine($"{record.StudyId}: {effect.Estimate:F3} from {effect.Lower:F3} to {effect.Upper:F3}");
    }
    else
    {
        page.WriteLine($"{record.StudyId}: {record.Outcomes[0].Reason}");
    }
}

// How much did the estimate change? This needs only the two records.
var comparison = FrequentistComparison.Independent(original, replication, "wald", "B-A-at-12");
if (comparison.Change is { } change)
{
    page.WriteLine($"Change: {change.Estimate:F3} from {change.Lower:F3} to {change.Upper:F3}");
}

page.WriteLine($"Reason to treat the studies as independent: {comparison.Evidence}");

static RunRecord Run(BoundAnalysis bound)
{
    var run = bound.StartRun();
    run.Record(WaldLogit.Run(bound, "wald").Outcome);
    return run.Finish();
}

static StudyData CreateStudy(string name, double[] ages, int[] successes, int trials)
{
    DataFrame frame =
    [
        Series.Create([1, 2, 3, 4, 5, 6, 7, 8, 9], name: "cell"),
        Series.Create([.. ages, .. ages, .. ages], name: "age"),
        Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], name: "group"),
        Series.Create(successes, name: "successes"),
        Series.Create(Enumerable.Repeat(trials, 9).ToArray(), name: "trials")
    ];
    return StudyData.FromFrame(name, "v1", frame).WithUnit("age", "year");
}
