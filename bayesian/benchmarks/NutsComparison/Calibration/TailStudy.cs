// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.


using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.CalibrationFixture;

namespace Axiotypic.Statistics.Bayesian.Comparison;

// Independent reference for the group intercept scale. No model graph, derivatives, dynamics or adaptation.
internal static class TailStudy
{
    internal static void Compare(Problem problem, int index)
    {
        var reference = new double[4][];
        Parallel.For(0, reference.Length, i =>
            reference[i] = Slice(problem, new Philox(874, (uint)i), 5000, 40000));
        var ranks = ChainDiagnostics.EvaluateRanks(reference);
        var sorted = reference.SelectMany(chain => chain).Order().ToArray();
        var lower = sorted[sorted.Length / 20];
        var upper = sorted[19 * sorted.Length / 20];
        Console.WriteLine($"{problem.Family} {index} reference {lower:G6} {upper:G6} " +
            $"Rhat {ranks.RankNormalizedRHat:F5} tail ESS {ranks.TailEffectiveSampleSize:F0}");

        var offset = problem.Model.Parameters.Single(p => p.Name == "group.intercept.scale").Offset;
        foreach (var arm in Enum.GetValues<Study.Arm>())
        {
            var low = new double[32];
            var high = new double[32];
            for (var i = 0; i <= low.Length; i++)
            {
                // Hold the observations fixed. Report the original fit separately from the paired replication.
                var options = problem.Options with { Seed = problem.Options.Seed + ((ulong)i << 32) };
                var chain = Study.Sample(problem.Target, options, arm).Chains[0];
                var below = 0;
                var above = 0;
                for (var j = 0; j < options.Draws; j++)
                {
                    var scale = Math.Exp(chain.Position(j)[offset]);
                    below += scale < lower ? 1 : 0;
                    above += scale > upper ? 1 : 0;
                }

                if (i == 0)
                {
                    Console.WriteLine($"{arm} original {below} {above} step {chain.StepSize:G6} " +
                        $"acceptance {chain.Diagnostics.ToArray().Average(d => d.MeanAcceptance):F4}");
                }
                else
                {
                    low[i - 1] = (double)below / options.Draws;
                    high[i - 1] = (double)above / options.Draws;
                }
            }

            Console.WriteLine($"{arm} repeated {low.Average():F5} ({StandardError(low):F5}) " +
                $"{high.Average():F5} ({StandardError(high):F5})");
        }
    }

    private static double StandardError(double[] values)
    {
        var mean = values.Average();
        return Math.Sqrt(values.Sum(x => (x - mean) * (x - mean)) / (values.Length - 1) / values.Length);
    }

    // One-dimensional slice updates with unit-width stepping out, then shrinkage about the current point.
    private static double[] Slice(Problem problem, Philox rng, int burn, int draws)
    {
        var x = new double[problem.Model.CoordinateCount];
        var offset = problem.Family == Family.Gaussian ? 3 : 2;
        for (var j = 0; j < x.Length; j++)
        {
            x[j] = 2 * rng.NextDouble() - 1;
        }

        var samples = new double[draws];
        var density = LogDensity(problem, x);
        for (var i = -burn; i < draws; i++)
        {
            for (var j = 0; j < x.Length; j++)
            {
                var current = x[j];
                var level = density + Math.Log(1 - rng.NextDouble());
                var left = current - rng.NextDouble();
                var right = left + 1;
                while (At(left) > level)
                {
                    left--;
                }

                while (At(right) > level)
                {
                    right++;
                }

                while (true)
                {
                    density = At(left + (right - left) * rng.NextDouble());
                    if (density >= level)
                    {
                        break;
                    }

                    if (x[j] < current)
                    {
                        left = x[j];
                    }
                    else
                    {
                        right = x[j];
                    }
                }

                double At(double value)
                {
                    x[j] = value;
                    return LogDensity(problem, x);
                }
            }

            if (i >= 0)
            {
                samples[i] = Math.Exp(x[offset]);
            }
        }

        return samples;
    }

    // Unconstrained density up to a constant. Two standard normal coefficients, optional log residual SD,
    // two log group SDs, a correlation logit and two vectors of independent standard normal effects.
    internal static double LogDensity(Problem problem, ReadOnlySpan<double> x)
    {
        ReadOnlySpan<int> sizes = [1, 8, 4, 2];
        ReadOnlySpan<double> design = [-1, -1d / 3, 1d / 3, 1];
        var gaussian = problem.Family == Family.Gaussian;
        var k = gaussian ? 3 : 2;
        var residual = gaussian ? Math.Exp(x[2]) : 1;
        var a = Math.Exp(x[k]);
        var b = Math.Exp(x[k + 1]);
        var rho = Math.Tanh(x[k + 2] / 2);
        var complement = 1 - rho * rho;
        // LKJ(2) contributes one factor of 1 - rho², and the change of variables another.
        var value = -0.5 * (x[0] * x[0] + x[1] * x[1] + a * a + 4 * b * b)
            + x[k] + x[k + 1] + 2 * Math.Log(complement);
        if (gaussian)
        {
            value += x[2] - residual * residual / 8;
        }

        for (var group = 0; group < 4; group++)
        {
            var z = x[k + 3 + group];
            var w = x[k + 7 + group];
            value -= 0.5 * (z * z + w * w);
            var intercept = x[0] + a * z;
            var slope = x[1] + b * (rho * z + Math.Sqrt(complement) * w);
            for (var j = 0; j < 4; j++)
            {
                var y = problem.Observed[4 * group + j];
                var eta = intercept + design[j] * slope;
                value += problem.Family switch
                {
                    Family.Gaussian => -x[2] - 0.5 * Math.Pow((y - eta) / residual, 2),
                    Family.Poisson => y * eta - sizes[j] * Math.Exp(eta),
                    _ => y * eta - sizes[j] * (Math.Max(0, eta) + Math.Log(1 + Math.Exp(-Math.Abs(eta)))),
                };
            }
        }

        return value;
    }
}
