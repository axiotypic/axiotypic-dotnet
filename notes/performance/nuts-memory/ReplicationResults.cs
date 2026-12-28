// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace NutsMemory;

internal static class ReplicationResults
{
    private const double MiB = 1024 * 1024;
    private const string Diagnostics = "steps,warmDiv,div,depth,minBfmi,maxRhat,minBulk,minTail,digest";
    private const string Header = "model,seed,order,build,workers,peakBytes,ms1,ms2,ms3,cpuMs,allocatedBytes," +
        "gen0,gen1,gen2,rawBytes,projectionBytes,projectedRss," + Diagnostics;
    private static readonly int[] Sizes = [29, 128, 256, 512, 1024, 2048, 4096, 8192, 21846, 32768];
    private static readonly string[] Builds = ["main", "before", "oneMiB", "beforeOneMiB"];
    private static readonly int[] Order = [0, 1, 3, 2];
    private static readonly string[] Metrics = ["cpu", "elapsed", "alloc", "peak"];
    private static readonly (string Name, string Title, string Reference, string Candidate)[] Comparisons =
    [
        ("ownership16", "Ownership fix at 16 states", "before", "main"),
        ("policyAfter", "16 states vs 1 MiB after the fix", "oneMiB", "main"),
        ("ownership1MiB", "Ownership fix at 1 MiB", "beforeOneMiB", "oneMiB"),
        ("policyBefore", "16 states vs 1 MiB before the fix", "beforeOneMiB", "before"),
    ];

    internal static void Compare(string original, string measurements, string output) =>
        Analyze(original, measurements, Replication.Prepare(output), smoke: false);

    internal static void Analyze(string original, string measurements, string output, bool smoke)
    {
        var baseline = Read(original, smoke: false);
        var repeat = Read(measurements, smoke);
        var differences = 0;
        using (var diagnostics = Create(output, "diagnostics.csv"))
        {
            diagnostics.WriteLine("model,seed,host," + Diagnostics);
            foreach (var pair in repeat)
            {
                var prior = baseline.Single(p => p.Size == pair.Size && p.Seed == pair.Seed);
                if (prior.Diagnostics != pair.Diagnostics)
                {
                    differences++;
                    Console.WriteLine($"Check {pair.Model}, seed {pair.Seed} in diagnostics.csv.");
                }

                diagnostics.WriteLine($"{pair.Model},{pair.Seed},original,{prior.Diagnostics}");
                diagnostics.WriteLine($"{pair.Model},{pair.Seed},replication,{pair.Diagnostics}");
            }
        }

        if (differences != 0)
        {
            Console.Error.WriteLine($"Warning: results differ between hosts for {differences} of {repeat.Length} pairs. " +
                "Check floating-point differences and leapfrog step counts before comparing time.");
        }

        if (smoke)
        {
            Console.WriteLine($"Setup check complete. All four builds agreed on {repeat[0].Model}, seed {repeat[0].Seed}.");
            return;
        }

        using var summary = Create(output, "ownership-summary.csv");
        summary.WriteLine("comparison,reference,candidate,coordinates,metric,unit,pairs,referenceMedian," +
            "candidateMedian,medianPairedPct,minPairedPct,maxPairedPct,lowerCount,seed1Pct,seed2Pct,seed3Pct,seed4Pct");
        using var report = Create(output, "comparison.md");
        report.WriteLine("# NUTS replication\n");
        report.WriteLine("The four builds agreed within each run for all 40 model and seed pairs. " +
            $"Across machines, {repeat.Length - differences} of 40 pairs matched the original checksums and " +
            "diagnostics for the last timed fit. See [diagnostics](diagnostics.csv).\n");
        if (differences > 0)
        {
            report.WriteLine("**Review these differences before interpreting timings.** Floating-point differences " +
                "can change trajectories and the number of leapfrog steps.\n");
        }

        report.WriteLine("Each comparison holds the machine, model and seed fixed. The percentages show the " +
            "median change and the observed range. Negative values mean less time or memory. The final column " +
            "counts pairs where both CPU and elapsed time fell. Changes between hosts cannot isolate the effect " +
            "of CPU architecture. See [per-seed changes](ownership-summary.csv).\n");
        foreach (var (name, title, reference, candidate) in Comparisons)
        {
            report.WriteLine($"## {title}\n");
            var first = Changes(baseline);
            var second = Changes(repeat);
            if (name == "policyAfter")
            {
                var lower = second.Where(p => p.Size >= 2048 && p.Percent[0] < 0).ToArray();
                report.WriteLine($"At 2,048 coordinates and above, the 16-state build used less CPU time in " +
                    $"{lower.Length} of 20 replication pairs. It also finished sooner in " +
                    $"{lower.Count(p => p.Percent[1] < 0)} of those pairs.\n");
            }

            report.WriteLine("| Coordinates | Host | CPU % | Elapsed % | Allocated % | Peak % | Lower CPU | Lower elapsed | Both |");
            report.WriteLine("| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
            WriteRows("All", first, second);
            WriteRows("≥2,048", first.Where(p => p.Size >= 2048), second.Where(p => p.Size >= 2048));
            foreach (var size in Sizes)
            {
                WriteRows(size.ToString(CultureInfo.InvariantCulture), first.Where(p => p.Size == size),
                    second.Where(p => p.Size == size));
            }

            report.WriteLine();
            for (var i = 0; i < Metrics.Length; i++)
            {
                foreach (var size in Sizes)
                {
                    var group = repeat.Where(p => p.Size == size).ToArray();
                    var before = Median(group.Select(p => p.Values[reference][i]));
                    var after = Median(group.Select(p => p.Values[candidate][i]));
                    var changes = second.Where(p => p.Size == size).Select(p => p.Percent[i]).ToArray();
                    var unit = i < 2 ? "ms" : "MiB";
                    double[] fields = [before, after, Median(changes), changes.Min(), changes.Max(),
                        changes.Count(x => x < 0), .. changes];
                    summary.WriteLine($"{name},{reference},{candidate},{size},{Metrics[i]},{unit},4," +
                        string.Join(',', fields.Select(n => n.ToString("0.#####", CultureInfo.InvariantCulture))));
                }
            }

            Change[] Changes(Pair[] pairs) => pairs.Select(pair => new Change(pair.Size,
                pair.Values[candidate].Zip(pair.Values[reference], (a, b) => 100 * (a / b - 1)).ToArray())).ToArray();

            void WriteRows(string size, IEnumerable<Change> archived, IEnumerable<Change> replicated)
            {
                WriteRow(report, size, "Original", archived.ToArray());
                WriteRow(report, size, "Replication", replicated.ToArray());
            }
        }

        Console.WriteLine($"See {Path.Combine(output, "comparison.md")}");
    }

    private static void WriteRow(TextWriter report, string size, string host, Change[] group)
    {
        report.Write($"| {size} | {host} |");
        for (var i = 0; i < Metrics.Length; i++)
        {
            var values = group.Select(c => c.Percent[i]).ToArray();
            report.Write($" {Format(Median(values))} ({Format(values.Min())} to {Format(values.Max())}) |");
        }

        report.WriteLine($" {group.Count(c => c.Percent[0] < 0)}/{group.Length} |" +
            $" {group.Count(c => c.Percent[1] < 0)}/{group.Length} |" +
            $" {group.Count(c => c.Percent[0] < 0 && c.Percent[1] < 0)}/{group.Length} |");

        static string Format(double value) =>
            (Math.Abs(value) < 0.005 ? 0 : value).ToString("F2", CultureInfo.InvariantCulture);
    }

    private static StreamWriter Create(string output, string name) =>
        new(File.Open(Path.Combine(output, name), FileMode.CreateNew, FileAccess.Write));

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
    }

