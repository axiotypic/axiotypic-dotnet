// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace LogDensityStudy;

/// <summary>Asks whether the warning marks the wrong fits of <c>heavy-tail</c>, the hard case where it most often stands alone.</summary>
/// <remarks>We added this after the run that counts. It does not enter the rule.</remarks>
internal static class HeavyTail
{
    private const double Slope = 0.05;

    internal static void Write(int first, int count, TextWriter output)
    {
        var jobs = Fits.Plan(first, count).Where(job => job.Case is { Group: Group.Hard, Case: "heavy-tail" }).ToArray();
        var fits = new (bool Passed, bool Warned, double ShareWrong)[jobs.Length];
        Parallel.For(0, jobs.Length, i => fits[i] = Measure(jobs[i].Case, jobs[i].Dataset));
        var passed = fits.Where(f => f.Passed).ToArray();
        output.WriteLine($"{passed.Length} of {fits.Length} fits pass every present check.\n");
        output.WriteLine("| Log density | Fits | Have a wrong value | Share of values that are wrong |\n| --- | ---: | ---: | ---: |");
        foreach (var warned in (bool[])[true, false])
        {
            var group = passed.Where(f => f.Warned == warned).ToArray();
            output.WriteLine($"| {(warned ? "Warns" : "Does not warn")} | {group.Length} | {group.Count(f => f.ShareWrong > 0)} | "
                + FormattableString.Invariant($"{100 * group.Average(f => f.ShareWrong):F0}% |"));
        }
    }

    private static (bool Passed, bool Warned, double ShareWrong) Measure(StudyCase c, int dataset)
    {
        var fit = Fits.Sample(c, dataset);
        if (!fit.CheckSampling().Passed)
        {
            return default;
        }

        // The data that the model draws for itself. See Tails in Faults.cs.
        var r = new Philox((ulong)(7_000_000 + dataset));
        var exact = Exact([.. Enumerable.Range(0, 5).Select(_ => NormalDistribution.Standard.Sample(r))]);
        var wrong = fit.Quantities.Zip(exact, (q, e) => Fits.IsWrong(Array.ConvertAll(q.Draws().ToArray(), v => v - e.Mean), e.Around) ? 1.0 : 0);
        return (true, Fits.Warnings(Fits.LogDensity(fit), fit.Chains).Length > 0, wrong.Average());
    }

    /// <summary>The mean of <c>a</c> and then of each <c>g</c>, and the distribution around it, by adding up over a grid.</summary>
    internal static (double Mean, Marginal Around)[] Exact(double[] y)
    {
        double[] a = [.. Enumerable.Range(0, 601).Select(i => -6 + (0.02 * i))];
        // Even steps of u with g = sinh(u) reach g = 330 and stay fine near zero. The weight is the Cauchy prior times the width of a step.
        double[] u = [.. Enumerable.Range(0, 2401).Select(i => -6.5 + (13 * i / 2400.0))];
        var g = Array.ConvertAll(u, Math.Sinh);
        var prior = Array.ConvertAll(u, v => Math.Cosh(v) / (1 + (Math.Sinh(v) * Math.Sinh(v))));
        double Density(double observed, double center, double effect) => Math.Exp(-0.5 * Math.Pow(observed - center - (Slope * effect), 2));

        // Given a, the rows are independent. So the probability of a is its prior times one sum over g for each row.
        var rows = Array.ConvertAll(y, observed => Array.ConvertAll(a, center => g.Zip(prior, (effect, p) => p * Density(observed, center, effect)).Sum()));
        double[] weight = [.. a.Select((center, i) => Math.Exp(-0.5 * center * center) * rows.Aggregate(1.0, (product, row) => product * row[i]))];
        return [Summary(a, weight), .. y.Select((observed, j) => Summary(g,
            [.. g.Select((effect, n) => prior[n] * a.Select((center, i) => weight[i] / rows[j][i] * Density(observed, center, effect)).Sum())]))];
    }

    private static (double Mean, Marginal Around) Summary(double[] points, double[] weights)
    {
        var total = weights.Sum();
        var mean = points.Zip(weights, (v, w) => v * w).Sum() / total;
        var sd = Math.Sqrt(points.Zip(weights, (v, w) => (v - mean) * (v - mean) * w).Sum() / total);
        var above = new double[points.Length];
        for (var i = points.Length - 2; i >= 0; i--)
        {
            above[i] = above[i + 1] + ((weights[i] + weights[i + 1]) / (2 * total));
        }

        return (mean, new(sd, v =>
        {
            var next = Array.FindIndex(points, p => p > v + mean);
            return next <= 0 ? (next < 0 ? 0 : 1)
                : double.Lerp(above[next - 1], above[next], (v + mean - points[next - 1]) / (points[next] - points[next - 1]));
        }));
    }
}
