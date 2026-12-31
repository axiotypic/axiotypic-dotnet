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
    ["check", var folder, var target, var access] => Check((folder, target, access)),
    [] => Check((bundle, bundle, "open"), (bundle, Path.Combine(here, "restricted"), "restricted")),
    _ => throw new ArgumentException(
        "Use preview FOLDER ACCESS, export FOLDER TARGET ACCESS, read TARGET, check FOLDER TARGET ACCESS or no arguments."),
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

// Write both reports or neither. A pair with one report from another export could mix the two kinds of access.
int Export(string folder, string target, string access)
{
    var reports = studies.Select(study => (path: PathTo(target, study), report: MakeReport(folder, study, access))).ToArray();
    Directory.CreateDirectory(target);
    var created = new List<string>();
    try
    {
        foreach (var (path, report) in reports)
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            created.Add(path);
            report.Save(file);
        }
    }
    catch
    {
        created.ForEach(File.Delete);
        throw;
    }

    Console.WriteLine($"Exported {string.Join(" and ", studies)} for {access} data.");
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

// Someone with the private records can check that the reports say what the records say, and release only what they should.
int Check(params (string Folder, string Target, string Access)[] sets)
{
    var isChecked = true;
    foreach (var (folder, target, access) in sets)
    {
        foreach (var study in studies)
        {
            var published = Lines(File.ReadAllText(PathTo(target, study)));
            var expected = Lines(TextOf(MakeReport(folder, study, access)));
            if (published.SequenceEqual(expected))
            {
                Console.WriteLine($"{study}, {access}: the report agrees with the record");
                continue;
            }

            // Print only the place. Either line can have a private value, and the output can end up in a public log.
            var same = published.Zip(expected).TakeWhile(pair => pair.First == pair.Second).Count();
            Console.WriteLine($"{study}, {access}: the report differs at line {same + 1}");
            isChecked = false;
        }
    }

    Console.WriteLine(isChecked ? "Checked." : "Not checked.");
    return isChecked ? 0 : 1;
}

static PublicReport MakeReport(string folder, string study, string access)
{
    var record = LoadRecord(folder, study);
    return PublicReport.Create(record, Disclose(record, access));
}

static Disclosure Disclose(RunRecord record, string access)
{
    const string Code = "https://github.com/axiotypic/axiotypic-dotnet/tree/v0.26.0/bayesian/samples/Replication";
    const string Rows = "https://github.com/axiotypic/axiotypic-dotnet/blob/v0.26.0/bayesian/samples/Replication/bundle";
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
            var disclosure = Disclosure.Create(AnalysisKind.Planned, Code, $"The rows are in {Rows}/{record.StudyId}.csv")
                .WithRemark(Remark).WithSignificantDigits(17).AllowHashes().ReleaseExpectedGrid().ReleaseEvidence().ReleasePlanChangeReason();
            return record.Outcomes.Aggregate(disclosure, (all, outcome) => all.ReleaseReason(outcome.MethodId)
                .ReleaseDetails(outcome.MethodId, [.. outcome.Details.Names, .. outcome.Effects.SelectMany(effect => effect.Details.Names)]));
        default:
            throw new ArgumentException($"The access is open or restricted, and not {access}.");
    }
}

static string TextOf(PublicReport report)
{
    using var text = new MemoryStream();
    report.Save(text);
    return Encoding.UTF8.GetString(text.ToArray());
}

// Git can change the line ends of a text file.
static string[] Lines(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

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
