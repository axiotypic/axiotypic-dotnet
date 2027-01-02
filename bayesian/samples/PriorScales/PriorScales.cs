#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// How much does the answer depend on the prior, and what did we try to find out?
using System.Globalization;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;

const string Effect = "B-A-at-12";
const string Nuts = "nuts";

// The tests put the rows beside the published program. In a checkout they are beside this source file.
var rows = Path.Combine(AppContext.BaseDirectory, "..", "Replication", "bundle", "original.csv");
if (!File.Exists(rows))
{
    rows = Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, "..", "Replication", "bundle", "original.csv");
}

using var page = new ConsoleContentWriter(Console.Out);
return args switch
{
    ["declare", var folder] => Declare(folder),
    ["fit", var folder] => FitDeclared(folder),
    ["explore", var folder] => Explore(folder),
    ["report", var folder] => Report(folder),
    [] => RunAll(),
    _ => throw new ArgumentException("Use declare FOLDER, fit FOLDER, explore FOLDER, report FOLDER or no arguments."),
};

int RunAll()
{
    var folder = Directory.CreateTempSubdirectory("prior-scales-").FullName;
    try
    {
        return Declare(folder) + FitDeclared(folder) + Explore(folder) + Report(folder);
    }
    finally
    {
        Directory.Delete(folder, recursive: true);
    }
}

// Before anyone fits the study, write down the main analysis and the two other priors to try.
int Declare(string folder)
{
    Directory.CreateDirectory(folder);
    File.Copy(rows, Path.Combine(folder, "rows.csv"));
    foreach (var plan in new[]
    {
        MakePlan("prior-1", 1),
        MakePlan("prior-0.5", 0.5),

        // This plan has a mistake, which nobody sees yet. It should ask for 2,000 draws.
        MakePlan("prior-2", 2, draws: 200_000_000),
    })
    {
        using var file = Create(folder, plan.Id + ".plan.json");
        plan.Save(file);
    }

    return 0;
}

// Fit the three plans as they are. Each of the other two names the main analysis as the run that it follows.
int FitDeclared(string folder)
{
    var main = FitAndSave(folder, LoadPlan(folder, "prior-1"), RunRequest.Original(4101));
    FitAndSave(folder, LoadPlan(folder, "prior-0.5"),
        RunRequest.Reanalyze(main, 4102, AnalysisKind.Planned, "To see whether a narrower prior changes the answer"));
    FitAndSave(folder, LoadPlan(folder, "prior-2"),
        RunRequest.Reanalyze(main, 4103, AnalysisKind.Planned, "To see whether a wider prior changes the answer"));
    return 0;
}

// Two more fits, which someone chose after they saw the results. Neither was planned, so neither says that it was.
int Explore(string folder)
{
    var again = FitAndSave(folder, MakePlan("prior-2-again", 2), RunRequest.Reanalyze(LoadRecord(folder, "prior-2"), 4104,
        AnalysisKind.Exploratory, "The declared plan asked for too many draws by mistake. The prior is the declared one"));
    FitAndSave(folder, MakePlan("prior-4", 4), RunRequest.Reanalyze(again, 4105,
        AnalysisKind.Exploratory, "The estimate still grew when the scale went from 1 to 2"));
    return 0;
}

// Read every record, check that they belong together, and set the refits beside small changes to the main analysis.
int Report(string folder)
{
    var problems = new List<string>();
    try
    {
        var history = StudyHistory.Create([.. Names(folder, ".run").Select(name => LoadRecord(folder, name))]);
        page.WriteHeading(1, "Attempts");
        page.WriteLine(history);
        CheckDeclared(folder, history, problems);
        ShowEstimates(history);
        ShowSensitivity(folder, history.Primary.Record, problems);
    }
    catch (Exception exception) when (exception is ArgumentException or FormatException or OverflowException or IOException)
    {
        problems.Add(exception.Message);
    }

    page.WriteHeading(1, "Result");
    foreach (var problem in problems)
    {
        page.WriteLine(problem);
    }

    page.WriteLine(problems.Count == 0 ? "Verified." : "Not verified.");
    return problems.Count == 0 ? 0 : 1;
}

