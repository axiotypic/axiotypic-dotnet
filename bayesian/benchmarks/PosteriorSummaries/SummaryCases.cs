// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Benchmarks;

internal static class SummaryCases
{
    internal static DrawSet PosteriorDraws(int draws, bool vector)
    {
        var model = new Model();
        if (vector)
        {
            var dimension = new Dimension("index", 64);
            model.Parameter("x", new Normal(0, 1), dimension);
            model.Parameter("y", new Normal(0, 1), dimension);
        }
        else
        {
            model.Parameter("x", new Normal(0, 1));
        }

        return model.Sample(new NutsOptions(42)
        {
            Chains = 4,
            Warmup = 100,
            Draws = draws,
            MaxDepth = 3,
            MaxDegreeOfParallelism = 1,
        });
    }

    internal static DrawSet Weighted(int draws)
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        return model.SamplePrior(draws, 42).Reweight(draw => draw["x"] / 2);
    }

    // Keep the exact floating-point bits, including undefined diagnostics, in enumeration order.
    internal static byte[] Snapshot(SummaryTable table)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write(table.Options.Level);
        writer.Write((int)table.Options.Interval);
        foreach (var row in table)
        {
            writer.Write(row.Name);
            writer.Write(row.Mean);
            writer.Write(row.StandardDeviation);
            writer.Write(row.Lower);
            writer.Write(row.Upper);
            writer.Write(row.EffectiveSampleSize);
            writer.Write(row.RHat);
            writer.Write(row.RankNormalizedRHat);
            writer.Write(row.BulkEffectiveSampleSize);
            writer.Write(row.TailEffectiveSampleSize);
            writer.Write(row.MonteCarloStandardError);
        }

        return buffer.ToArray();
    }
}
