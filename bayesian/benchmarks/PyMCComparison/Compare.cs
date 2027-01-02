#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Statistics.Bayesian.PyMCComparison
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include ../../../eng/benchmarks/*.cs
#:include Datasets.cs
#:include Models.cs
#:include Scoring.cs
#:include Engines.cs
#:include StanCsv.cs
#:include StanCheck.cs
#:include Study.cs
#:include Report.cs
#:include Versions.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Axiotypic.Benchmarking;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.PyMCComparison;

const string Usage = """
    Compare.cs run <file> [part ...] [model ...] [--repeats <n>] [--no-python]
        Runs the comparison on this machine and adds the rows to the file. It skips what the file already has,
        so run the same command again to continue after a stop. The default is every part and model, 5 repeats.
        With --no-python it times Axiotypic alone. It then needs no Python, and leaves out the check.
        Parts:  check gradients matched defaults launch
        Models: schools radon logistic items visits growth curve volatility
    Compare.cs check-stan <cmdstan-directory> [model ...]
        Builds the selected models with CmdStan and checks their log densities and gradients. Needs no Python.
    Compare.cs report <file> [file ...]
        Writes tables from one file, or compares the machines of several.
    Compare.cs versions <commit> [part ...] [model ...] [--pairs <n>] [--limit <ratio>] [--results <file>]
        Times the library of that commit against the one in this checkout, edits included. It exits with 1 when
        a model is slower beyond the limit. The default is every part and model, 9 pairs, and a limit of 1.1,
        which is a tenth slower. With --results it also writes the ratio of each pair to a new file.
        Parts:  gradients fits
    """;

var directory = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
if (args is ["run" or "versions" or "check-stan", ..] && Machine.IsDebugBuild(typeof(NutsOptions).Assembly))
{
    Console.Error.WriteLine("This is a Debug build, which can be ten times as slow. Add '-c Release' before the '--'.");
    return 2;
}

switch (args)
{
    case ["run", var file, .. var rest]
        when Selection.Parse(rest, Study.Parts, Models.Names, ["--repeats"], ["--no-python"]) is { } chosen
            && chosen.Count("--repeats", 5) is { } repeats and >= 1
            && !(chosen.Has("--no-python") && rest.Contains("check")):
        return Run(directory, file, chosen, repeats, python: !chosen.Has("--no-python"));
    case ["check-stan", var cmdstan, .. var rest]
        when Selection.Parse(rest, [], Models.Names, [], []) is { } chosen:
        return StanCheck.Run(directory, Path.GetFullPath(cmdstan), chosen.Names);
    case ["report", _, ..]:
        Report.Write(args[1..], Console.Out);
        return 0;
    case ["versions", var commit, .. var rest]
        when Selection.Parse(rest, Versions.Parts, Models.Names, ["--pairs", "--limit", "--results"], []) is { } chosen
            && chosen.Count("--pairs", 9) is { } pairs and >= Judgment.FewestPairs
            && chosen.Ratio("--limit", 1.1) is { } limit and >= 1:
        return Versions.Compare(directory, commit, chosen, pairs, limit, Console.Out);
    case ["serve", var model, var path]:
        // Another build of this program that Versions starts and sends commands to.
        Worker.Serve(model, path);
        return 0;
    case ["once", var model, var path, var seed, var warmup, var draws, var target]:
        // A fresh process that fits one model. Study.Launch starts it and times it.
        Once(model, path, Integer(seed), new(Integer(warmup), Integer(draws), double.Parse(target, CultureInfo.InvariantCulture)));
        return 0;
    default:
        Console.Error.WriteLine(Usage);
        return 2;
}

static int Integer(string text) => int.Parse(text, CultureInfo.InvariantCulture);

static void Once(string name, string path, int seed, Settings settings)
{
    var model = Models.Build(name, JsonElement.Parse(File.ReadAllText(path)).GetProperty(name)).Compile();
    var fit = model.Sample(AxiotypicEngine.Options(seed, settings));
    Console.WriteLine(fit[model.Parameters[0].Name].Summary(0).Mean);
}

static int Run(string directory, string file, Selection selection, int repeats, bool python)
{
    JsonElement? about = null;
    if (python)
    {
        PythonEnvironment.Install(directory);
        about = PythonEnvironment.About(directory, Path.Combine(directory, "fit.py"), "about");
    }

    var data = JsonSerializer.Serialize(Datasets.Create(directory));
    var machine = Machine.Read(directory, about, Machine.Hash(directory, data, "Models.cs", "models.py"), Study.DescribeSettings(),
        Machine.Hash(directory, "", "Study.cs", "Engines.cs", "Scoring.cs", "fit.py", "../../../eng/benchmarks/TurnTimer.cs",
            "../../../eng/benchmarks/PythonEnvironment.cs"), repeats);
    if (ResultFile.Open(file, machine.ToRow(), Console.Error) is not { } results)
    {
        return 2;
    }

    var done = results.Earlier.Select(r => ((string)r["part"]!, (string)r["model"]!)).ToHashSet();
    if (Environment.ProcessorCount < 4)
    {
        Console.Error.WriteLine("This machine has fewer than four processors, so the four chains will share them.");
    }

    var clock = Stopwatch.StartNew();
    var path = Path.GetTempFileName();
    try
    {
        File.WriteAllText(path, data);
        foreach (var part in selection.Parts.Where(p => python || p != "check"))
        {
            foreach (var model in selection.Names.Where(m => !done.Contains((part, m))))
            {
                var rows = new List<string>();
                var agree = new Study(directory, path, part, python, row =>
                {
                    rows.Add(row.ToJsonString());
                    var time = (double?)(row["sampling"] ?? row["seconds"]);
                    Console.Error.WriteLine(FormattableString.Invariant(
                        $"{clock.Elapsed:hh\\:mm\\:ss} {part} {model} {row["kind"]} {row["engine"]} {time:G3}"));
                }).Run(model, repeats);
                if (!agree)
                {
                    Console.Error.WriteLine($"The two declarations of {model} disagree: {rows[^1]}");
                    return 1;
                }

                results.Add(rows);
            }
        }
    }
    finally
    {
        File.Delete(path);
    }

    return 0;
}
