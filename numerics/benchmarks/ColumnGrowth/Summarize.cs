#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length != 1)
{
    throw new ArgumentException("Supply the directory with the measurements from Run.cs.");
}

const string Header = "run,mode,path,type,rows,batch,pair,version,ms,allocated,kept,pause_ms,cpu_ms";
string[] patterns = ["isolated-*.csv", "repeated-*.csv", "separate-*.csv"];
var files = patterns.SelectMany(pattern => Directory.EnumerateFiles(args[0], pattern)).Order(StringComparer.Ordinal);
var rows = files.SelectMany(Read).ToArray();
if (rows.Length == 0)
{
    throw new InvalidDataException("No measurements found.");
}

var summaries = rows.GroupBy(r => (r.Mode, r.Path, r.Type, r.Rows, r.Batch)).Select(group =>
{
    var (mode, path, type, count, batch) = group.Key;
    var pairs = group.GroupBy(r => (r.Run, r.Pair)).Select(g => (g.Key.Run,
        Current: g.Single(r => r.Version == "current"), Blocks: g.Single(r => r.Version == "blocks"))).ToArray();
    var byRun = pairs.GroupBy(p => p.Run).ToArray();
    if (byRun.Any(run => run.Count() != byRun[0].Count()))
    {
        throw new InvalidDataException($"Unequal number of pairs for {group.Key}.");
    }

    var changes = byRun.Select(run => Median(run.Select(p => Change(p.Current.Ms, p.Blocks.Ms)))).ToArray();
    var totals = byRun.Select(run => Change(run.Sum(p => p.Current.Ms), run.Sum(p => p.Blocks.Ms)));
    double percent = Median(pairs.Select(p => Change(p.Current.Ms, p.Blocks.Ms)));
    var cpu = byRun.Select(run => Change(run.Sum(p => p.Current.Cpu), run.Sum(p => p.Blocks.Cpu))).ToArray();
    return $"{mode},{path},{type},{count},{batch},{byRun.Length},{pairs.Length},"
        + $"{percent:F3},{changes.Min():F3},{changes.Max():F3},{Median(totals):F3},"
        + $"{Median(cpu):F3},{cpu.Min():F3},{cpu.Max():F3},"
        + $"{Stats(pairs.Select(p => p.Current))},{Stats(pairs.Select(p => p.Blocks))}";
}).ToArray();

File.WriteAllLines(Path.Combine(args[0], "measurements.csv"), rows.Select(r => r.Raw).Prepend(Header));
File.WriteAllLines(Path.Combine(args[0], "summary.csv"), summaries.Prepend(
    "mode,path,type,rows,batch,runs,pairs,paired_pct,min_run_pct,max_run_pct,run_total_pct,"
    + "cpu_total_pct,min_cpu_total_pct,max_cpu_total_pct,"
    + "current_ms,current_allocated,current_kept,current_pause_ms,current_cpu_ms,"
    + "blocks_ms,blocks_allocated,blocks_kept,blocks_pause_ms,blocks_cpu_ms"));

static IEnumerable<Reading> Read(string file)
{
    using var input = File.OpenText(file);
    if (input.ReadLine() != Header)
    {
        throw new InvalidDataException(file);
    }

    // Run.cs only writes fixed labels and invariant numbers. No field can contain a comma.
    while (input.ReadLine() is { } line)
    {
        var f = line.Split(',');
        if (f.Length != 13 || f[7] is not ("current" or "blocks"))
        {
            throw new InvalidDataException(line);
        }

        yield return new Reading(f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7],
            Number(f[8]), Number(f[9]), f[10].Length == 0 ? null : Number(f[10]), Number(f[11]), Number(f[12]), line);
    }

    static double Number(string value) => double.Parse(value, CultureInfo.InvariantCulture);
}

static double Change(double current, double blocks) => 100 * ((blocks / current) - 1);

static string Stats(IEnumerable<Reading> source)
{
    var values = source.ToArray();
    double? kept = values[0].Kept is null ? null : Median(values.Select(v => v.Kept!.Value));
    return $"{Median(values.Select(v => v.Ms)):F5},{Median(values.Select(v => v.Allocated))},{kept},"
        + $"{Median(values.Select(v => v.Pause)):F5},{Median(values.Select(v => v.Cpu)):F5}";
}

static double Median(IEnumerable<double> values)
{
    var sorted = values.Order().ToArray();
    return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
}

internal sealed record Reading(string Run, string Mode, string Path, string Type, string Rows, string Batch,
    string Pair, string Version, double Ms, double Allocated, double? Kept, double Pause, double Cpu, string Raw);
