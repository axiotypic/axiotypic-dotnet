#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;
using Axiotypic.Statistics.Regression;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var years = Formula.Continuous<double>("age", Center.At(10));
var arm = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
var at12 = Profile.Empty.With("age", 12d);
var wald = MethodSpec.Create("wald", "wald-logit", 1, "B-A-at-12")
    .WithSettings(MethodValues.Empty.With("level", 0.95).With("maxIterations", 50).With("tolerance", 1e-9));
var sampler = MethodSpec.Create("nuts", "nuts-logit", 1, "B-A-at-12")
    .WithSettings(MethodValues.Empty.With("chains", 4).With("priorStandardDeviation", 1))
    .WithStreams(RandomStreamOperation.BayesianFit, 4);
var question = AnalysisPlan.Create("task-success-v1",
        Formula.Binomial("successes", "trials").On(Formula.Intercept + years * arm))
    .WithUnit("age", "year")
    .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
    .WithEstimand(Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A")));

// The first study. Normally you load its record from a file.
var first = CreateStudy("original", [8, 10, 12], [2, 3, 4, 3, 5, 7, 4, 6, 8], 10);
var firstRequest = RunRequest.Original(4101).WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], [8, 10, 12], 10));
var original = RunWald(question.WithMethod(wald).WithMethod(sampler).Bind(first, firstRequest));

// A new study asks the same question of other people. Say why the two are independent.
var second = CreateStudy("replication", [10, 12, 14], [5, 8, 11, 7, 10, 13, 9, 12, 15], 20);
var request = RunRequest.Replicate(original, 9203, "Other schools, and no pupil took part in both")
    .WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], [10, 12, 14], 20));
var replication = RunWald(original.Plan.Bind(second, request));
foreach (var record in new[] { original, replication })
{
    Console.WriteLine($"{record.StudyId}: {record.Effect("wald", "B-A-at-12").Estimate:F3}");
}

// Change the prior of the sampler, and say why.
var wider = question.WithMethod(wald)
    .WithMethod(sampler.WithSettings(sampler.Settings.With("priorStandardDeviation", 2)));
var changed = wider.Bind(second,
    request.WithPlanChange(PlanChangeKind.PlannedAmendment, "The first prior was too narrow"));
Console.WriteLine($"Changed plan: {string.Join(", ", changed.Notes.Select(note => $"{note.Code} ({note.Scope})"))}");
foreach (var difference in PlanDifference.Find(original.Plan, wider))
{
    Console.WriteLine($"  {difference}");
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

static RunRecord RunWald(BoundAnalysis bound)
{
    var run = bound.StartRun();
    if (!bound.IsBlocked("wald"))
    {
        run.Record(WaldLogit.Run(bound, "wald").Outcome);
    }

    return run.Finish();
}
