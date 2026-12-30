// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

/// <summary>Retained draws with axes [chain, draw, coordinate], on the scale of each named parameter.</summary>
internal sealed record Draws(double[] Values, int Chains, int Length, int Coordinates);

/// <summary>The mean of one coordinate or of its square, with a Monte Carlo standard error.</summary>
internal readonly record struct Moment(double Mean, double Error);

/// <summary>Diagnostics of one fit. The effective sample sizes are the smallest over all coordinates.</summary>
internal sealed record Score(double Bulk, double Tail, double RHat, int WorstCoordinate, Moment[] Means, Moment[] Squares,
    double[] Deviations)
{
    // One implementation scores every engine, so a difference in the diagnostics cannot favor one.
    internal static Score Measure(Draws draws)
    {
        var ranks = new RankDiagnostics[draws.Coordinates];
        var means = new Moment[draws.Coordinates];
        var squares = new Moment[draws.Coordinates];
        var deviations = new double[draws.Coordinates];
        Parallel.For(0, draws.Coordinates, j =>
        {
            var values = new double[draws.Chains * draws.Length];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = draws.Values[(i * draws.Coordinates) + j];
            }

            ranks[j] = ChainDiagnostics.EvaluateRanks(Shape(values));
            means[j] = Summarize(values);
            deviations[j] = Stats.StandardDeviation<double>(values);
            squares[j] = Summarize(Array.ConvertAll(values, v => v * v));
        });

        var worst = Enumerable.Range(0, ranks.Length).MinBy(j => ranks[j].BulkEffectiveSampleSize);
        return new(ranks[worst].BulkEffectiveSampleSize, ranks.Min(r => r.TailEffectiveSampleSize),
            ranks.Max(r => r.RankNormalizedRHat), worst, means, squares, deviations);

        ReadOnlyTensorSpan<double> Shape(double[] values) => new(values, [draws.Chains, draws.Length]);

        Moment Summarize(double[] values) => new(Stats.Mean<double>(values),
            Stats.StandardDeviation<double>(values) / Math.Sqrt(ChainDiagnostics.EffectiveSampleSize(Shape(values))));
    }

    /// <summary>The bulk effective sample size, which is not a number when a chain never moved.</summary>
    /// <param name="fit">What to call the fit in the error.</param>
    /// <exception cref="InvalidDataException">The draws have no effective sample size.</exception>
    internal double UsableBulk(string fit) => double.IsFinite(Bulk) && Bulk > 0 ? Bulk
        : throw new InvalidDataException($"no effective sample size for {fit}");

    // Every fit of an engine has the same length, so the mean over fits is the mean of the pooled draws.
    internal static Moment[] Pool(IReadOnlyList<Moment[]> fits) =>
        [.. Enumerable.Range(0, fits[0].Length).Select(j => new Moment(fits.Average(f => f[j].Mean),
            Math.Sqrt(fits.Sum(f => f[j].Error * f[j].Error)) / fits.Count))];

    internal static double LargestDifference(Moment[] left, Moment[] right) =>
        left.Zip(right, (a, b) => Math.Abs(a.Mean - b.Mean) / Math.Sqrt((a.Error * a.Error) + (b.Error * b.Error))).Max();
}
