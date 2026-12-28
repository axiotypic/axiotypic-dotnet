// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace NutsMemory;

internal static class Limits
{
    internal const string Header = "model,seed,order,limitKiB,peakBytes,coordinates,capacity,used0,used1,used2,used3," +
        Comparison.Measurements;
    internal static readonly string[] Models = ["schools", "normal-128", "normal-256", "normal-512", "normal-1024",
        "normal-2048", "normal-4096", "normal-8192", "normal-21846"];

    internal static int Capacity(int coordinates, int limitKiB, int depth) =>
        Math.Min(3 * depth + 1, (int)(limitKiB * 1024L / (48L * coordinates)));

    internal static void Run(string assembly, string output)
    {
        using var log = new StreamWriter(File.Open(output, FileMode.CreateNew, FileAccess.Write)) { AutoFlush = true };
        log.WriteLine(Header);
        for (var seed = 1; seed <= 4; seed++)
        {
            foreach (var model in Models)
            {
                var limits = Schedule(Trial.Create(model).CoordinateCount, seed);
                string? expected = null;
                for (var order = 0; order < limits.Length; order++)
                {
                    var cap = limits[order];
                    var fields = Comparison.Measure(assembly, model, 4, seed, cap);
                    var digest = fields[(fields.AsSpan().LastIndexOf(',') + 1)..];
                    expected ??= digest;
                    if (digest != expected)
                    {
                        throw new InvalidOperationException($"Draws or diagnostics differ for {model}, seed {seed}.");
                    }

                    log.WriteLine($"{model},{seed},{order},{cap},{fields}");
                    Console.WriteLine($"{model} seed {seed}, {cap} KiB per chain");
                }
            }
        }
    }

    internal static int[] Schedule(int coordinates, int seed)
    {
        // Retain the 1 MiB reference even when it has the same capacity as another case.
        int[] grid = [0, 16, 64, 256, 512, 1024, 2048, 4096, 8192, 16384, 32768];
        var limits = grid.DistinctBy(cap => Capacity(coordinates, cap, 10)).Append(1024).Distinct().ToList();
        // Probe between ten and twenty-one slots for the normal models.
        if (coordinates is >= 128 and <= 8192)
        {
            limits.Add(3 * coordinates / 4);
        }

        // Two different permutations and their reverses balance early and late runs.
        limits.Sort();
        var order = new int[limits.Count];
        for (var i = 0; i < order.Length; i++)
        {
            var j = (i + (seed <= 2 ? 0 : order.Length / 2)) % order.Length;
            order[i] = j % 2 == 0 ? limits[j / 2] : limits[^(j / 2 + 1)];
        }

        if (seed % 2 == 0)
        {
            Array.Reverse(order);
        }

        return order;
    }
}
