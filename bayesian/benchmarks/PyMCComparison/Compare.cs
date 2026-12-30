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
#:include Versions.cs
#:include Judgment.cs
#:include Timing.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Axiotypic.Statistics.Bayesian.PyMCComparison;

const string Usage = """
    Compare.cs run <file> [part ...] [model ...] [--repeats <n>] [--no-python]
        Runs the comparison on this machine and adds the rows to the file. It skips what the file already has,
        so run the same command again to continue after a stop. The default is every part and model, 5 repeats.
        With --no-python it times Axiotypic alone. It then needs no Python, and leaves out the check.
        Parts:  check gradients matched defaults launch
        Models: schools radon logistic items visits growth curve volatility
    Compare.cs report <file> [file ...]
        Writes tables from one file, or compares the machines of several.
    Compare.cs versions <commit> [part ...] [model ...] [--pairs <n>] [--limit <ratio>]
        Times the library of that commit against the one in this checkout, edits included. It exits with 1 when
        a model is slower beyond the limit. The default is every part and model, 9 pairs, and a limit of 1.1,
        which is a tenth slower.
        Parts:  gradients fits
    """;

var directory = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
switch (args)
{
    case ["run", var file, .. var rest]
        when Selection.Parse(rest, Study.Parts, ["--repeats"], ["--no-python"]) is { } chosen
            && chosen.Number("--repeats", 5) is var repeats and >= 1 and <= 1000
            && !(chosen.Has("--no-python") && rest.Contains("check")):
        return Run(directory, file, chosen, (int)repeats, python: !chosen.Has("--no-python"));
    case ["report", _, ..]:
        Report.Write(args[1..], Console.Out);
        return 0;
    case ["versions", var commit, .. var rest]
        when Selection.Parse(rest, Versions.Parts, ["--pairs", "--limit"], []) is { } chosen
            && chosen.Number("--pairs", 9) is var pairs and >= Judgment.FewestPairs and <= 1000
            && chosen.Number("--limit", 1.1) is var limit and >= 1:
        return Versions.Compare(directory, commit, chosen.Parts, chosen.ModelNames, (int)pairs, limit, Console.Out);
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
    Console.WriteLine(fit[model.Parameters[0].Name].Summary().Mean);
}

static int Run(string directory, string file, Selection selection, int repeats, bool python)
{
    if (python)
    {
        Machine.InstallPython(directory);
    }

    var data = JsonSerializer.Serialize(Datasets.Create(directory));
    var machine = JsonSerializer.SerializeToNode(Machine.Read(directory, data, repeats, python), JsonSerializerOptions.Web)!
        .AsObject();
    machine.Insert(0, "kind", "machine");
    var lines = new List<string> { machine.ToJsonString() };
    var done = new HashSet<(string, string)>();
    if (File.Exists(file))
    {
        lines = [.. File.ReadAllLines(file)];
        var rows = lines.ConvertAll(line => JsonNode.Parse(line)!.AsObject());
        var different = machine.Where(f => rows is [] || !JsonNode.DeepEquals(rows[0][f.Key], f.Value)).ToArray();
        if (different.Length > 0)
        {
            Console.Error.WriteLine($"{file} holds results that these cannot join. Choose another file. What differs:");
            foreach (var (name, value) in different)
            {
                Console.Error.WriteLine($"  {name}: {(rows is [] ? "nothing" : rows[0][name] ?? "nothing")} in the file, {value} now");
            }

            return 2;
        }

        done.UnionWith(rows.Skip(1).Select(r => ((string)r["part"]!, (string)r["model"]!)));
    }
    else
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        Save(file, lines);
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
        foreach (var part in selection.Parts.Where(p => python || p != "check"))
        {
            foreach (var model in selection.ModelNames.Where(m => !done.Contains((part, m))))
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

                lines.AddRange(rows);
                Save(file, lines);
            }
        }
    }
    finally
    {
        File.Delete(path);
    }

    return 0;
}

// Replaces the file in one step, so that a stop at any moment leaves only whole parts in it.
static void Save(string file, List<string> lines)
{
    File.WriteAllLines(file + ".tmp", lines);
    File.Move(file + ".tmp", file, overwrite: true);
}

/// <summary>What a command runs. When the arguments name no part or no model, it is all of them.</summary>
internal sealed record Selection(string[] Parts, string[] ModelNames, Dictionary<string, string> Options)
{
    /// <summary>Reads parts, models, options with a value and flags in any order. Returns null for anything else.</summary>
    internal static Selection? Parse(string[] arguments, string[] parts, string[] options, string[] flags)
    {
        var words = new HashSet<string>();
        var values = new Dictionary<string, string>();
        for (var i = 0; i < arguments.Length; i++)
        {
            var argument = arguments[i];
            if (flags.Contains(argument))
            {
                values[argument] = "";
            }
            else if (options.Contains(argument) && i + 1 < arguments.Length)
            {
                values[argument] = arguments[++i];
            }
            else if (parts.Contains(argument) || Models.Names.Contains(argument))
            {
                words.Add(argument);
            }
            else
            {
                return null;
            }
        }

        string[] chosen = [.. parts.Intersect(words)];
        string[] models = [.. Models.Names.Intersect(words)];
        return new(chosen is [] ? parts : chosen, models is [] ? Models.Names : models, values);
    }

    internal bool Has(string flag) => Options.ContainsKey(flag);

    /// <summary>The number after an option. Text that is not a number gives NaN, which is in no range.</summary>
    internal double Number(string option, double absent) =>
        !Options.TryGetValue(option, out var text) ? absent
        : double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) ? number
        : double.NaN;
}
