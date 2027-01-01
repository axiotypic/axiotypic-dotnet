#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Modeling/Axiotypic.Statistics.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// No library has this method. The plan says where its code is, which version it is and what to start.
var plan = PlanFor("1.0.0");

DataFrame frame =
[
    Series.Create(["clinic", "home"], name: "row"),
    Series.Create(["clinic", "home"], name: "place"),
    Series.Create([12, 17], name: "successes"),
    Series.Create([20, 20], name: "trials"),
];
var data = StudyData.FromFrame("visits", "v1", frame);
var first = Fit(plan.Bind(data, RunRequest.Original(1)), hasMistake: true);
Print("First run", first);

// A replay needs the version in the record.
var corrected = PlanFor("1.0.1");
foreach (var issue in corrected.Check(data, RunRequest.Replay(first)).Issues)
{
    Console.WriteLine($"Replay with version 1.0.1: {issue.Code}");
}

// The first version left the failures out of the standard error. The correction is another analysis of the same rows.
var request = RunRequest.Reanalyze(first, 1, AnalysisKind.Exploratory, "Version 1.0.0 left the failures out of the standard error");
var second = Fit(corrected.Bind(data, request), hasMistake: false);
Print("Corrected run", second);
foreach (var difference in PlanDifference.Find(first.Plan, second.Plan))
{
    Console.WriteLine($"  {difference}");
}

static AnalysisPlan PlanFor(string version) =>
    AnalysisPlan.Create("visits-v1", Formula.Binomial("successes", "trials")
            .On(Formula.Intercept + Formula.Categorical("place", Coding.Treatment("clinic"), ["clinic", "home"])))
        .WithSample(SampleRule.RequireComplete("row"))
        .WithEstimand(Estimand.LogOddsRatio("home-clinic", Profile.Empty.With("place", "home"), Profile.Empty.With("place", "clinic")))
        .WithMethod(MethodSpec.Create("by-hand", "two-place-logit", 1, "home-clinic")
            .WithSettings(MethodValues.Empty.With("level", 0.95))
            .WithCode(MethodCode.Create("https://example.org/visits", version, "Fit")));

// Stands for the code at that address. With one group of rows for each place, the fit of the model has a formula.
static RunRecord Fit(BoundAnalysis bound, bool hasMistake)
{
    var counts = (BinomialResponse)bound.Specification.Response;
    var (clinic, home) = (counts.Successes[0], counts.Successes[1]);
    var (clinicFailures, homeFailures) = (counts.Trials[0] - clinic, counts.Trials[1] - home);
    var estimate = Math.Log((double)home / homeFailures) - Math.Log((double)clinic / clinicFailures);
    var variance = (1d / clinic) + (1d / home) + (hasMistake ? 0 : (1d / clinicFailures) + (1d / homeFailures));
    var margin = 1.959963984540054 * Math.Sqrt(variance);

    var run = bound.StartRun();
    run.Record(MethodOutcome.Succeeded(bound, "by-hand",
        [ReportedEffect.Create("home-clinic", EstimateKind.MaximumLikelihood, estimate, 0.95, estimate - margin, estimate + margin)]));
    return run.Finish();
}

static void Print(string name, RunRecord record)
{
    var effect = record.Effect("by-hand", "home-clinic");
    Console.WriteLine($"{name}: {effect.Estimate:F3}, 95% interval {effect.Lower:F3} to {effect.Upper:F3}");
    Console.WriteLine($"  Code: {record.Plan.Methods[0].Code}");
}
