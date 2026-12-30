// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Association of individual outcomes with their fitted probabilities, counting each trial once.</summary>
/// <remarks>
/// A pair compares a success with a failure. It is concordant if the success has the greater probability,
/// discordant if the failure does. Equal probabilities tie, even within a grouped row. Measures with a zero
/// denominator are NaN. See chapter 4 of
/// <see href="https://doi.org/10.1007/978-3-031-69038-9">Christensen (2025)</see>.
/// </remarks>
public sealed class BinaryAssociation
{
    internal BinaryAssociation(BinomialResponse response, ReadOnlySpan<double> probabilities)
    {
        // Group equal scores before counting pairs. Neither time nor storage depends on the number of trials.
        var order = Enumerable.Range(0, response.Count).ToArray();
        var sorted = probabilities.ToArray();
        Array.Sort(sorted, order);
        // Correlation is unchanged by shifting and scaling. Work on [0, 1] so even tiny probabilities
        // have representable squared differences. Keep the original values for counting ties.
        var range = sorted[^1] - sorted[0];
        long positives = 0, negatives = 0;
        var mean = 0.0;
        var variance = 0.0;
        var covariance = 0.0;
        var rankVariance = 0.0;
        for (var i = 0; i < order.Length;)
        {
            var p = sorted[i];
            long hits = 0, trials = 0;
            do
            {
                var row = order[i++];
                hits += response.Successes[row];
                trials += response.Trials[row];
            }
            while (i < order.Length && sorted[i] == p);

            var misses = trials - hits;
            Concordant += (Int128)hits * negatives;
            Discordant += (Int128)misses * positives;
            Tied += (Int128)hits * misses;

            // Combine the centered sums of this block and the preceding blocks. Their mean ranks
            // differ by half the combined count, irrespective of ties within the preceding blocks.
            var before = positives + negatives;
            var total = before + trials;
            var weight = (double)before * trials / total;
            var scaled = range == 0 ? 0 : (p - sorted[0]) / range;
            var delta = scaled - mean;
            variance += weight * delta * delta;
            covariance += delta * (double)((Int128)hits * negatives - (Int128)misses * positives) / total;
            rankVariance += weight * total * total / 4;
            mean += delta * trials / total;
            positives += hits;
            negatives += misses;
        }

        var n = positives + negatives;
        var outcomeVariance = (double)positives * negatives / n;
        Pearson = covariance / Math.Sqrt(outcomeVariance * variance);
        // Centered cross product of outcome and midrank is half the excess of concordant pairs.
        Spearman = (double)(Concordant - Discordant) / (2 * Math.Sqrt(outcomeVariance * rankVariance));
        KendallTauA = (double)(Concordant - Discordant) / ((double)n * (n - 1) / 2);
    }

    /// <summary>Gets the number of concordant pairs.</summary>
    public Int128 Concordant { get; }

    /// <summary>Gets the number of discordant pairs.</summary>
    public Int128 Discordant { get; }

    /// <summary>Gets the number of tied success and failure pairs.</summary>
    public Int128 Tied { get; }

    /// <summary>Gets the area under the ROC curve, counting a tie as half a concordance.</summary>
    public double Auc => (double)(2 * Concordant + Tied) / (2 * (double)(Concordant + Discordant + Tied));

    /// <summary>Gets the difference between concordant and discordant fractions, equal to twice the area minus one.</summary>
    public double SomersD => (double)(Concordant - Discordant) / (double)(Concordant + Discordant + Tied);

    /// <summary>Gets the same difference after excluding ties.</summary>
    public double Gamma => (double)(Concordant - Discordant) / (double)(Concordant + Discordant);

    /// <summary>Gets the difference with all unordered pairs of trials in the denominator.</summary>
    public double KendallTauA { get; }

    /// <summary>Gets the product-moment correlation of fitted probability and outcome.</summary>
    public double Pearson { get; }

    /// <summary>Gets the correlation of midranks of fitted probability and outcome.</summary>
    public double Spearman { get; }
}
