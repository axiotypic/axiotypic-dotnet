#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var directory = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
var path = args.Length == 0 ? Path.Combine(directory, "results.jsonl") : args.Single();
var rows = File.ReadLines(path).Select(line => JsonSerializer.Deserialize<Row>(line)!).ToArray();
if (rows.Length != 80 || rows.Select(r => r.Fit.Model).Distinct().Count() != 5)
{
    throw new InvalidDataException("Expected 80 fits for five models.");
}

var table = new StringBuilder();
table.AppendLine("| Model | Warm-up | Method | Settled | Update | SD | Warm | Retained | Pass seeds | Warm calls | All calls |");
table.AppendLine("| --- | ---: | --- | ---: | ---: | ---: | ---: | ---: | --- | ---: | ---: |");
foreach (var group in rows.GroupBy(r => (r.Fit.Model, r.Fit.Settings.Warmup)))
{
    foreach (var method in new[] { "Dual", "Adam" })
    {
        var fits = group.Where(r => r.Optimizer == method).OrderBy(r => r.Fit.Settings.Seed).ToArray();
        if (!fits.Select(r => r.Fit.Settings.Seed).SequenceEqual([27001, 27002, 27003, 27004]))
        {
            throw new InvalidDataException($"Missing or duplicate seeds for {group.Key}, {method}.");
        }

        var passes = string.Join(", ", fits.Where(r => r.Fit.Passed).Select(r => r.Fit.Settings.Seed - 27000));
        var (model, warmup) = group.Key;
        table.Append(CultureInfo.InvariantCulture, $"| {model} | {warmup} | {method} | ");
        if (fits.Any(r => r.Fit.Results is null))
        {
            table.AppendLine(CultureInfo.InvariantCulture, $"— | — | — | — | — | {passes} | — | — |");
            continue;
        }

        var chains = fits.SelectMany(r => r.Tuning).ToArray();
        if (fits.Any(r => r.Tuning.Length != 4) || chains.Any(c => c.Segments[^1].Updates != warmup / 10))
        {
            throw new InvalidDataException("Incomplete chain or terminal buffer.");
        }

        var last = chains.Select(c => c.Segments[^1]).ToArray();
        var settled = last.Count(s => s.SettledAt.HasValue);
        var update = Median(last.Select(s => (double)(s.SettledAt ?? s.Updates + 1)));
        var logs = fits.Select(r => r.Tuning.Average(c => Math.Log(c.Segments[^1].Final))).ToArray();
        var mean = logs.Average();
        var sd = Math.Sqrt(logs.Sum(x => (x - mean) * (x - mean)) / (logs.Length - 1));
        var warm = chains.Average(c => c.WarmupAcceptance);
        var retained = chains.Average(c => c.RetainedAcceptance);
        var warmCalls = Median(fits.Select(r => (double)r.Fit.Results!.Work.WarmupCalls));
        var total = Median(fits.Select(r => (double)r.Fit.CountedCalls));
        table.Append(CultureInfo.InvariantCulture, $"{settled} | {update} | {sd:F3} | {warm:F3} | {retained:F3} | ");
        table.AppendLine(CultureInfo.InvariantCulture, $"{(passes.Length == 0 ? "—" : passes)} | {warmCalls} | {total} |");
    }
}

Console.Write(table.ToString());

static double Median(IEnumerable<double> values)
{
    var sorted = values.Order().ToArray();
    return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
}

internal sealed record Row(string Optimizer, Fit Fit, Chain[] Tuning);
internal sealed record Fit(string Model, Settings Settings, bool Passed, long CountedCalls, Assessment? Results);
internal sealed record Settings(int Seed, int Warmup);
internal sealed record Assessment(Work Work);
internal sealed record Work(long WarmupCalls);
internal sealed record Chain(double WarmupAcceptance, double RetainedAcceptance, Segment[] Segments);
internal sealed record Segment(int Updates, double Final, int? SettledAt);
