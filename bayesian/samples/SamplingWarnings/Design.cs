// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Distributions;

namespace Axiotypic.Bayesian.Warnings;

internal readonly record struct Cell(int Chains, int Draws, int Width);

internal sealed record Trial(string Group, string Name, int Seed, int Chains, int Draws, int Width = 1,
    double Rho = 0, double Factor = 0, int Size = 0, int Affected = 0, int Warmup = -1)
{
    internal Cell Cell => new(Chains, Draws, Width);
    internal bool Nuts => Warmup >= 0;
}

internal static class Design
{
    internal static readonly int[] Chains = [2, 4, 8, 16];
    internal static readonly int[] Lengths = [250, 500, 1000, 2000, 4000];
    internal static readonly double[] Correlations = [0, 0.5, 0.6, 0.7, 0.8, 9.0 / 11];
    internal static readonly string[] Faults = ["shift", "stuck", "spread", "drift", "mode", "tail"];
    internal static readonly string[] Models = ["independent", "rotated", "centered", "noncentered"];
    internal const int SafetySeeds = 1536;

    internal static int Width(string model) => model switch
    {
        "independent" => 2,
        "rotated" => 4,
        "centered" or "noncentered" => 10,
        _ => throw new ArgumentException("Unknown NUTS model.", nameof(model))
    };

    // The assignment stream never supplies observations or sampler randomness.
    internal static IEnumerable<Trial> Plan(bool development)
    {
        var seed = development ? 71000000 : 73000000;
        var allocation = new Philox((ulong)seed);
        int Choose(int count) => (int)(allocation.NextDouble() * count);
        foreach (var chains in Chains)
        {
            foreach (var rho in Correlations)
            {
                for (var i = 0; i < (development ? 1 : 48); i++)
                {
                    seed++;
                    foreach (var draws in Lengths)
                    {
                        yield return new("scalar", "normal", seed, chains, draws, Rho: rho);
                    }
                }
            }
        }

        foreach (var factor in new[] { 0, 0.5, 0.9 })
        {
            for (var i = 0; i < (development ? 1 : 12); i++)
            {
                seed++;
                foreach (var shape in new[] { "normal", "lognormal", "student", "discrete" })
                {
                    foreach (var width in new[] { 1, 100, 1000 })
                    {
                        yield return new("panel", shape, seed, 4, 1000, width, 0.6, factor);
                    }
                }
            }
        }

        foreach (var fault in Faults)
        {
            for (var i = 0; i < (development ? 2 : SafetySeeds); i++)
            {
                var altered = new Trial("safety", fault, ++seed, 4, 1000,
                    Size: 1 + Choose(2), Affected: Choose(2) == 0 ? 1 : 4);
                yield return altered with { Group = "control", Affected = 0 };
                yield return altered;
            }

            // Supplementary matched cells do not contribute to the primary binomial denominators.
            foreach (var chains in Chains)
            {
                for (var size = 1; size <= 2; size++)
                {
                    seed++;
                    foreach (var draws in Lengths)
                    {
                        foreach (var affected in new[] { 0, 1, chains })
                        {
                            yield return new("supplement", fault, seed, chains, draws, Size: size, Affected: affected);
                        }
                    }
                }
            }
        }

        foreach (var model in Models)
        {
            for (var i = 0; i < (development ? 1 : 64); i++)
            {
                seed++;
                foreach (var draws in new[] { 1000, 2000, 4000 })
                {
                    yield return new("benefit", model, seed, 4, draws, Width(model), Warmup: 500);
                }
            }

            foreach (var chains in Chains)
            {
                seed++;
                foreach (var warmup in new[] { 0, 50, 500 })
                {
                    yield return new("nuts", model, seed, chains, 1000, Width(model), Warmup: warmup);
                }
            }
        }

        for (var i = 0; i < (development ? 2 : SafetySeeds); i++)
        {
            var model = Models[Choose(Models.Length)];
            var trial = new Trial("short", model, ++seed, 4, 1000, Width(model), Warmup: Choose(2) * 50);
            yield return trial with { Group = "matched", Warmup = 500 };
            yield return trial;
        }
    }

    internal static double FiniteEss(int chains, int draws, double rho)
    {
        var denominator = 1.0;
        var power = rho;
        for (var k = 1; k < draws; k++)
        {
            denominator += 2 * (1 - (double)k / draws) * power;
            power *= rho;
        }

        return chains * draws / denominator;
    }

    internal static double[] NormalPath(Philox random, int chains, int length, double rho)
    {
        var values = new double[chains * length];
        NormalDistribution.Standard.Sample(values.AsSpan(), random);
        var innovation = Math.Sqrt(1 - rho * rho);
        for (var start = 0; start < values.Length; start += length)
        {
            for (var i = start + 1; i < start + length; i++)
            {
                values[i] = rho * values[i - 1] + innovation * values[i];
            }
        }

        return values;
    }

    internal static double Quantile(double[] sorted, double p)
    {
        var h = p * (sorted.Length - 1);
        var j = (int)h;
        return sorted[j] + (h - j) * (sorted[Math.Min(j + 1, sorted.Length - 1)] - sorted[j]);
    }

    // Equal numbers at each of the six serial correlations, independent quantities, no evaluation draws.
    internal static void Calibrate(TextWriter output)
    {
        output.WriteLine("chains,draws,width,firstSeed,attempts,finite,limit");
        var seed = 72000000;
        foreach (var cell in Plan(true).Select(t => t.Cell).Distinct())
        {
            var attempts = cell.Width >= 100 ? 24 : 60;
            var first = seed + 1;
            var maxima = new List<double>();
            for (var i = 0; i < attempts; i++)
            {
                var random = new Philox((ulong)++seed);
                var maximum = 0.0;
                for (var q = 0; q < cell.Width; q++)
                {
                    var values = NormalPath(random, cell.Chains, cell.Draws, Correlations[i % Correlations.Length]);
                    var rhat = ChainDiagnostics.RankNormalizedRHat(new ReadOnlyTensorSpan<double>(values, [cell.Chains, cell.Draws]));
                    maximum = Math.Max(maximum, rhat);
                }

                if (double.IsFinite(maximum))
                {
                    maxima.Add(maximum);
                }
            }

            var limit = maxima.Count == 0 ? double.NaN : Math.Max(1.01, Quantile(maxima.Order().ToArray(), 0.95));
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{cell.Chains},{cell.Draws},{cell.Width},{first},{attempts},{maxima.Count},{limit}"));
        }
    }
}
