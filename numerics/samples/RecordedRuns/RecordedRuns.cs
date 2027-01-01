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

// The plan names two methods. The second draws random numbers, so it says how many streams it needs.
var plan = AnalysisPlan.Create("task-success-v1",
        Formula.Binomial("successes", "trials").On(Formula.Intercept + years * arm))
    .WithUnit("age", "year")
    .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
    .WithEstimand(Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A")))
    .WithMethod(MethodSpec.Create("wald", "wald-logit", 1, "B-A-at-12")
        .WithSettings(MethodValues.Empty.With("level", 0.95).With("maxIterations", 50).With("tolerance", 1e-9)))
    .WithMethod(MethodSpec.Create("nuts", "nuts-logit", 1, "B-A-at-12")
        .WithSettings(MethodValues.Empty.With("chains", 4).With("warmup", 1000).With("draws", 2000)
            .With("priorStandardDeviation", 1))
        .WithStreams(RandomStreamOperation.BayesianFit, 4));

DataFrame frame =
[
    Series.Create(["o1", "o2", "o3", "o4", "o5", "o6", "o7", "o8", "o9"], name: "cell"),
    Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age"),
    Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], name: "group"),
    Series.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "successes"),
    Series.Create([10, 10, 10, 10, 10, 10, 10, 10, 10], name: "trials")
];
var data = StudyData.FromFrame("original", "v1", frame).WithUnit("age", "year");
var request = RunRequest.Original(4101).WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], [8, 10, 12], 10));

// We do not run the sampler, so Finish marks it NotAttempted.
var record = Fit(plan.Bind(data, request)).Finish();

RunRecord original;
var folder = Directory.CreateTempSubdirectory();
try
{
    var path = Path.Combine(folder.FullName, "original.run");
    using (var file = File.Create(path))
    {
        record.Save(file);
    }

    // Another program can read the answers without the data.
    using var saved = File.OpenRead(path);
    original = RunRecord.Load(saved);
}
finally
{
    folder.Delete(recursive: true);
}

Console.WriteLine($"Run: {original.Status}");
foreach (var outcome in original.Outcomes)
{
    Console.WriteLine($"  {outcome.MethodId}: {outcome.Status}");
}

var effect = original.Effect("wald", "B-A-at-12");
Console.WriteLine($"Log odds ratio: {effect.Estimate:F3}, 95% interval {effect.Lower:F3} to {effect.Upper:F3}");

// Repeat the calculation on the original rows. The replay takes the seed and the grid from the record.
var replay = Fit(original.Plan.Bind(data, RunRequest.Replay(original))).Finish();
var comparison = ReplayComparison.Compare(original, replay, tolerance: 1e-9);
Console.WriteLine($"Replay: {comparison.Result}");
foreach (var method in comparison.Methods)
{
    Console.WriteLine($"  {method.MethodId}: {method.Result}");
}

// Analyze the same rows again with a simpler model, in which the groups differ by the same amount at each age.
var simpler = AnalysisPlan.Create("task-success-parallel",
        Formula.Binomial("successes", "trials").On(Formula.Intercept + years + arm))
    .WithUnit("age", "year")
    .WithSample(SampleRule.RequireComplete("cell"))
    .WithEstimand(original.Plan.Estimands[0])
    .WithMethod(original.Plan.Methods[0]);
var another = RunRequest.Reanalyze(original, 4101, AnalysisKind.Exploratory, "The slopes of the groups look alike");
var second = Fit(simpler.Bind(data, another)).Finish();

var link = second.Request.Reanalyzed!;
Console.WriteLine($"Another analysis: {link.Kind}. {link.Reason}.");
Console.WriteLine($"  It follows the first record: {link.RunFingerprint == original.ComputeFingerprint()}");
effect = second.Effect("wald", "B-A-at-12");
Console.WriteLine($"  Log odds ratio: {effect.Estimate:F3}, 95% interval {effect.Lower:F3} to {effect.Upper:F3}");

// Check the link between the two records, and put both answers side by side.
var history = StudyHistory.Create(original, second);
Console.WriteLine($"Attempts: {history.Attempts.Count}");
foreach (var item in history.Compare("B-A-at-12").Estimates)
{
    var answer = item.Effect is { } found ? $"{found.Estimate:F3}" : $"{item.Issue!.Code}";
    Console.WriteLine($"  {item.Attempt.Number}. {item.Attempt.Record.Plan.Id}, {item.MethodId}: {answer}");
}

// Fit the first method with its settings in the plan, and record its answer.
static AnalysisRun Fit(BoundAnalysis bound)
{
    var fit = GeneralizedLinearModel.FitBinomial(bound.Specification, maxIterations: 50, tolerance: 1e-9).GetFitOrThrow();
    var estimate = fit.Estimate(bound.Resolve("B-A-at-12").Contrast)[0];
    var (lower, upper) = estimate.GetConfidenceInterval(0.95);

    var run = bound.StartRun();
    run.Record(MethodOutcome.Succeeded(bound, "wald",
    [
        ReportedEffect.Create("B-A-at-12", EstimateKind.MaximumLikelihood, estimate.Estimate, 0.95, lower, upper,
            MethodValues.Empty.With("standardError", estimate.StandardError)),
    ]));
    return run;
}