// A history cannot know about an attempt that nobody gave it. The declared plans show which attempts there must be.
static void CheckDeclared(string folder, StudyHistory history, List<string> problems)
{
    var declared = Names(folder, ".plan.json").Select(name => LoadPlan(folder, name)).ToArray();
    var repeated = declared.GroupBy(plan => plan.Id).Where(plans => plans.Count() > 1).Select(plans => plans.Key).ToArray();
    problems.AddRange(repeated.Select(name => $"More than one declared plan has the name {name}."));
    var planned = history.Attempts.Where(attempt => attempt.Record.Request.Reanalyzed is null or { Kind: AnalysisKind.Planned }).ToArray();
    foreach (var attempt in planned)
    {
        var plan = attempt.Record.Plan;
        if (Array.Find(declared, expected => expected.Id == plan.Id) is not { } expected)
        {
            problems.Add($"Attempt {attempt.Number} was planned, but no declared plan has the name {plan.Id}.");
        }
        else if (!repeated.Contains(plan.Id) && PlanDifference.Find(expected, plan) is [var difference, ..])
        {
            problems.Add($"Attempt {attempt.Number} did not use the declared plan {plan.Id}. {difference}");
        }
    }

    problems.AddRange(declared.Where(plan => !planned.Any(attempt => attempt.Record.Plan.Id == plan.Id))
        .Select(plan => $"There is no run of the declared plan {plan.Id}."));
}

void ShowEstimates(StudyHistory history)
{
    var comparison = history.Compare(Effect);
    page.WriteHeading(1, "Estimates");
    page.WriteLine($"Question: {Effect}, a log odds ratio.");
    page.WriteTable(comparison.Estimates,
        new("Attempt", item => item.Attempt.Number),
        new("Prior scale", item => ReadScale(item.Attempt.Record.Plan)),
        new("Kind", item => item.Attempt.Record.Request.Reanalyzed is { } link ? link.Kind : "First run"),
        new("Sampling check", item => ReadCheck(item.Attempt.Record)),
        new("Estimate", item => item.Effect?.Estimate) { Format = "F3" },
        new("Lower", item => item.Effect?.Lower) { Format = "F3" },
        new("Upper", item => item.Effect?.Upper) { Format = "F3" },
        new("Level", item => item.Effect?.Level),
        new("Simulation error", item => item.Effect is { } effect && effect.Details.TryGetNumber("estimateSimulationError", out var error) ? error : null)
        {
            Format = "F3",
        });
    foreach (var issue in comparison.Estimates.Select(item => item.Issue).OfType<RunIssue>().Concat(comparison.Notes))
    {
        page.WriteLine($"{issue.Code}: {issue.Message}");
    }
}

// A record has no draws. Fit the main analysis again from its rows, and check that it gives the recorded answer.
void ShowSensitivity(string folder, RunRecord main, List<string> problems)
{
    if (!main.MethodSucceeded(Nuts))
    {
        problems.Add("The first run gave no estimate, so it has no sensitivity.");
        return;
    }

    var data = ReadStudy(folder);
    var request = RunRequest.Replay(main);
    if (!main.Plan.Check(data, request).IsValid)
    {
        problems.Add("The rows do not fit the record of the first run.");
        return;
    }

    var bound = main.Plan.Bind(data, request);
    var result = BayesianLogit.Run(bound, Nuts);
    if (ReplayComparison.Compare(main, Record(bound, result), FindTolerance(main)).Methods[0].Result != ReplayResult.Match)
    {
        problems.Add("The first run gives another answer now than in its record.");
        return;
    }

    var sensitivity = result.Sensitivity();
    page.WriteHeading(1, "Small changes to the first run");
    page.WriteLine("Each row gives the draws of the first run new weights. Nothing is fitted again.");
    (string Part, double Power, UpdatedPosterior Draws)[] changes =
    [
        ("Prior", 0.99, sensitivity.WeakerPrior), ("Prior", 1.01, sensitivity.StrongerPrior),
        ("Likelihood", 0.99, sensitivity.WeakerLikelihood), ("Likelihood", 1.01, sensitivity.StrongerLikelihood),
    ];
    var scale = ReadScale(main.Plan);
    page.WriteTable(changes,
        new("Part", row => row.Part),
        new("Power", row => row.Power) { Format = "F2" },
        new("Prior scale", row => row.Part == "Prior" ? scale / Math.Sqrt(row.Power) : scale) { Format = "F3" },
        new("Weight check", row => row.Draws.UpdateDiagnostics.WeightCheck.Passed ? "passed" : "failed"),
        new("Estimate", row => row.Draws["estimands"].Summary(0).Mean) { Format = "F3" });
    var effect = sensitivity.Quantities.First(quantity => quantity.Variable.Name == "estimands");
    page.WriteLine($"Sensitivity to the prior: {effect.Prior:F3}. Sensitivity to the likelihood: {effect.Likelihood:F3}.");
}