    private sealed record Change(int Size, double[] Percent);
    private sealed record Pair(string Model, int Size, int Seed, string Diagnostics,
        Dictionary<string, double[]> Values);

    // Trial writes a fixed, unquoted numeric schema. Match by model, seed and build, even after a CSV sort.
    private static Pair[] Read(string path, bool smoke)
    {
        using var reader = File.OpenText(path);
        if (reader.ReadLine() != Header)
        {
            throw new InvalidDataException($"Unexpected columns in {path}.");
        }

        var pairs = new Dictionary<(int Size, int Seed), Pair>();
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split(',');
            if (fields.Length != 26 || fields[4] != "4" || !int.TryParse(fields[1], CultureInfo.InvariantCulture, out var seed)
                || seed is < 1 or > 4 || !int.TryParse(fields[2], CultureInfo.InvariantCulture, out var order)
                || order is < 0 or > 3 || fields[3] != Builds[(Order[order] + seed - 1) % 4]
                || fields[25].Length != 64 || !fields[25].All(char.IsAsciiHexDigit))
            {
                throw new InvalidDataException($"Unexpected schedule, columns or digest in {path}.");
            }

            var size = Sizes.FirstOrDefault(n => fields[0] == (n == 29 ? "schools" : $"normal-{n}"));
            if (size == 0 || (smoke && (size != 29 || seed != 1)))
            {
                throw new InvalidDataException($"Unexpected model or seed in {path}.");
            }

            var numbers = new double[25];
            for (var j = 5; j < numbers.Length; j++)
            {
                if (!double.TryParse(fields[j], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[j]) ||
                    !double.IsFinite(numbers[j]) || numbers[j] < 0 || (j <= 10 && numbers[j] == 0))
                {
                    throw new InvalidDataException($"Invalid measurement in {path} for {fields[0]}, seed {seed}.");
                }
            }

            var diagnostics = string.Join(',', fields[17..]);
            if (!pairs.TryGetValue((size, seed), out var pair))
            {
                pair = new Pair(fields[0], size, seed, diagnostics, new(StringComparer.Ordinal));
                pairs.Add((size, seed), pair);
            }
            else if (pair.Diagnostics != diagnostics)
            {
                throw new InvalidDataException($"Builds disagree in {path} for {pair.Model}, seed {seed}.");
            }

            if (!pair.Values.TryAdd(fields[3],
                [numbers[9], Median(numbers[6..9]), numbers[10] / MiB, numbers[5] / MiB]))
            {
                throw new InvalidDataException($"Duplicate build in {path} for {pair.Model}, seed {seed}.");
            }
        }

        if (pairs.Count != (smoke ? 1 : 40) || pairs.Values.Any(pair => pair.Values.Count != 4))
        {
            throw new InvalidDataException($"Incomplete run in {path}.");
        }

        return pairs.Values.OrderBy(p => p.Size).ThenBy(p => p.Seed).ToArray();
    }
}
