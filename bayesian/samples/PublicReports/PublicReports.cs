#!/usr/bin/env -S dotnet --
#:project ../../../numerics/src/Axiotypic.Statistics.Modeling/Axiotypic.Statistics.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// What can other people read about two studies, and what can they no longer check?
using System.Text;
using Axiotypic.Statistics.Modeling.Plans;

string[] studies = ["original", "replication"];

// The tests put the reports beside the published program. In a checkout they are beside this source file.
var here = AppContext.BaseDirectory;
if (!Directory.Exists(Path.Combine(here, "restricted")))
{
    here = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
}

var bundle = Path.Combine(here, "..", "Replication", "bundle");
return args switch
{
    ["preview", var folder, var access] => Preview(folder, access),
    ["export", var folder, var target, var access] => Export(folder, target, access),
    ["read", var target] => Read(target),
    ["check", var folder, var target] => Check(folder, target),
    [] => Math.Max(Check(bundle, bundle), Check(bundle, Path.Combine(here, "restricted"))),
    _ => throw new ArgumentException("Use preview FOLDER ACCESS, export FOLDER TARGET ACCESS, read TARGET, check FOLDER TARGET or no arguments."),
};

// The authors read everything that the files would have. This writes no file.
int Preview(string folder, string access)
{
    foreach (var study in studies)
    {
        Console.WriteLine(MakeReport(folder, study, access));
    }

    return 0;
}

// Make both reports before the first file, so that a refused report leaves nothing behind.
int Export(string folder, string target, string access)
{
    var reports = studies.Select(study => (study, report: MakeReport(folder, study, access))).ToArray();
    Directory.CreateDirectory(target);
    foreach (var (study, report) in reports)
    {
        using var file = new FileStream(PathTo(target, study), FileMode.CreateNew, FileAccess.Write);
        report.Save(file);
        Console.WriteLine($"{study}: exported for {access} data");
    }

    return 0;
}

// A reader has only the exported files.
int Read(string target)
{
    foreach (var study in studies)
    {
        Console.WriteLine(LoadReport(target, study));
    }

    return 0;
}

// Someone with the private records can check that the reports say what the records say.
int Check(string folder, string target)
{
    var problems = 0;
    foreach (var study in studies)
    {
        string[] published, expected;
        try
        {
            var report = LoadReport(target, study);
            (published, expected) = (Lines(report), Lines(PublicReport.Create(LoadRecord(folder, study), report.Disclosure)));
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException)
        {
            Console.WriteLine($"{study}: the report cannot be checked. {exception.Message}");
            problems++;
            continue;
        }

        if (published.SequenceEqual(expected))
        {
            Console.WriteLine($"{study}: the report agrees with the record");
            continue;
        }

        var line = published.Zip(expected).TakeWhile(pair => pair.First == pair.Second).Count();
        Console.WriteLine($"{study}: the report differs from the record");
        Console.WriteLine($"  report: {published[line].Trim()}");
        Console.WriteLine($"  record: {expected[line].Trim()}");
        problems++;
    }

    Console.WriteLine(problems == 0 ? "Checked." : "Not checked.");
    return problems == 0 ? 0 : 1;
}

static PublicReport MakeReport(string folder, string study, string access)
{
    var record = LoadRecord(folder, study);
    return PublicReport.Create(record, Disclose(record, access));
}

static Disclosure Disclose(RunRecord record, string access)
{
    const string Code = "https://github.com/axiotypic/axiotypic-dotnet/tree/v0.26.0/bayesian/samples/Replication";
    const string Remark = "The rows are synthetic. The statements about planning and access are examples.";
    switch (access)
    {
        case "restricted":
            // These say whether each method finished well. They add little to what the estimates already tell about the rows.
            return Disclosure.Create(AnalysisKind.Planned, Code,
                    "Write to data@example.org. A committee decides within a month. With the rows you also get the record.")
                .WithRemark(Remark)
                .ReleaseDetails("wald", "fitStatus", "standardError")
                .ReleaseDetails("nuts", "divergences", "estimateSimulationError", "samplingCheck");
        case "open":
            // Anyone can get these rows, so nothing in the record needs protection.
            var disclosure = Disclosure.Create(AnalysisKind.Planned, Code, $"The rows are in {record.StudyId}.csv, beside this report.")
                .WithRemark(Remark).WithSignificantDigits(17).AllowHashes().ReleaseExpectedGrid().ReleaseEvidence().ReleasePlanChangeReason();
            return record.Outcomes.Aggregate(disclosure, (all, outcome) => all.ReleaseReason(outcome.MethodId)
                .ReleaseDetails(outcome.MethodId, [.. outcome.Details.Names, .. outcome.Effects.SelectMany(effect => effect.Details.Names)]));
        default:
            throw new ArgumentException($"The access is open or restricted, and not {access}.");
    }
}

// Git can change the line ends of a text file, so compare what the reports say and not the bytes of their files.
static string[] Lines(PublicReport report)
{
    using var text = new MemoryStream();
    report.Save(text);
    return Encoding.UTF8.GetString(text.ToArray()).Split('\n');
}

static string PathTo(string folder, string study) => Path.Combine(folder, study + ".report.json");

static PublicReport LoadReport(string folder, string study)
{
    using var file = File.OpenRead(PathTo(folder, study));
    return PublicReport.Load(file);
}

static RunRecord LoadRecord(string folder, string study)
{
    using var file = File.OpenRead(Path.Combine(folder, study + ".run"));
    return RunRecord.Load(file);
}
