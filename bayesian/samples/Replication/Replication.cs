#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:project ../../../numerics/src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Does group B still do better than group A when other people repeat the study?
using System.Globalization;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;
using Axiotypic.Statistics.Regression;

const string Effect = "B-A-at-12";
const string Wald = "wald";
const string Nuts = "nuts";
const string NoDraws = "none";
const string MissingDraws = "missing";

// The tests put the bundle beside the published program. In a checkout it is beside this source file.
var supplied = Path.Combine(AppContext.BaseDirectory, "bundle");
if (!Directory.Exists(supplied))
{
    supplied = Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, "bundle");
}

using var page = new ConsoleContentWriter(Console.Out);
return args switch
{
    ["original", var folder] => RunOriginal(folder),
    ["replicate", var folder] => Replicate(folder, 9203),
    ["replicate", var folder, var seed] => Replicate(folder, ulong.Parse(seed, CultureInfo.InvariantCulture)),
    ["verify", var folder] => Verify(folder),
    [] => Verify(supplied),
    _ => throw new ArgumentException("Use original FOLDER, replicate FOLDER [SEED], verify FOLDER or no arguments."),
};

// The first analyst writes down the question and both methods, then fits the first study.
int RunOriginal(string folder)
{
    var age = Formula.Continuous<double>("age", Center.At(10));
    var group = Formula.Categorical<string>("group", Coding.Treatment("A"), ["A", "B", "C"]);
    var at12 = Profile.Empty.With("age", 12d);
    var plan = AnalysisPlan.Create("task-success", Formula.Binomial("successes", "trials").On(Formula.Intercept + (age * group)))
        .WithUnit("age", "year")
        .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
        .WithEstimand(Estimand.LogOddsRatio(Effect, at12.With("group", "B"), at12.With("group", "A")))
        .WithMethod(WaldLogit.Plan(Wald, new CountFitOptions { MaxIterations = 50, Tolerance = 1e-9 }, 0.95, Effect))
        .WithMethod(BayesianLogit.Plan(Nuts, CoefficientPrior.IndependentNormal(0, 1),
            new NutsRecipe { Chains = 4, Warmup = 1000, Draws = 2000 }, 0.95, Effect));

    Directory.CreateDirectory(folder);
    using (var file = Create(folder, "study.plan.json"))
    {
        plan.Save(file);
    }

    File.Copy(Path.Combine(supplied, "original.csv"), Path.Combine(folder, "original.csv"));
    var request = RunRequest.Original(4101).WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], [8, 10, 12], 10));
    return RunAndSave(folder, "original", plan, request);
}

// The second analyst has the plan and the first record. The new fit never sees the draws of the first study.
int Replicate(string folder, ulong seed)
{
    var original = LoadRecord(folder, "original");
    File.Copy(Path.Combine(supplied, "replication.csv"), Path.Combine(folder, "replication.csv"));
    var request = RunRequest.Replicate(original, seed, "Synthetic studies with separate trials in each cell")
        .WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], [10, 12, 14], 20));
    return RunAndSave(folder, "replication", LoadPlan(folder), request);
}

int RunAndSave(string folder, string study, AnalysisPlan plan, RunRequest request)
{
    var (record, posterior) = Fit(plan.Bind(ReadStudy(folder, study), request));
    using (var file = Create(folder, study + ".run"))
    {
        record.Save(file);
    }

    // The comparison needs only the draws of the estimands.
    if (posterior is not null)
    {
        using var file = Create(folder, study + ".posterior");
        posterior.Keep("estimands").Save(file);
    }

    page.WriteLine($"{study}: {record.Status}");
    foreach (var outcome in record.Outcomes.Where(outcome => outcome.Reason is not null))
    {
        page.WriteLine($"{outcome.MethodId}: {outcome.Status}. {outcome.Reason}");
    }

    return 0;
}

static (RunRecord Record, Posterior? Posterior) Fit(BoundAnalysis bound)
{
    var run = bound.StartRun();
    run.Record(WaldLogit.Run(bound, Wald).Outcome);
    var sampled = BayesianLogit.Run(bound, Nuts);
    run.Record(sampled.Outcome);
    return (run.Finish(), sampled.Posterior);
}