RunRecord FitAndSave(string folder, AnalysisPlan plan, RunRequest request)
{
    var bound = plan.Bind(ReadStudy(folder), request);
    var record = Record(bound, BayesianLogit.Run(bound, Nuts));
    using var file = Create(folder, plan.Id + ".run");
    record.Save(file);
    return record;
}

static RunRecord Record(BoundAnalysis bound, BayesianLogitResult result)
{
    var run = bound.StartRun();
    run.Record(result.Outcome);
    return run.Finish();
}

static AnalysisPlan MakePlan(string id, double priorScale, int draws = 2000)
{
    var age = Formula.Continuous<double>("age", Center.At(10));
    var group = Formula.Categorical<string>("group", Coding.Treatment("A"), ["A", "B", "C"]);
    var at12 = Profile.Empty.With("age", 12d);
    return AnalysisPlan.Create(id, Formula.Binomial("successes", "trials").On(Formula.Intercept + (age * group)))
        .WithUnit("age", "year")
        .WithSample(SampleRule.RequireComplete("cell"))
        .WithEstimand(Estimand.LogOddsRatio(Effect, at12.With("group", "B"), at12.With("group", "A")))
        .WithMethod(BayesianLogit.Plan(Nuts, CoefficientPrior.IndependentNormal(0, priorScale),
            new NutsRecipe { Chains = 4, Warmup = 1000, Draws = draws }, 0.95, Effect));
}

static double? ReadScale(AnalysisPlan plan) =>
    plan.Methods[0].Settings.TryGetNumber("priorStandardDeviation", out var scale) ? scale : null;

static string ReadCheck(RunRecord record) =>
    record.Outcomes[0].Details.TryGetText("samplingCheck", out var status) ? status : "no draws";

// Another processor can round differently and send a chain along another path. Allow for that as for another seed.
static double FindTolerance(RunRecord record)
{
    string[] names = ["estimateSimulationError", "lowerSimulationError", "upperSimulationError"];
    var details = record.Effect(Nuts, Effect).Details;
    return 5 * names.Max(name => details.TryGetNumber(name, out var error) ? error : 0);
}

static StudyData ReadStudy(string folder)
{
    var rows = File.ReadLines(Path.Combine(folder, "rows.csv")).Skip(1).Select(line => line.Split(',')).ToArray();
    if (Array.FindIndex(rows, row => row.Length != 5) is >= 0 and var index)
    {
        throw new FormatException($"Line {index + 2} of rows.csv has {rows[index].Length} values, not 5.");
    }

    DataFrame frame =
    [
        Series.Create(rows.Select(row => row[0]).ToArray(), name: "cell"),
        Series.Create(rows.Select(row => double.Parse(row[1], CultureInfo.InvariantCulture)).ToArray(), name: "age"),
        Series.Create(rows.Select(row => row[2]).ToArray(), name: "group"),
        Series.Create(rows.Select(row => int.Parse(row[3], CultureInfo.InvariantCulture)).ToArray(), name: "successes"),
        Series.Create(rows.Select(row => int.Parse(row[4], CultureInfo.InvariantCulture)).ToArray(), name: "trials"),
    ];
    return StudyData.FromFrame("original", "v1", frame).WithUnit("age", "year");
}

static string[] Names(string folder, string ending) =>
    [.. Directory.GetFiles(folder, "*" + ending).Select(path => Path.GetFileName(path)[..^ending.Length]).Order(StringComparer.Ordinal)];

static FileStream Create(string folder, string name) => new(Path.Combine(folder, name), FileMode.CreateNew, FileAccess.Write);

static AnalysisPlan LoadPlan(string folder, string name)
{
    using var file = File.OpenRead(Path.Combine(folder, name + ".plan.json"));
    return AnalysisPlan.Load(file);
}

static RunRecord LoadRecord(string folder, string name)
{
    using var file = File.OpenRead(Path.Combine(folder, name + ".run"));
    return RunRecord.Load(file);
}
