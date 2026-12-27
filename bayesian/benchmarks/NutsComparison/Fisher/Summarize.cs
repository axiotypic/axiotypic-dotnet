#!/usr/bin/env -S dotnet --
#:property IsPackable=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var directory = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
var path = args.Length == 0 ? Path.Combine(directory, "results.jsonl") : args.Single();
var rows = File.ReadLines(path).Select(Read).ToArray();
if (rows.Length != 160 || rows.Select(r => r.Model).Distinct().Count() != 5)
{
    throw new InvalidDataException("Expected five targets and 160 measured fits.");
}

int[] budgets = [250, 500, 1000, 2000];
var table = new StringBuilder();
table.AppendLine("| Model | Passes | Pairs | Bulk/call | Tail/call | Bulk/s | Tail/s | At threshold | Cost pairs | Calls | Time |");
table.AppendLine("| --- | --- | ---: | ---: | ---: | ---: | ---: | --- | ---: | ---: | ---: |");
foreach (var model in rows.GroupBy(r => r.Model))
{
    if (!model.Select(r => r.Seed).Distinct().Order().SequenceEqual([26901UL, 26902UL, 26903UL, 26904UL]))
    {
        throw new InvalidDataException($"Unexpected seeds for {model.Key}.");
    }

    var fixedBudget = new List<(Cost? Baseline, Cost? Fisher)>();
    var threshold = new List<(Cost? Baseline, Cost? Fisher)>();
    foreach (var seed in model.GroupBy(r => r.Seed))
    {
        Cost?[] Series(string estimator)
        {
            var fits = seed.Where(r => r.Estimator == estimator).OrderBy(r => r.Draws).ToArray();
            if (!fits.Select(r => r.Draws).SequenceEqual(budgets))
            {
                throw new InvalidDataException($"Missing or duplicate budget for {model.Key}, {seed.Key}, {estimator}.");
            }

            return fits.Select(r => r.Cost).ToArray();
        }

        var variance = Series("variance");
        var fisher = Series("fisher");
        fixedBudget.Add((variance[2], fisher[2]));
        threshold.Add((Sustained(variance), Sustained(fisher)));
    }

    var rates = Summarize(fixedBudget, c => c.BulkPerCall, c => c.TailPerCall, c => c.BulkPerSecond, c => c.TailPerSecond);
    var costs = Summarize(threshold, c => c.Calls, c => c.Milliseconds);
    table.AppendLine(CultureInfo.InvariantCulture, $"| {model.Key} | {rates} | {costs} |");
}

Console.Write(table.ToString());

// Scan from the largest budget until a failure breaks the run of passes.
static Cost? Sustained(Cost?[] fits) => fits.Reverse().TakeWhile(f => f is not null).LastOrDefault();

static string Summarize(List<(Cost? Baseline, Cost? Fisher)> cases, params Func<Cost, double>[] measures)
{
    var paired = cases.Where(p => p.Baseline is not null && p.Fisher is not null).ToArray();
    var passes = $"{cases.Count(p => p.Baseline is not null)} / {cases.Count(p => p.Fisher is not null)}";
    string Median(Func<Cost, double> measure)
    {
        if (paired.Length == 0)
        {
            return "—";
        }

        var values = paired.Select(p => measure(p.Fisher!) / measure(p.Baseline!)).Order().ToArray();
        var middle = (values[(values.Length - 1) / 2] + values[values.Length / 2]) / 2;
        return middle.ToString("F3", CultureInfo.InvariantCulture);
    }

    return $"{passes} | {paired.Length} | {string.Join(" | ", measures.Select(Median))}";
}

static Observation Read(string line)
{
    using var json = JsonDocument.Parse(line);
    var root = json.RootElement;
    var fit = root.GetProperty("Fit");
    var settings = fit.GetProperty("Settings");
    Cost? cost = null;
    if (fit.GetProperty("Passed").GetBoolean())
    {
        var result = fit.GetProperty("Results");
        var rates = result.GetProperty("Rates");
        cost = new Cost(fit.GetProperty("CountedCalls").GetInt64(), result.GetProperty("MedianMilliseconds").GetDouble(),
            rates.GetProperty("BulkPerGradient").GetDouble(), rates.GetProperty("TailPerGradient").GetDouble(),
            rates.GetProperty("BulkPerSecond").GetDouble(), rates.GetProperty("TailPerSecond").GetDouble());
    }

    return new Observation(fit.GetProperty("Model").GetString()!, settings.GetProperty("Seed").GetUInt64(),
        settings.GetProperty("Draws").GetInt32(), root.GetProperty("Estimator").GetString()!, cost);
}

internal sealed record Observation(string Model, ulong Seed, int Draws, string Estimator, Cost? Cost);

internal sealed record Cost(long Calls, double Milliseconds, double BulkPerCall, double TailPerCall,
    double BulkPerSecond, double TailPerSecond);
