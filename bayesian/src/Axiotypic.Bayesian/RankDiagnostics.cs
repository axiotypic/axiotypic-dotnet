// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Split-chain diagnostics for location, scale and the two tails of a scalar quantity.</summary>
public readonly record struct RankDiagnostics(
    double RankNormalizedRHat, double BulkEffectiveSampleSize, double TailEffectiveSampleSize)
{
    internal static RankDiagnostics Undefined => new(double.NaN, double.NaN, double.NaN);
}

// Vehtari et al. (2021), Rank-normalization, folding, and localization:
// An improved R-hat for assessing convergence of MCMC. doi:10.1214/20-BA1221.
public static partial class ChainDiagnostics
{
    /// <summary>Computes rank-normalized split R-hat and bulk and tail ESS for [chain, draw] values.</summary>
    /// <remarks>Uses average ranks for ties. Odd chains lose the middle draw after computing the
    /// pooled median and quantiles. R-hat needs four draws per chain and ESS needs six.
    /// Non-finite draws or constant retained draws give undefined diagnostics. If folding
    /// produces a constant, the rank-normalized R-hat uses the unfolded scores alone.</remarks>
    public static RankDiagnostics EvaluateRanks(ReadOnlyTensorSpan<double> chains) =>
        RankEstimates(chains, rHat: true, bulk: true, tail: true);

    /// <summary>Computes all three rank diagnostics for equal-length chains.</summary>
    public static RankDiagnostics EvaluateRanks(IReadOnlyList<double[]> chains) => EvaluateRanks(Pack(chains));

    /// <summary>Returns the larger available split R-hat of the normal scores and folded normal scores.</summary>
    /// <remarks>Chains stuck at different constants give positive infinity. An undefined R-hat
    /// does not establish convergence.</remarks>
    public static double RankNormalizedRHat(ReadOnlyTensorSpan<double> chains) =>
        RankEstimates(chains, rHat: true, bulk: false, tail: false).RankNormalizedRHat;

    /// <summary>Returns rank-normalized split R-hat for equal-length chains.</summary>
    public static double RankNormalizedRHat(IReadOnlyList<double[]> chains) => RankNormalizedRHat(Pack(chains));

    /// <summary>Estimates ESS from the pooled normal scores of split chains.</summary>
    public static double BulkEffectiveSampleSize(ReadOnlyTensorSpan<double> chains) =>
        RankEstimates(chains, rHat: false, bulk: true, tail: false).BulkEffectiveSampleSize;

    /// <summary>Estimates bulk ESS for equal-length chains.</summary>
    public static double BulkEffectiveSampleSize(IReadOnlyList<double[]> chains) => BulkEffectiveSampleSize(Pack(chains));

    /// <summary>Returns the smaller ESS of the lower 5% and upper 5% indicators, including ties.</summary>
    public static double TailEffectiveSampleSize(ReadOnlyTensorSpan<double> chains) =>
        RankEstimates(chains, rHat: false, bulk: false, tail: true).TailEffectiveSampleSize;

    /// <summary>Estimates tail ESS for equal-length chains.</summary>
    public static double TailEffectiveSampleSize(IReadOnlyList<double[]> chains) => TailEffectiveSampleSize(Pack(chains));

    private static RankDiagnostics RankEstimates(ReadOnlyTensorSpan<double> chains, bool rHat, bool bulk, bool tail)
    {
        var (count, draws) = Shape(chains);
        if (draws < 4)
        {
            return RankDiagnostics.Undefined;
        }

        var sorted = new double[checked(count * draws)];
        var indices = new int[sorted.Length];
        for (var i = 0; i < sorted.Length; i++)
        {
            var value = chains[i / draws, i % draws];
            if (!double.IsFinite(value))
            {
                return RankDiagnostics.Undefined;
            }

            sorted[i] = value;
            indices[i] = i;
        }

        Array.Sort(sorted, indices);
        var transformed = new double[sorted.Length];
        var matrix = new ReadOnlyTensorSpan<double>(transformed, [count, draws]);
        var tailSize = double.NaN;
        if (tail && draws >= 6)
        {
            // For inclusive comparisons to linearly interpolated quantiles, the
            // two outer order statistics suffice, even with repeated values.
            var offset = (sorted.Length - 1) / 20;
            var lower = sorted[offset];
            var upper = sorted[sorted.Length - 1 - offset];
            for (var i = 0; i < sorted.Length; i++)
            {
                transformed[indices[i]] = sorted[i] <= lower ? 1 : 0;
            }

            var left = Calculate(matrix, true, rankEstimate: true).EffectiveSampleSize;
            for (var i = 0; i < sorted.Length; i++)
            {
                transformed[indices[i]] = sorted[i] >= upper ? 1 : 0;
            }

            tailSize = Math.Min(left, Calculate(matrix, true, rankEstimate: true).EffectiveSampleSize);
        }

        if (!rHat && !bulk)
        {
            return RankDiagnostics.Undefined with { TailEffectiveSampleSize = tailSize };
        }

        var lowerMedian = sorted[(sorted.Length - 1) / 2];
        var upperMedian = sorted[sorted.Length / 2];
        // Rank only retained draws, preserving their original locations for Calculate.
        var length = sorted.Length;
        if (draws % 2 != 0)
        {
            length = 0;
            for (var i = 0; i < sorted.Length; i++)
            {
                if (indices[i] % draws != draws / 2)
                {
                    sorted[length] = sorted[i];
                    indices[length++] = indices[i];
                }
            }
        }

        NormalScores(sorted.AsSpan(0, length), indices, transformed);
        var scores = Calculate(matrix, bulk, rankEstimate: true);
        var maximum = double.NaN;
        if (rHat)
        {
            // No draw lies between the two central order statistics. The distance
            // to the nearer endpoint differs from the absolute deviation by the
            // same half-gap for every draw. This preserves ranks and ties even
            // when the midpoint rounds to one of the endpoints.
            var overflow = !double.IsFinite(lowerMedian - sorted[0]) || !double.IsFinite(sorted[length - 1] - upperMedian);
            for (var i = 0; i < length; i++)
            {
                var value = sorted[i];
                var endpoint = value <= lowerMedian ? lowerMedian : upperMedian;
                sorted[i] = Math.Abs(overflow ? value / 2 - endpoint / 2 : value - endpoint);
            }

            Array.Sort(sorted, indices, 0, length);
            NormalScores(sorted.AsSpan(0, length), indices, transformed);
            // Constant folded scores must not mask disagreement in the ranked chains.
            maximum = double.MaxNumber(scores.RHat, Calculate(matrix, false).RHat);
        }

        return new RankDiagnostics(maximum, scores.EffectiveSampleSize, tailSize);
    }

    private static void NormalScores(ReadOnlySpan<double> sorted, int[] indices, double[] destination)
    {
        for (var start = 0; start < sorted.Length;)
        {
            var end = start + 1;
            while (end < sorted.Length && sorted[end] == sorted[start])
            {
                end++;
            }

            // Blom plotting positions using the average one-based rank of each tie.
            var rank = start + (end - start + 1.0) / 2;
            var score = NormalDistribution.Standard.Quantile((rank - 0.375) / (sorted.Length + 0.25));
            for (var i = start; i < end; i++)
            {
                destination[indices[i]] = score;
            }

            start = end;
        }
    }
}
