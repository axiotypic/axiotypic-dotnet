// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Warnings;

internal static class Simulation
{
    private static readonly double[] s_cutoffs = new[] { 0.1, 0.3, 0.6, 0.85, 0.96, 0.99 }
        .Select(p => NormalDistribution.Standard.Quantile(p)).ToArray();

    internal static Fit Run(Trial t, BinaryWriter? export)
    {
        var random = new Philox((ulong)t.Seed);
        if (t.Group == "panel")
        {
            var common = Fields(t, random);
            var results = new Quantity[t.Width];
            for (var q = 0; q < results.Length; q++)
            {
                var (data, truth) = Panel(t, common, Fields(t, random));
                results[q] = Quantity.Measure($"q{q}", data, t.Chains, truth, export);
            }

            return new(t, results);
        }

        var (values, reference) = t.Group == "scalar" ? (Prefix(t, random), Truth.Gaussian) : Fault(t, random);
        return new(t, [Quantity.Measure("x", values, t.Chains, reference, export)]);
    }

    internal static double[] Prefix(Trial t, Philox random)
    {
        var full = Design.NormalPath(random, t.Chains, 4000, t.Rho);
        var prefix = new double[t.Chains * t.Draws];
        for (var chain = 0; chain < t.Chains; chain++)
        {
            full.AsSpan(chain * 4000, t.Draws).CopyTo(prefix.AsSpan(chain * t.Draws));
        }

        return prefix;
    }

    private static double[][] Fields(Trial t, Philox random) =>
        Enumerable.Range(0, t.Name == "student" ? 6 : 1)
            .Select(_ => Design.NormalPath(random, t.Chains, t.Draws, t.Rho)).ToArray();

    private static (double[], Truth) Panel(Trial t, double[][] common, double[][] fields)
    {
        var a = Math.Sqrt(t.Factor);
        var b = Math.Sqrt(1 - t.Factor);
        for (var k = 0; k < fields.Length; k++)
        {
            for (var i = 0; i < fields[k].Length; i++)
            {
                fields[k][i] = a * common[k][i] + b * fields[k][i];
            }
        }

        var x = fields[0];
        switch (t.Name)
        {
            case "normal":
                return (x, Truth.Gaussian);
            case "lognormal":
                return (Array.ConvertAll(x, Math.Exp), Truth.Lognormal);
            case "discrete":
                return (Array.ConvertAll(x, z => (double)s_cutoffs.Count(c => z > c)), Truth.Discrete);
            case "student":
                for (var i = 0; i < x.Length; i++)
                {
                    var sum = 0.0;
                    for (var k = 1; k <= 5; k++)
                    {
                        sum += fields[k][i] * fields[k][i];
                    }

                    x[i] /= Math.Sqrt(sum / 5);
                }

                return (x, Truth.Student);
            default:
                throw new InvalidDataException(t.Name);
        }
    }

    internal static (double[] Values, Truth Reference) Fault(Trial t, Philox random)
    {
        var small = t.Size == 1;
        var confirm = t.Size == Confirmation.FixedSize;
        var shift = confirm ? 0.5 : small ? 0.25 : 1;
        var drift = confirm ? 1 : small ? 0.5 : 2;
        var weight = small ? 0.1 : 0.5;
        var normal = NormalDistribution.Standard;
        var x = Design.NormalPath(random, t.Chains, t.Draws, 0);
        for (var i = 0; i < x.Length; i++)
        {
            // Consume component and tail uniforms even in unaltered chains.
            var affected = i < t.Affected * t.Draws;
            var j = i % t.Draws;
            if (t.Name == "mode")
            {
                x[i] += random.NextDouble() < weight && !affected ? 3 : -3;
            }
            else if (t.Name == "tail")
            {
                var u = Math.Max(double.Epsilon, random.NextDouble());
                x[i] = normal.Quantile(u * (affected ? small ? 0.975 : 0.9 : 1));
            }
            else if (affected)
            {
                var freeze = small ? t.Draws / 2 : 0;
                x[i] = t.Name switch
                {
                    "shift" => x[i] + shift,
                    "spread" => x[i] * (small ? 1.5 : 2),
                    "drift" => x[i] + drift * j / (t.Draws - 1),
                    "stuck" when confirm => 1,
                    "stuck" => j >= freeze ? x[i - j + Math.Max(0, freeze - 1)] : x[i],
                    _ => throw new InvalidDataException(t.Name)
                };
            }
        }

        return (x, t.Name == "mode" ? Truth.Mixture(weight) : Truth.Gaussian);
    }
}
