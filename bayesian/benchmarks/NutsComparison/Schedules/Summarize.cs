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
if (rows.Length != 90 || rows.Select(row => row.Fit.Model).Distinct().Count() != 5)
{
    throw new InvalidDataException("Expected 90 fits for five models.");
}

var costs = new StringBuilder();
costs.AppendLine("| Model | Schedule | Failed seeds | Spread | Search | Warm | Total | Divergences | Depth hits |");
costs.AppendLine("| --- | --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |");
var rates = new StringBuilder();
rates.AppendLine("| Model | Schedule | Seeds | Bulk/1k | Tail/1k | Bulk/s | Tail/s |");
rates.AppendLine("| --- | --- | ---: | ---: | ---: | ---: | ---: |");
string[] schedules = ["Windowed", "Discounted", "Smooth"];
foreach (var model in rows.GroupBy(row => row.Fit.Model))
{
    var common = model.GroupBy(r => r.Fit.Settings.Seed).Where(g => g.All(r => r.Fit.Passed))
        .Select(g => g.Key).ToHashSet();
    foreach (var schedule in schedules)
    {
        var fits = model.Where(r => r.Schedule == schedule).OrderBy(r => r.Fit.Settings.Seed).ToArray();
        if (!fits.Select(r => r.Fit.Settings.Seed).SequenceEqual(Enumerable.Range(27101, 6)))
        {
            throw new InvalidDataException($"Missing or duplicate seed for {model.Key}, {schedule}.");
        }

        var failures = string.Join(", ", fits.Where(r => !r.Fit.Passed).Select(r => r.Fit.Settings.Seed - 27100));
        var completed = fits.Where(r => r.Fit.Results is not null).ToArray();
        var label = FormattableString.Invariant($"| {model.Key} | {schedule} | ");
        costs.Append(label).Append(failures.Length == 0 ? "—" : failures).Append(" | ");
        if (completed.Length == 0)
        {
            costs.AppendLine("— | — | — | — | — | — |");
        }
        else
        {
            var spread = Spread(completed.SelectMany(r => r.Metrics!).Select(m => m.InverseMass).ToArray());
            var search = Median(completed.Select(r => (double)r.Metrics!.Sum(m => m.SearchCalls)));
            var warm = Median(completed.Select(r => (double)r.Fit.Results!.Work.WarmupCalls));
            var total = Median(completed.Select(r => (double)r.Fit.CountedCalls));
            var results = completed.Select(r => r.Fit.Results!).ToArray();
            var div = $"{results.Sum(r => r.Work.WarmupDivergences)} / {results.Sum(r => r.Divergences)}";
            var depth = $"{results.Sum(r => r.Work.WarmupDepthHits)} / {results.Sum(r => r.DepthHits)}";
            costs.AppendLine(CultureInfo.InvariantCulture, $"{spread:F3} | {search} | {warm} | {total} | {div} | {depth} |");
        }

        rates.Append(label);
        if (common.Count == 0)
        {
            rates.AppendLine("0 | — | — | — | — |");
            continue;
        }

        var paired = fits.Where(r => common.Contains(r.Fit.Settings.Seed)).Select(r => r.Fit.Results!.Rates).ToArray();
        var bulk = Median(paired.Select(r => 1000 * r.BulkPerGradient));
        var tail = Median(paired.Select(r => 1000 * r.TailPerGradient));
        var bulkTime = Median(paired.Select(r => r.BulkPerSecond));
        var tailTime = Median(paired.Select(r => r.TailPerSecond));
        rates.AppendLine(CultureInfo.InvariantCulture, $"{common.Count} | {bulk:F2} | {tail:F2} | {bulkTime:F0} | {tailTime:F0} |");
    }
}

Console.WriteLine(costs.ToString());
Console.Write(rates.ToString());

static double Spread(double[][] metrics)
{
    var dimension = metrics[0].Length;
    if (dimension == 0 || metrics.Any(m => m.Length != dimension || m.Any(x => !double.IsFinite(x) || x <= 0)))
    {
        throw new InvalidDataException("Invalid frozen metric.");
    }

    var sum = 0.0;
    for (var j = 0; j < dimension; j++)
    {
        var values = metrics.Select(m => Math.Log(m[j])).ToArray();
        var mean = values.Average();
        sum += values.Sum(x => (x - mean) * (x - mean));
    }

    return Math.Sqrt(sum / (dimension * (metrics.Length - 1)));
}

static double Median(IEnumerable<double> values)
{
    var sorted = values.Order().ToArray();
    return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
}

internal sealed record Row(string Schedule, Fit Fit, Metric[]? Metrics);
internal sealed record Metric(double[] InverseMass, long SearchCalls);
internal sealed record Fit(string Model, Settings Settings, bool Passed, long CountedCalls, Assessment? Results);
internal sealed record Settings(int Seed);
internal sealed record Assessment(Work Work, int Divergences, int DepthHits, Efficiency Rates);
internal sealed record Work(long WarmupCalls, int WarmupDivergences, int WarmupDepthHits);
internal sealed record Efficiency(double BulkPerSecond, double TailPerSecond, double BulkPerGradient,
    double TailPerGradient);