// Anyone with the folder can fit both studies again, check the draws against the records and read the change.
int Verify(string folder)
{
    var plan = LoadPlan(folder);
    var original = LoadRecord(folder, "original");
    var replication = LoadRecord(folder, "replication");
    var problems = new List<string>();
    if (PlanDifference.Find(plan, original.Plan).Count > 0)
    {
        problems.Add("The plan in the folder is not the plan of the original study.");
    }

    page.WriteLine($"Question: {Effect}, a log odds ratio, from the plan {plan.Id}");
    var effects = new List<EffectRow>();
    foreach (var (study, record) in new[] { ("original", original), ("replication", replication) })
    {
        page.WriteHeading(1, study);
        page.WriteLine($"{record.RowCount} rows, seed {record.Request.Seed}, {record.Status}");
        page.WriteLine($"Rows: {study}.csv. Draws: {FindDraws(folder, study, record)}.");
        Replay(folder, study, record, problems);
        effects.AddRange(record.Outcomes.Where(outcome => outcome.Status == MethodStatus.Succeeded)
            .Select(outcome => new EffectRow(study, outcome.MethodId, record.Effect(outcome.MethodId, Effect))));
    }

    // A failed or blocked method has no draws of its own. A file with that name is left from another run.
    var frequentist = FrequentistComparison.Independent(original, replication, Wald, Effect);
    var bayesian = BayesianComparison.Independent(original, LoadDraws(folder, "original", original),
        replication, LoadDraws(folder, "replication", replication), Nuts, Effect);
    AddChange(Wald, frequentist.Change, frequentist.Issues);
    AddChange(Nuts, bayesian.Change, bayesian.Issues);

    page.WriteHeading(1, "Estimates");
    page.WriteLine("The change is the replication minus the original. Each interval has a level of 95%.");
    page.WriteTable(effects,
        new("Study", row => row.Study),
        new("Method", row => row.Method),
        new("Estimate", row => row.Effect.Estimate) { Format = "F3" },
        new("Lower", row => row.Effect.Lower) { Format = "F3" },
        new("Upper", row => row.Effect.Upper) { Format = "F3" },
        new("Simulation error", row => row.Effect.Details.TryGetNumber("estimateSimulationError", out var error) ? error : null) { Format = "F3" });
    foreach (var issue in frequentist.Issues.Select(issue => (Wald, issue)).Concat(bayesian.Issues.Select(issue => (Nuts, issue))))
    {
        page.WriteLine($"{issue.Item1}, {issue.issue.Code}: {issue.issue.Message}");
    }

    page.WriteLine($"Differences between the plans: {PlanDifference.Find(original.Plan, replication.Plan).Count}");
    page.WriteLine($"Why the studies are independent: {replication.Request.Parent?.Evidence ?? "not stated"}");
    page.WriteHeading(1, "Result");
    foreach (var problem in problems)
    {
        page.WriteLine(problem);
    }

    page.WriteLine(problems.Count == 0 ? "Verified." : "Not verified.");
    return problems.Count == 0 ? 0 : 1;

    void AddChange(string method, ReportedEffect? change, IReadOnlyList<RunIssue> issues)
    {
        if (change is not null)
        {
            effects.Add(new("change", method, change));
        }

        // Other issues hold back a change for a sound reason. These say that the files do not belong together.
        if (issues.Any(issue => issue.Code is RunIssueCode.NotAReplication or RunIssueCode.DrawsUnavailable or RunIssueCode.EstimateNotComparable))
        {
            problems.Add($"The files do not support a change for {method}.");
        }
    }
}

