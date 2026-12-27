// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>The batches of the Workflow sample, and their held-out scores from ordinary arithmetic.</summary>
/// <remarks>
/// Nothing here calls the density code of the library. ReferenceValues/README.md gives the formulas and says how a Python
/// script calculates the same results in another way.
/// </remarks>
internal static class BatchComparisonReference
{
    public const int Trials = 10;

    public static readonly JsonElement Results = ReferenceFile.Load("batch_comparison.json");

    public static readonly int[] Successes = [1, 1, 2, 2, 2, 3, 3, 4, 5, 5, 5, 5, 6, 7, 7, 8, 8, 8, 9, 9];

    public static JsonElement Assignment(string name) => Results.GetProperty("assignments").GetProperty(name);

    /// <summary>Zero for process A and one for process B.</summary>
    public static int[] Processes(string name) =>
        [.. Enumerable.Range(0, Successes.Length).Select(i => name == "original" ? i / 10 : Math.Min(i, 19 - i) % 2)];

    /// <summary>A Beta(2, 2) prior plus the successes and failures of the batches that <paramref name="use"/> selects.</summary>
    public static (int A, int B) Shapes(Func<int, bool> use)
    {
        var rows = Enumerable.Range(0, Successes.Length).Where(use).ToArray();
        return (2 + rows.Sum(i => Successes[i]), 2 + rows.Sum(i => Trials - Successes[i]));
    }

    /// <summary>Leaves out one batch at a time. The rest of its pool gives a beta-binomial for its successes.</summary>
    public static double[] ConjugateScores(int[] pools) => [.. Successes.Select((successes, i) =>
    {
        var (a, b) = Shapes(j => j != i && pools[j] == pools[i]);
        return LogProbability(successes, a, b);
    })];

    /// <summary>Leaves out one batch at a time under the varying rate, with midpoints for both integrals.</summary>
    /// <remarks>
    /// The mean p has density 6p(1 - p). The concentration is exp(1 + z), and z has a standard normal density. Each score
    /// is the log of the integral with all batches minus the log of the integral without one.
    /// </remarks>
    public static double[] VaryingScores(int meanPoints, int logPoints, double limit)
    {
        var all = new double[meanPoints * logPoints];
        var single = new double[all.Length][];
        for (var i = 0; i < all.Length; i++)
        {
            var p = ((i / logPoints) + 0.5) / meanPoints;
            var z = (((i % logPoints) + 0.5) * 2 * limit / logPoints) - limit;
            var size = Math.Exp(1 + z);
            single[i] = [.. Enumerable.Range(0, Trials + 1).Select(k => LogProbability(k, p * size, (1 - p) * size))];
            // The constants of both densities and the width of a cell cancel in each score.
            all[i] = Math.Log(p * (1 - p)) - (z * z / 2) + Successes.Sum(k => single[i][k]);
        }

        var top = all.Max();
        var full = Math.Log(all.Sum(value => Math.Exp(value - top)));
        return [.. Successes.Select(k => full - Math.Log(all.Select((value, i) => Math.Exp(value - single[i][k] - top)).Sum()))];
    }

    public static (double Difference, double StandardError) Paired(double[] candidate, double[] reference)
    {
        var differences = candidate.Zip(reference, (x, y) => x - y).ToArray();
        var mean = differences.Average();
        var variance = differences.Sum(d => (d - mean) * (d - mean)) / (differences.Length - 1);
        return (differences.Sum(), Math.Sqrt(differences.Length * variance));
    }

    // Each rising factor a (a + 1) ... is a sum of logarithms, so this needs no gamma function.
    private static double LogProbability(int successes, double a, double b)
    {
        var result = 0.0;
        for (var i = 0; i < successes; i++)
        {
            result += Math.Log((Trials - i) / (i + 1.0)) + Math.Log(a + i);
        }

        for (var i = 0; i < Trials - successes; i++)
        {
            result += Math.Log(b + i);
        }

        for (var i = 0; i < Trials; i++)
        {
            result -= Math.Log(a + b + i);
        }

        return result;
    }
}
