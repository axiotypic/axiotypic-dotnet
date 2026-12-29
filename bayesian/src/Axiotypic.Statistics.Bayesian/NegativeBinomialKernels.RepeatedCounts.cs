// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

// With η = log μ and e = μ / r, the log probability of a count k is
//
//   T(k) + k η − (k + r) log(1 + e),  T(k) = log Γ(k + r) − log Γ(r) − k log r − log k!.
//
// Its derivative is s = (k − r e) / (1 + e) with respect to η, and D(k) − log(1 + e) − s / r with respect to r, where
// D(k) = ψ(k + r) − ψ(r). T and D need functions that are slow to calculate, but only once for each different count if
// every row has the same r. The rest is vector arithmetic.
//
// These terms are larger than the probability that they give and partly cancel. So the absolute rounding error is a few
// units in the last place of k |η| + (k + r) log(1 + e), and not of the result. Evaluate avoids that at a higher cost.
internal static partial class NegativeBinomialKernels
{
    // Scratch for intermediate results, small enough for the stack.
    private const int Chunk = 256;

    // Outside these limits an intermediate result could overflow or keep too few digits.
    private const double SmallestPrecision = 1e-8;
    private const double LargestPrecision = 1e8;
    private const double LargestLogRatio = 600;

    /// <summary>Writes the log probability of each count, or returns false and leaves it to <see cref="Evaluate"/>.</summary>
    internal static bool TryLogProbability(RepeatedCounts repeated, int first, ReadOnlySpan<double> counts,
        ReadOnlySpan<double> logMeans, double r, Span<double> output)
    {
        if (!IsModerate(logMeans, r))
        {
            return false;
        }

        // By Stirling's formula, log Γ(z) = z log z − z + remainder(z).
        Span<double> table = stackalloc double[repeated.Values.Length];
        var remainder = GammaFunctions.LogGammaRemainder(r);
        for (var j = 0; j < table.Length; j++)
        {
            var k = repeated.Values[j];
            table[j] = k == 0 ? 0 : GammaFunctions.LogGammaRemainder(k + r) - remainder
                + ((k + r) * GammaFunctions.LogOnePlus(k / r)) - k - repeated.LogFactorials[j];
        }

        var logPrecision = Math.Log(r);
        Span<double> scratch = stackalloc double[2 * Math.Min(Chunk, counts.Length)];
        for (var start = 0; start < counts.Length; start += Chunk)
        {
            var length = Math.Min(Chunk, counts.Length - start);
            var k = counts.Slice(start, length);
            var logMean = logMeans.Slice(start, length);
            var terms = output.Slice(start, length);
            var logs = scratch[..length];
            var totals = scratch.Slice(length, length);
            PinnedPrimitives.Subtract(logMean, logPrecision, logs);
            ExponentialKernels.Exp(logs, logs);
            VectorFunctions.LogOnePlus(logs, logs);
            PinnedPrimitives.Add(k, r, totals);
            PinnedPrimitives.Multiply(totals, logs, totals);
            repeated.LookUp(table, first + start, terms);
            PinnedPrimitives.MultiplyAdd(k, logMean, terms, terms);
            PinnedPrimitives.Subtract(terms, totals, terms);
        }

        return true;
    }

    /// <summary>
    /// Adds the derivatives of <see cref="TryLogProbability"/> to the targets, or returns false and leaves them to
    /// <see cref="Evaluate"/>. An empty target needs none.
    /// </summary>
    internal static bool TryAccumulateDerivatives(ReadOnlySpan<double> upstream, RepeatedCounts repeated, int first,
        ReadOnlySpan<double> counts, ReadOnlySpan<double> logMeans, double r, Span<double> logMeanTarget,
        Span<double> precisionTarget)
    {
        if (!IsModerate(logMeans, r))
        {
            return false;
        }

        Span<double> table = stackalloc double[precisionTarget.IsEmpty ? 0 : repeated.Values.Length];
        for (var j = 0; j < table.Length; j++)
        {
            var k = repeated.Values[j];
            table[j] = k == 0 ? 0 : GammaFunctions.DigammaErrorDifference(r, k) + GammaFunctions.LogOnePlus(k / r);
        }

        var logPrecision = Math.Log(r);
        Span<double> scratch = stackalloc double[4 * Math.Min(Chunk, counts.Length)];
        for (var start = 0; start < counts.Length; start += Chunk)
        {
            var length = Math.Min(Chunk, counts.Length - start);
            var weights = upstream.Slice(start, length);
            var ratios = scratch[..length];
            var slopes = scratch.Slice(length, length);
            var logs = scratch.Slice(2 * length, length);
            PinnedPrimitives.Subtract(logMeans.Slice(start, length), logPrecision, ratios);
            ExponentialKernels.Exp(ratios, ratios);
            PinnedPrimitives.MultiplyAdd(ratios, -r, counts.Slice(start, length), slopes);
            PinnedPrimitives.Add(ratios, 1, logs);
            PinnedPrimitives.Divide(slopes, logs, slopes);
            if (!logMeanTarget.IsEmpty)
            {
                VectorKernels.AccumulateProduct(logMeanTarget.Slice(start, length), weights, slopes);
            }

            if (!precisionTarget.IsEmpty)
            {
                var precisionSlopes = scratch.Slice(3 * length, length);
                VectorFunctions.LogOnePlus(ratios, logs);
                repeated.LookUp(table, first + start, precisionSlopes);
                PinnedPrimitives.Subtract(precisionSlopes, logs, precisionSlopes);
                PinnedPrimitives.Divide(slopes, r, slopes);
                PinnedPrimitives.Subtract(precisionSlopes, slopes, precisionSlopes);
                precisionTarget[0] += PinnedPrimitives.Dot(weights, precisionSlopes);
            }
        }

        return true;
    }

    private static bool IsModerate(ReadOnlySpan<double> logMeans, double r)
    {
        if (!(r is > SmallestPrecision and < LargestPrecision))
        {
            return false;
        }

        var logPrecision = Math.Log(r);
        return TensorPrimitives.Min(logMeans) > logPrecision - LargestLogRatio
            && TensorPrimitives.Max(logMeans) < logPrecision + LargestLogRatio;
    }
}
