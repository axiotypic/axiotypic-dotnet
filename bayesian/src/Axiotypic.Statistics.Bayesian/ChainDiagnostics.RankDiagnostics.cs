// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

public static partial class ChainDiagnostics
{
    /// <summary>Computes rank-normalized split R-hat and bulk and tail ESS for [chain, draw] values.</summary>
    /// <remarks>
    /// Pool the draws and turn their ranks into scores on a standard normal distribution. This reduces the
    /// influence of a few extreme values. Repeating the comparison on distances from the pooled median
    /// (folding) helps detect chains with similar centers but different spreads. Follows
    /// <see href="https://doi.org/10.1214/20-BA1221">Vehtari et al. (2021)</see>, section 4.
    /// <para>
    /// Ties receive their average rank. Odd-length chains lose the middle draw after computing the
    /// pooled median and quantiles. R-hat needs four draws per chain and ESS needs six.
    /// Non-finite draws or constant retained draws give undefined diagnostics. If folding
    /// produces a constant, the rank-normalized R-hat uses the unfolded scores alone. If most
    /// draws share the lowest or highest value, the tail ESS uses the other tail alone.
    /// </para>
    /// </remarks>
    public static RankDiagnostics EvaluateRanks(ReadOnlyTensorSpan<double> chains) => EvaluateRanks(chains, null);

    internal static RankDiagnostics EvaluateRanks(ReadOnlyTensorSpan<double> chains, RankWorkspace? workspace,
        SummaryCancellation cancellation = default) =>
        RankEstimates(chains, rHat: true, bulk: true, tail: true, workspace, cancellation);

    /// <summary>Computes all three rank diagnostics for equal-length chains.</summary>
    public static RankDiagnostics EvaluateRanks(IReadOnlyList<double[]> chains) => EvaluateRanks(Pack(chains));

    /// <summary>Returns the larger available split R-hat of the normal scores and folded normal scores.</summary>
    /// <remarks>Follows <see href="https://doi.org/10.1214/20-BA1221">Vehtari et al. (2021)</see>, sections 4.1 and 4.2.
    /// Chains stuck at different constants give positive infinity. An undefined R-hat does not establish
    /// convergence.</remarks>
    public static double RankNormalizedRHat(ReadOnlyTensorSpan<double> chains) =>
        RankNormalizedRHat(chains, default);

    internal static double RankNormalizedRHat(ReadOnlyTensorSpan<double> chains, SummaryCancellation cancellation,
        RankWorkspace? workspace = null) =>
        RankEstimates(chains, rHat: true, bulk: false, tail: false, workspace, cancellation).RankNormalizedRHat;

    /// <summary>Returns rank-normalized split R-hat for equal-length chains.</summary>
    public static double RankNormalizedRHat(IReadOnlyList<double[]> chains) => RankNormalizedRHat(Pack(chains));

    /// <summary>Estimates ESS from the pooled normal scores of split chains.</summary>
    /// <remarks>
    /// Bulk ESS describes how well the chains explore the main body of the distribution. See
    /// <see href="https://doi.org/10.1214/20-BA1221">Vehtari et al. (2021)</see>, section 4.1.
    /// </remarks>
    public static double BulkEffectiveSampleSize(ReadOnlyTensorSpan<double> chains) =>
        RankEstimates(chains, rHat: false, bulk: true, tail: false).BulkEffectiveSampleSize;

    /// <summary>Estimates bulk ESS for equal-length chains.</summary>
    public static double BulkEffectiveSampleSize(IReadOnlyList<double[]> chains) => BulkEffectiveSampleSize(Pack(chains));

    /// <summary>Returns the smaller ESS of the lower 5% and upper 5% indicators, including ties.</summary>
    /// <remarks>
    /// Each indicator is one when the draw lies in that tail and zero otherwise. A low tail ESS warns that
    /// estimates of extreme percentiles may be noisy. If one indicator is constant, only the other contributes.
    /// Follows <see href="https://doi.org/10.1214/20-BA1221">Vehtari et al. (2021)</see>, section 4.3.
    /// </remarks>
    public static double TailEffectiveSampleSize(ReadOnlyTensorSpan<double> chains) =>
        RankEstimates(chains, rHat: false, bulk: false, tail: true).TailEffectiveSampleSize;

    /// <summary>Estimates tail ESS for equal-length chains.</summary>
    public static double TailEffectiveSampleSize(IReadOnlyList<double[]> chains) => TailEffectiveSampleSize(Pack(chains));

