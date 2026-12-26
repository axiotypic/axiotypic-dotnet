// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace FilePerformance;

internal static class Results
{
    internal static void Summarize(string folder, string[] modes, string[] cases, bool freshOnly)
    {
        var samples = File.ReadLines(Path.Combine(folder, "samples.csv")).Skip(1)
            .Select(line => line.Split(','))
            .ToLookup(row => (row[0], row[1], row[2]), row => Parse(row[5]));
        var reference = modes.Contains("jit", StringComparer.Ordinal) ? "jit" : "run";
        var path = Path.Combine(folder, "summary.csv");
        using var output = File.CreateText(path);
        output.WriteLine("case,mode,fresh_ms,warm_ms,warm_mad_percent,reference,max_abs_delta,"
            + "step_size,warmup_divergences,retained_steps,retained_divergences,max_mean_delta,max_position_delta");

        foreach (var name in cases)
        {
            var baseline = Snapshot(folder, name, reference, freshOnly);
            foreach (var mode in modes)
            {
                var fresh = Median(samples[(name, mode, "fresh")]);
                var warm = samples[(name, mode, "warm")];
                double? time = freshOnly ? null : Median(warm);
                double? deviation = time is double t ? 100 * Median(warm.Select(x => Math.Abs(x - t))) / t : null;
                var values = Snapshot(folder, name, mode, freshOnly);
                if (values.Length != baseline.Length)
                {
                    throw new InvalidDataException($"Mismatched results for {name} in {mode}.");
                }

                var max = values.Zip(baseline, (x, y) => Math.Abs(x - y)).Max();
                var row = FormattableString.Invariant(
                    $"{name},{mode},{fresh:R},{time:R},{deviation:R},{reference},{max:R}");
                output.WriteLine(row + "," + Diagnostics(name, values, baseline));
            }
        }

        Console.WriteLine(path);
    }

    private static double Parse(string value)
    {
        var x = double.Parse(value, CultureInfo.InvariantCulture);
        return double.IsFinite(x) ? x : throw new InvalidDataException("Nonfinite result.");
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
    }

    private static double[] Snapshot(string folder, string name, string mode, bool freshOnly)
    {
        var first = File.ReadAllText(Path.Combine(folder, $"{name}-{mode}-first.csv"));
        if (!freshOnly && first != File.ReadAllText(Path.Combine(folder, $"{name}-{mode}-last.csv")))
        {
            throw new InvalidDataException($"Results changed after warm-up for {name} in {mode}.");
        }

        return Array.ConvertAll(first.Split(','), Parse);
    }

    private static string Diagnostics(string name, double[] values, double[] baseline)
    {
        var coordinates = name switch
        {
            "hierarchy" => 10,
            "nuts" => 6,
            "large" or "long" => 11,
            _ => 0,
        };
        if (coordinates == 0)
        {
            return ",,,,,";
        }

        // Workload.Sample writes two tuning fields, then three diagnostics and a position per draw.
        var stride = coordinates + 3;
        var draws = (values.Length - 2) / stride;
        var steps = 0;
        var divergences = 0;
        var sums = new double[coordinates];
        var maxPosition = 0.0;
        for (var d = 0; d < draws; d++)
        {
            var start = 2 + d * stride;
            steps += (int)values[start];
            if (values[start + 1] == 1)
            {
                divergences++;
            }

            for (var i = 0; i < coordinates; i++)
            {
                var index = start + 3 + i;
                var delta = values[index] - baseline[index];
                sums[i] += delta;
                maxPosition = Math.Max(maxPosition, Math.Abs(delta));
            }
        }

        var maxMean = sums.Max(x => Math.Abs(x) / draws);
        return FormattableString.Invariant(
            $"{values[0]:R},{values[1]},{steps},{divergences},{maxMean:R},{maxPosition:R}");
    }
}
