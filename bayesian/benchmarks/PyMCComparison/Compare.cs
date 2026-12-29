#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Statistics.Bayesian.PyMCComparison
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include Datasets.cs
#:include Models.cs
#:include Scoring.cs
#:include Engines.cs
#:include Study.cs
#:include Machine.cs
#:include Report.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Axiotypic.Statistics.Bayesian.PyMCComparison;

const string Usage = """
    Compare.cs run <file> [part ...] [model ...] [--repeats <n>]
        Runs the comparison on this machine and adds the rows to the file. It skips what the file already has,
        so run the same command again to continue after a stop. The default is every part and model, 5 repeats.
        Parts:  check gradients matched defaults launch
        Models: schools radon logistic items visits growth curve volatility
    Compare.cs report <file> [file ...]
        Writes tables from one file, or compares the machines of several.
    """;

switch (args)
{
    case ["run", var file, .. var rest] when Selection.Parse(rest) is { } selection:
        return Run(file, selection);
    case ["report", _, ..]:
        Report.Write(args[1..], Console.Out);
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
    Console.WriteLine(fit[model.Parameters[0].Name].Summary().Mean);
}

static int Run(string file, Selection selection)
{
    var directory = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
    Machine.InstallPython(directory);
    var data = JsonSerializer.Serialize(Datasets.Create(directory));
    var machine = JsonSerializer.SerializeToNode(Machine.Read(directory, data, selection.Repeats), JsonSerializerOptions.Web)!
        .AsObject();
    machine.Insert(0, "kind", "machine");
    var done = new HashSet<(string, string)>();
    if (File.Exists(file))
    {
        var rows = File.ReadAllLines(file).Select(line => JsonNode.Parse(line)!.AsObject()).ToArray();
        if (rows is [] || !JsonNode.DeepEquals(rows[0], machine))
        {
            Console.Error.WriteLine($"{file} is from another machine, version or number of repeats. Choose another file.");
            Console.Error.WriteLine($"File:    {(rows is [] ? "empty" : rows[0].ToJsonString())}");
            Console.Error.WriteLine($"Current: {machine.ToJsonString()}");
            return 2;
        }

        done.UnionWith(rows[1..].Select(r => ((string)r["part"]!, (string)r["model"]!)));
    }
    else
    {
        File.WriteAllText(file, machine.ToJsonString() + "\n");
    }

    if (Environment.ProcessorCount < 4)
    {
        Console.Error.WriteLine("This machine has fewer than four processors, so the four chains will share them.");
    }

    var clock = Stopwatch.StartNew();
    var path = Path.GetTempFileName();
    try
    {
        File.WriteAllText(path, data);
        foreach (var part in selection.Parts)
        {
            foreach (var model in selection.ModelNames.Where(m => !done.Contains((part, m))))
            {
                // Write the rows of a part together, so that a stopped run leaves no part half done.
                var rows = new List<string>();
                var agree = new Study(directory, path, part, row =>
                {
                    rows.Add(row.ToJsonString());
                    var time = (double?)(row["sampling"] ?? row["seconds"]);
                    Console.Error.WriteLine(FormattableString.Invariant(
                        $"{clock.Elapsed:hh\\:mm\\:ss} {part} {model} {row["kind"]} {row["engine"]} {time:G3}"));
                }).Run(model, selection.Repeats);
                if (!agree)
                {
                    Console.Error.WriteLine($"The two declarations of {model} disagree: {rows[^1]}");
                    return 1;
                }

                File.AppendAllLines(file, rows);
            }
        }
    }
    finally
    {
        File.Delete(path);
    }

    return 0;
}

/// <summary>What to run. An empty list of parts or models means all of them.</summary>
internal sealed record Selection(string[] Parts, string[] ModelNames, int Repeats)
{
    internal static Selection? Parse(string[] arguments)
    {
        var repeats = 5;
        if (arguments is [.. var names, "--repeats", var count])
        {
            if (!int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out repeats) || repeats == 0)
            {
                return null;
            }

            arguments = names;
        }

        string[] parts = [.. Study.Parts.Intersect(arguments)];
        string[] models = [.. Models.Names.Intersect(arguments)];
        return arguments.Except(parts).Except(models).Any() ? null
            : new(parts is [] ? Study.Parts : parts, models is [] ? Models.Names : models, repeats);
    }
}
