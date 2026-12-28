// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace NutsMemory;

internal static class LimitSummary
{
    private const double MiB = 1024 * 1024;

    internal static void Write(string input, string output)
    {
        using var reader = File.OpenText(input);
        if (reader.ReadLine() != Limits.Header)
        {
            throw new InvalidDataException("Unexpected columns.");
        }

        var rows = new List<Row>();
        for (var seed = 1; seed <= 4; seed++)
        {
            foreach (var model in Limits.Models)
            {
                var width = Trial.Create(model).CoordinateCount;
                var schedule = Limits.Schedule(width, seed);
                string? expected = null;
                for (var i = 0; i < schedule.Length; i++)
                {
                    var fields = reader.ReadLine()?.Split(',') ?? throw new InvalidDataException("Incomplete run.");
                    var limit = schedule[i];
                    var slots = Limits.Capacity(width, limit, 10);
                    expected ??= fields[^1];
                    if (fields.Length != 31 || fields[0] != model || Number(1) != seed || Number(2) != i ||
                        Number(3) != limit || Number(5) != width || Number(6) != slots ||
                        fields[^1].Length != 64 || fields[^1] != expected)
                    {
                        throw new InvalidDataException($"Check schedule and digest for {model}, seed {seed}, {limit} KiB.");
                    }

                    double Number(int index) => double.Parse(fields[index], CultureInfo.InvariantCulture);
                    var used = Enumerable.Range(7, 4).Select(Number).ToArray();
                    var elapsed = Median([Number(11), Number(12), Number(13)]);
                    var row = new Row(model, width, limit, slots, used.Sum() * 48 * width / MiB, used.Max(),
                        Number(4) / MiB, Number(15) / MiB, Number(14), elapsed);
                    if (used.Any(n => !double.IsInteger(n) || n < 0 || n > slots) ||
                        !double.IsFinite(row.Cpu + row.Elapsed + row.Allocated + row.Peak) ||
                        row.Cpu <= 0 || row.Elapsed <= 0 || row.Allocated <= 0 || row.Peak <= 0)
                    {
                        throw new InvalidDataException("Invalid time, memory or slot count.");
                    }

                    rows.Add(row);
                }
            }
        }

        if (!reader.EndOfStream)
        {
            throw new InvalidDataException("Extra rows.");
        }

        using var log = new StreamWriter(File.Open(output, FileMode.CreateNew, FileAccess.Write));
        log.WriteLine("model,coordinates,limitKiB,capacity,maxUsed,bufferMiB4Chains,allocatedMiB,peakMiB,cpuMs,elapsedMs," +
            "cpuChangePctVs1MiB,elapsedChangePctVs1MiB,peakChangeMiBVs1MiB,lowerCpuSeedsVs1MiB,lowerElapsedSeedsVs1MiB");
        foreach (var group in rows.GroupBy(row => row.Model))
        {
            // The verified file order pairs the same seed at every cap.
            var baseline = group.Where(row => row.Limit == 1024).ToArray();
            foreach (var cap in group.GroupBy(row => row.Limit).OrderBy(g => g.Key))
            {
                var first = cap.First();
                var pairs = cap.Zip(baseline).ToArray();
                var cpu = pairs.Select(p => 100 * (p.First.Cpu / p.Second.Cpu - 1)).ToArray();
                var elapsed = pairs.Select(p => 100 * (p.First.Elapsed / p.Second.Elapsed - 1)).ToArray();
                var peak = Median(pairs.Select(p => p.First.Peak - p.Second.Peak));
                log.WriteLine($"{first.Model},{first.Width},{cap.Key},{first.Slots},{cap.Max(r => r.MaxUsed)}," +
                    $"{Median(cap.Select(r => r.Buffers)):F3},{Median(cap.Select(r => r.Allocated)):F2}," +
                    $"{Median(cap.Select(r => r.Peak)):F2},{Median(cap.Select(r => r.Cpu)):F2}," +
                    $"{Median(cap.Select(r => r.Elapsed)):F2},{Median(cpu):F2},{Median(elapsed):F2},{peak:F2}," +
                    $"{cpu.Count(x => x < 0)},{elapsed.Count(x => x < 0)}");
            }
        }
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
    }

    private sealed record Row(string Model, int Width, int Limit, int Slots, double Buffers, double MaxUsed,
        double Peak, double Allocated, double Cpu, double Elapsed);
}