void Replay(string folder, string study, RunRecord record, List<string> problems)
{
    var data = ReadStudy(folder, study);
    var request = RunRequest.Replay(record);
    var check = record.Plan.Check(data, request);
    if (!check.IsValid)
    {
        problems.Add($"The rows of the {study} do not fit its record.");
        foreach (var issue in check.Issues.Where(issue => issue.IsBlocking))
        {
            page.WriteLine($"{issue.Code}: {issue.Message}");
        }

        return;
    }

    // With a grid, the plan refuses a study with a missing cell or another number of trials.
    page.WriteLine(request.ExpectedGrid is null ? "The plan has no grid, so nothing checks for a missing row."
        : "The rows fill the grid of the study. None is left out.");
    var (replay, _) = Fit(record.Plan.Bind(data, request));
    foreach (var outcome in record.Outcomes)
    {
        var tolerance = FindTolerance(outcome);
        var method = ReplayComparison.Compare(record, replay, tolerance).Methods.First(method => method.MethodId == outcome.MethodId);

        // A method that gave no estimate has nothing to compare. It must stop again for the same reason.
        var isRepeated = outcome.Status == MethodStatus.Succeeded ? method.Result == ReplayResult.Match
            : (outcome.Status, outcome.Reason) == (method.Replay.Status, method.Replay.Reason);
        var result = !isRepeated ? "not repeated"
            : outcome.Status != MethodStatus.Succeeded ? "repeated"
            : method.Effects.All(effect => effect.LargestDifference == 0) ? "repeated exactly"
            : string.Create(CultureInfo.InvariantCulture, $"repeated within {tolerance:G2}");
        page.WriteLine($"{outcome.MethodId}: {outcome.Status}, {result}");
        if (outcome.Details.TryGetText("samplingCheck", out var status))
        {
            page.WriteLine($"{outcome.MethodId} sampling check: {status}");
        }

        if (!isRepeated)
        {
            problems.Add($"The replay of {outcome.MethodId} for the {study} differs from its record.");
        }
    }
}

// Another processor can round differently and send a chain along another path. Allow for that as for another seed.
static double FindTolerance(MethodOutcome outcome)
{
    if (outcome.MethodId != Nuts || outcome.Status != MethodStatus.Succeeded)
    {
        return 1e-9;
    }

    string[] names = ["estimateSimulationError", "lowerSimulationError", "upperSimulationError"];
    var details = outcome.Effects[0].Details;
    return 5 * names.Max(name => details.TryGetNumber(name, out var error) ? error : 0);
}

static StudyData ReadStudy(string folder, string study)
{
    var rows = File.ReadLines(Path.Combine(folder, study + ".csv")).Skip(1).Select(line => line.Split(',')).ToArray();
    DataFrame frame =
    [
        Series.Create(rows.Select(row => row[0]).ToArray(), name: "cell"),
        Series.Create(rows.Select(row => double.Parse(row[1], CultureInfo.InvariantCulture)).ToArray(), name: "age"),
        Series.Create(rows.Select(row => row[2]).ToArray(), name: "group"),
        Series.Create(rows.Select(row => int.Parse(row[3], CultureInfo.InvariantCulture)).ToArray(), name: "successes"),
        Series.Create(rows.Select(row => int.Parse(row[4], CultureInfo.InvariantCulture)).ToArray(), name: "trials"),
    ];
    return StudyData.FromFrame(study, "v1", frame).WithUnit("age", "year");
}

static FileStream Create(string folder, string name) => new(Path.Combine(folder, name), FileMode.CreateNew, FileAccess.Write);

static AnalysisPlan LoadPlan(string folder)
{
    using var file = File.OpenRead(Path.Combine(folder, "study.plan.json"));
    return AnalysisPlan.Load(file);
}

static RunRecord LoadRecord(string folder, string study)
{
    using var file = File.OpenRead(Path.Combine(folder, study + ".run"));
    return RunRecord.Load(file);
}

static Posterior? LoadDraws(string folder, string study, RunRecord record)
{
    if (FindDraws(folder, study, record) is NoDraws or MissingDraws)
    {
        return null;
    }

    using var file = File.OpenRead(Path.Combine(folder, study + ".posterior"));
    return ParameterDraws.Load<Posterior>(file);
}

// Gets the name of the file of draws, or says why there is none to read.
static string FindDraws(string folder, string study, RunRecord record) => !record.MethodSucceeded(Nuts) ? NoDraws
    : File.Exists(Path.Combine(folder, study + ".posterior")) ? study + ".posterior" : MissingDraws;

internal sealed record EffectRow(string Study, string Method, ReportedEffect Effect);
