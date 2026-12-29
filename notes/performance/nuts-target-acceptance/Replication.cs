// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;

namespace NutsAcceptance;

internal static class Replication
{
    internal static void Growth(TextWriter writer)
    {
        writer.WriteLine(Experiment.Header);
        var model = Models.Create("growth");
        _ = Experiment.Fit(model, "growth", 20261227, 500, 0, out _);
        foreach (var (seed, budget, order) in Cases(Enumerable.Range(7, 12)))
        {
            writer.WriteLine(Experiment.Fit(model, "growth", seed, budget, order, out _));
        }
    }

    internal static void Datasets(TextWriter writer, bool smoke)
    {
        writer.WriteLine(Experiment.Header + Dataset.Columns);
        foreach (var name in Dataset.Names)
        {
            foreach (var id in Enumerable.Range(1, smoke ? 1 : Dataset.Count))
            {
                var dataset = Dataset.Create(name, id);
                if (id == 1)
                {
                    _ = Experiment.Fit(dataset.Model, name, 20261227, 500, 0, out _);
                }

                var seeds = Enumerable.Range(Dataset.FirstSeed(id), smoke ? 1 : Dataset.Seeds);
                foreach (var (seed, budget, order) in Cases(seeds))
                {
                    var row = Experiment.Fit(dataset.Model, name, seed, budget, order, out var values);
                    writer.WriteLine(row + Estimates(id, dataset.Reference, values));
                }

                Console.WriteLine($"Completed {name} dataset {id}.");
            }
        }
    }

    private static IEnumerable<(int Seed, int Budget, int Order)> Cases(IEnumerable<int> seeds)
    {
        foreach (var seed in seeds)
        {
            foreach (var budget in new[] { 500, 1000 })
            {
                for (var order = 0; order < 3; order++)
                {
                    yield return (seed, budget, order);
                }
            }
        }
    }

    private static string Estimates(int id, MarginalReference reference, double[][] values)
    {
        var squared = values.Select(c => c.Select(x => x * x).ToArray()).ToArray();
        var draws = values.SelectMany(c => c).ToArray();
        var lower = (double)draws.Count(x => x < reference.Lower) / draws.Length;
        var upper = (double)draws.Count(x => x > reference.Upper) / draws.Length;
        return $",{id},{reference.Mean},{reference.Second},{reference.Lower},{reference.Upper}," +
            $"{Error(values)},{Error(squared)},{lower},{upper}";
    }

    private static double Error(double[][] values)
    {
        double[] pooled = [.. values.SelectMany(c => c)];
        return Stats.StandardDeviation<double>(pooled) / Math.Sqrt(ChainDiagnostics.EffectiveSampleSize(values));
    }
}
