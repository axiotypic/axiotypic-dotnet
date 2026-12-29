// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Modeling;
using NutsAcceptance;

namespace NutsMemory;

internal static class Trial
{
    internal static void Run(string name, int workers, ulong seed, int? limitKiB = null)
    {
        var model = Create(name);
        var options = new NutsOptions(seed) { MaxDegreeOfParallelism = workers };
        var slots = new int[2 * options.Chains];
        if (limitKiB is int limit)
        {
            AppContext.SetData("NutsMemory.Bytes", checked(limit * 1024));
            AppContext.SetData("NutsMemory.Slots", slots);
            Array.Fill(slots, -1);
        }

        // Keep the budget equal within each pair. Limit the cost of the large allocation stress tests.
        if (model.CoordinateCount >= 8192)
        {
            options = options with { Warmup = 32, Draws = 32 };
        }
        else if (model.CoordinateCount >= 1024)
        {
            options = options with { Warmup = 128, Draws = 128 };
        }
        using var process = Process.GetCurrentProcess();
        var calibration = Stopwatch.StartNew();
        var count = 0;
        do
        {
            _ = NutsSampler.Sample(model, options);
        }
        while (++count < (model.CoordinateCount >= 1024 ? 1 : 3) || calibration.ElapsedMilliseconds < 1200);

        Console.WriteLine('R');
        if (Console.ReadLine() != "sample")
        {
            throw new InvalidOperationException("Expected sample.");
        }

        var times = new double[3];
        var cpuStart = process.TotalProcessorTime;
        var before = GC.GetTotalAllocatedBytes(precise: true);
        int young = GC.CollectionCount(0), middle = GC.CollectionCount(1), full = GC.CollectionCount(2);
        NutsSample sample = null!;
        for (var i = 0; i < times.Length; i++)
        {
            var start = Stopwatch.GetTimestamp();
            sample = NutsSampler.Sample(model, options);
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        var allocated = (GC.GetTotalAllocatedBytes(precise: true) - before) / times.Length;
        young = GC.CollectionCount(0) - young;
        middle = GC.CollectionCount(1) - middle;
        full = GC.CollectionCount(2) - full;
        process.Refresh();
        var cpu = (process.TotalProcessorTime - cpuStart).TotalMilliseconds / times.Length;
        Console.WriteLine('D');
        if (Console.ReadLine() != "project")
        {
            throw new InvalidOperationException("Expected project.");
        }

        var raw = (long)options.Chains * options.Draws *
            (sizeof(double) * model.CoordinateCount + Unsafe.SizeOf<NutsDrawDiagnostics>());
        before = GC.GetTotalAllocatedBytes(precise: true);
        var posterior = sample.ToPosterior();
        var projection = GC.GetTotalAllocatedBytes(precise: true) - before;
        process.Refresh();
        var resident = process.WorkingSet64;
        var ranks = Ranks(sample);
        var steps = sample.Chains.Sum(c => c.Diagnostics.ToArray().Sum(d => (long)d.LeapfrogSteps));
        object[] fields =
        [
            .. times, cpu, allocated, young, middle, full, raw, projection, resident, steps,
            sample.Chains.Sum(c => c.WarmupDivergences), posterior.Divergences, posterior.MaximumDepthHits,
            Enumerable.Range(0, options.Chains).Min(posterior.Ebfmi), ranks.RankNormalizedRHat,
            ranks.BulkEffectiveSampleSize, ranks.TailEffectiveSampleSize, Digest(sample),
        ];
        if (limitKiB.HasValue)
        {
            var capacity = Limits.Capacity(model.CoordinateCount, limitKiB.Value, options.MaxDepth);
            if (options.Chains != 4 || Enumerable.Range(0, options.Chains).Any(i =>
                slots[2 * i] != capacity || slots[2 * i + 1] < 0 || slots[2 * i + 1] > capacity))
            {
                throw new InvalidOperationException("Unexpected slot counts. Apply limits.patch in a separate copy.");
            }

            Console.Write($"{model.CoordinateCount},{capacity},{slots[1]},{slots[3]},{slots[5]},{slots[7]},");
        }

        Console.WriteLine(string.Join(",", fields.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture))));
    }

    internal static CompiledModel Create(string name)
    {
        if (name is "groups" or "schools")
        {
            return Models.Create(name);
        }

        var model = new Model();
        if (name == "wide" || name.StartsWith("normal-", StringComparison.Ordinal))
        {
            var width = name == "wide" ? 256 : int.Parse(name.AsSpan("normal-".Length), CultureInfo.InvariantCulture);
            var means = model.Parameter("means", new Normal(0, 1), new Dimension("group", width));
            model.Observe("observed", new Normal(means, 1), new double[width]);
        }
        else if (name == "grid")
        {
            var a = model.Parameter("intercept", new Normal(0, 2));
            var b = model.Parameter("slope", new Normal(0, 2));
            var x = Expr.Constant([-2.0, -1, 0, 1, 2]);
            model.Observe("hits", new Binomial(Functions.Logistic(a + b * x)),
                Response.Binomial([3, 6, 7, 14, 19], 20));
            var grid = Expr.Constant(Grid.Points());
            model.Deterministic("rate", Functions.Logistic(a + b * grid));
        }
        else
        {
            throw new ArgumentException("Unknown model.", nameof(name));
        }

        return model.Compile();
    }

    private static RankDiagnostics Ranks(NutsSample sample)
    {
        var chains = sample.Chains.Select(_ => new double[sample.Options.Draws]).ToArray();
        double rhat = 0, bulk = double.PositiveInfinity, tail = double.PositiveInfinity;
        for (var j = 0; j < sample.CoordinateCount; j++)
        {
            foreach (var chain in sample.Chains)
            {
                var positions = chain.Positions;
                for (var i = 0; i < sample.Options.Draws; i++)
                {
                    chains[chain.Index][i] = positions[i, j];
                }
            }

            var rank = ChainDiagnostics.EvaluateRanks(chains);
            rhat = Math.Max(rhat, rank.RankNormalizedRHat);
            bulk = Math.Min(bulk, rank.BulkEffectiveSampleSize);
            tail = Math.Min(tail, rank.TailEffectiveSampleSize);
        }

        return new RankDiagnostics(rhat, bulk, tail);
    }

    // Serialize individual fields to exclude any struct padding from the comparison.
    private static string Digest(NutsSample sample)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        foreach (var chain in sample.Chains)
        {
            writer.Write(chain.StepSize);
            writer.Write(chain.MassUpdates);
            writer.Write(chain.WarmupDivergences);
            writer.Write(chain.WarmupMaximumDepthHits);
            writer.Write(chain.WarmupMeanAcceptance);
            foreach (var mass in chain.InverseMass)
            {
                writer.Write(mass);
            }

            var positions = chain.Positions;
            for (var i = 0; i < sample.Options.Draws; i++)
            {
                for (var j = 0; j < sample.CoordinateCount; j++)
                {
                    writer.Write(positions[i, j]);
                }

                var d = chain.Diagnostics[i];
                writer.Write(d.LogDensity);
                writer.Write(d.Energy);
                writer.Write((int)d.Termination);
                writer.Write(d.Depth);
                writer.Write(d.LeapfrogSteps);
                writer.Write(d.MeanAcceptance);
                writer.Write(d.MaximumEnergyIncrease);
            }
        }

        return Convert.ToHexString(SHA256.HashData(stream.GetBuffer().AsSpan(0, (int)stream.Length)));
    }
}
