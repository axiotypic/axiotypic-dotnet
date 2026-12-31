#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;
using Axiotypic.Statistics.Regression;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// Normally you load the private record from a file.
var record = RunStudy(0.95, null);

// Say what only you can know, and name each private value that you decide to release.
var disclosure = Disclosure.Create(AnalysisKind.Planned,
        code: "https://example.org/task-success, commit 4f2a9c1",
        dataAccess: "Write to data@example.org. A committee decides within a month.")
    .WithRemark("No pupil had used the material before.")
    .ReleaseDetails("wald", "standardError");
var report = PublicReport.Create(record, disclosure);

// Print the whole report and read it before you save it. This example prints less, because the report names the computer.
var published = SaveAndLoad(report);
Console.WriteLine($"{published.StudyId}: {published.Status}");
foreach (var outcome in published.Outcomes)
{
    Console.WriteLine($"  {outcome.MethodId}: {outcome.Status}");
    foreach (var effect in outcome.Effects)
    {
        Console.WriteLine($"    {effect.EstimandId}: {effect.Estimate}, 95% interval {effect.Lower} to {effect.Upper}");
    }
}

Console.WriteLine($"The report leaves out {published.Withheld.Count} parts:");
foreach (var item in published.Withheld)
{
    Console.WriteLine(item.MethodId is null ? $"  {item.Part}" : $"  {item.Part} of {item.MethodId}");
}

// A later analysis of the same rows needs the whole history, so that nobody takes it for the only one.
var second = RunStudy(0.99, record);
var history = StudyHistory.Create(record, second);
var later = SaveAndLoad(PublicReport.Create(history, number: 2, Disclosure.Create(AnalysisKind.Exploratory,
        code: "https://example.org/task-success, commit 81d07be",
        dataAccess: "Write to data@example.org. A committee decides within a month.")
    .ReleaseAttemptReason(history.Attempts[1])));
var wider = later.Outcomes[0].Effects[0];
Console.WriteLine($"Attempt {later.Attempt!.Number} of {later.Attempts.Count}: {wider.Estimate}, 99% interval {wider.Lower} to {wider.Upper}");
foreach (var attempt in later.Attempts)
{
    var kind = attempt.Kind is { } known ? $"{known}. {attempt.Reason}." : "First run.";
    Console.WriteLine($"  {attempt.Number}: {attempt.Status}. {kind}");
    foreach (var difference in attempt.PlanDifferences)
    {
        Console.WriteLine($"    {difference}");
    }
}

// A reader has only the file.
static PublicReport SaveAndLoad(PublicReport report)
{
    var folder = Directory.CreateTempSubdirectory();
    try
    {
        var path = Path.Combine(folder.FullName, "original.report.json");
        using (var file = File.Create(path))
        {
            report.Save(file);
        }

        using var saved = File.OpenRead(path);
        return PublicReport.Load(saved);
    }
    finally
    {
        folder.Delete(recursive: true);
    }
}

// Run one method on synthetic rows, and record its answer. A later analysis follows an earlier record.
static RunRecord RunStudy(double level, RunRecord? earlier)
{
    var years = Formula.Continuous<double>("age", Center.At(10));
    var arm = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
    var at12 = Profile.Empty.With("age", 12d);
    var plan = AnalysisPlan.Create("task-success-v1",
            Formula.Binomial("successes", "trials").On(Formula.Intercept + years * arm))
        .WithUnit("age", "year")
        .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
        .WithEstimand(Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A")))
        .WithMethod(MethodSpec.Create("wald", "wald-logit", 1, "B-A-at-12")
            .WithSettings(MethodValues.Empty.With("level", level).With("maxIterations", 50).With("tolerance", 1e-9)));

    DataFrame frame =
    [
        Series.Create(["o1", "o2", "o3", "o4", "o5", "o6", "o7", "o8", "o9"], name: "cell"),
        Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age"),
        Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], name: "group"),
        Series.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "successes"),
        Series.Create([10, 10, 10, 10, 10, 10, 10, 10, 10], name: "trials")
    ];
    var data = StudyData.FromFrame("original", "v1", frame).WithUnit("age", "year");
    var start = earlier is null ? RunRequest.Original(4101)
        : RunRequest.Reanalyze(earlier, 4101, AnalysisKind.Exploratory, "A reader asked for a 99% interval");
    var request = start.WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], [8, 10, 12], 10));
    var bound = plan.Bind(data, request);
    var run = bound.StartRun();
    run.Record(WaldLogit.Run(bound, "wald").Outcome);
    return run.Finish();
}