    private static RankDiagnostics RankEstimates(ReadOnlyTensorSpan<double> chains, bool rHat, bool bulk, bool tail,
        RankWorkspace? workspace = null, SummaryCancellation cancellation = default)
    {
        cancellation.Start(SummaryPhase.PrepareRanks);
        var (count, draws, _) = Shape(chains);
        workspace ??= new RankWorkspace(count, draws);
        workspace.IsSorted = false;
        if (draws < 4)
        {
            return RankDiagnostics.Undefined;
        }

        var sorted = workspace.Sorted;
        var indices = workspace.Indices;
        chains.FlattenTo(sorted);
        if (!Numerics.VectorKernels.AllFinite(sorted))
        {
            return RankDiagnostics.Undefined;
        }

        for (var i = 0; i < indices.Length; i++)
        {
            indices[i] = i;
        }

        cancellation.Start(SummaryPhase.SortRanks);
        Array.Sort(sorted, indices);
        workspace.IsSorted = true;
        cancellation.Check();
        var transformed = workspace.Transformed;
        var matrix = new ReadOnlyTensorSpan<double>(transformed, [count, draws]);
        var tailSize = double.NaN;
        if (tail && draws >= 6)
        {
            cancellation.Start(SummaryPhase.LowerTail);
            // For inclusive comparisons to linearly interpolated quantiles, the
            // two outer order statistics suffice, even with repeated values.
            var offset = (sorted.Length - 1) / 20;
            var lower = sorted[offset];
            var upper = sorted[sorted.Length - 1 - offset];
            for (var i = 0; i < sorted.Length; i++)
            {
                transformed[indices[i]] = sorted[i] <= lower ? 1 : 0;
            }

            var left = Calculate(matrix, true, Truncation.Posterior, workspace.Centered).EffectiveSampleSize;
            cancellation.Start(SummaryPhase.UpperTail);
            for (var i = 0; i < sorted.Length; i++)
            {
                transformed[indices[i]] = sorted[i] >= upper ? 1 : 0;
            }

            // An indicator that never varies says nothing, so it must not hide the size of the other tail.
            var right = Calculate(matrix, true, Truncation.Posterior, workspace.Centered).EffectiveSampleSize;
            tailSize = double.MinNumber(left, right);
        }

        if (!rHat && !bulk)
        {
            return RankDiagnostics.Undefined with { TailEffectiveSampleSize = tailSize };
        }

        cancellation.Start(SummaryPhase.Scores);
        var lowerMedian = sorted[(sorted.Length - 1) / 2];
        var upperMedian = sorted[sorted.Length / 2];
        // Rank only retained draws, preserving their original locations for Calculate.
        var known = workspace.Scores;
        var retained = workspace.Distances.AsSpan(0, known.Length);
        if (draws % 2 == 0)
        {
            sorted.CopyTo(retained);
        }
        else
        {
            var length = 0;
            for (var i = 0; i < sorted.Length; i++)
            {
                if (indices[i] % draws != draws / 2)
                {
                    retained[length] = sorted[i];
                    indices[length++] = indices[i];
                }
            }
        }

        NormalScores(retained, indices, transformed, known);
        cancellation.Start(SummaryPhase.Bulk);
        var scores = Calculate(matrix, bulk, Truncation.Posterior, workspace.Centered);
        var maximum = double.NaN;
        if (rHat)
        {
            cancellation.Start(SummaryPhase.Fold);
            // No draw lies between the two central order statistics. The distance
            // to the nearer endpoint differs from the absolute deviation by the
            // same half-gap for every draw. This keeps the order and exact ties
            // even when the midpoint rounds to one of the endpoints.
            var overflow = !double.IsFinite(lowerMedian - retained[0]) || !double.IsFinite(retained[^1] - upperMedian);
            foreach (ref var value in retained)
            {
                var endpoint = value <= lowerMedian ? lowerMedian : upperMedian;
                value = Math.Abs(overflow ? value / 2 - endpoint / 2 : value - endpoint);
            }

            FoldedScores(retained, indices, transformed, known);
            cancellation.Start(SummaryPhase.Folded);
            // Constant folded scores must not mask disagreement in the ranked chains.
            maximum = double.MaxNumber(scores.RHat, Calculate(matrix, false, centered: workspace.Centered).RHat);
        }

        return new RankDiagnostics(maximum, scores.EffectiveSampleSize, tailSize);
    }

    private static void NormalScores(ReadOnlySpan<double> sorted, ReadOnlySpan<int> indices, Span<double> destination,
        Span<double> known)
    {
        for (var start = 0; start < sorted.Length;)
        {
            var end = start + 1;
            while (end < sorted.Length && sorted[end] == sorted[start])
            {
                end++;
            }

            Assign(NormalScore(start, end, known), indices[start..end], destination);
            start = end;
        }
    }

    // Scores the distances of the sorted draws from the median. They fall and then rise, because rounding keeps their
    // order. So the largest of those that remain are at the two ends, and no second sort is necessary. The loop ends
    // because no distance is NaN: the caller has rejected draws that are not finite.
    private static void FoldedScores(ReadOnlySpan<double> distances, ReadOnlySpan<int> indices, Span<double> destination,
        Span<double> known)
    {
        var (low, high) = (0, distances.Length);
        while (low < high)
        {
            var (start, end) = (low, high);
            var distance = Math.Max(distances[low], distances[high - 1]);
            while (low < high && distances[low] == distance)
            {
                low++;
            }

            while (low < high && distances[high - 1] == distance)
            {
                high--;
            }

            var score = NormalScore(high - low, end - start, known);
            Assign(score, indices[start..low], destination);
            Assign(score, indices[high..end], destination);
        }
    }

    private static void Assign(double score, ReadOnlySpan<int> indices, Span<double> destination)
    {
        foreach (var index in indices)
        {
            destination[index] = score;
        }
    }

    // Returns the score of the ordered draws from start up to end, which are equal. The known scores are those of the
    // draws without a tie, or zero if not computed yet.
    private static double NormalScore(int start, int end, Span<double> known)
    {
        if (end - start == 1 && known[start] != 0)
        {
            return known[start];
        }

        // Blom plotting positions using the average one-based rank of each tie.
        var rank = start + (end - start + 1.0) / 2;
        var score = NormalDistribution.Standard.Quantile((rank - 0.375) / (known.Length + 0.25));
        if (end - start == 1)
        {
            known[start] = score;
        }

        return score;
    }
}
