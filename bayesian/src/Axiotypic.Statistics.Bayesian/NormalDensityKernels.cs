// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The log density of a normal distribution and its derivatives, without a vector for each operation.</summary>
internal static class NormalDensityKernels
{
    /// <summary>Half of log(2π).</summary>
    internal static readonly double HalfLogTwoPi = 0.5 * Math.Log(2 * Math.PI);

    // Scratch for intermediate results, small enough for the stack.
    private const int Chunk = 256;

    private static readonly double s_rootHalf = Math.Sqrt(0.5);

    /// <summary>Writes the log density of each value for a constant mean and standard deviation.</summary>
    /// <remarks>
    /// Each value takes the same steps as in the formula of <see cref="Normal"/>, so the results have the same bits. The
    /// inputs are the mean, the standard deviation and its logarithm.
    /// </remarks>
    internal static void LogDensity(ReadOnlySpan<double> values, ReadOnlySpan<double> inputs, Span<double> output)
    {
        var (mean, deviation, logDeviation) = (inputs[0], inputs[1], inputs[2]);
        if (values.Length < VectorKernels.MinimumLength)
        {
            for (var i = 0; i < values.Length; i++)
            {
                var z = (values[i] - mean) / deviation;
                output[i] = ((-0.5 * z) * z) - logDeviation - HalfLogTwoPi;
            }

            return;
        }

        Span<double> scratch = stackalloc double[Math.Min(Chunk, values.Length)];
        for (var start = 0; start < values.Length; start += Chunk)
        {
            var z = scratch[..Math.Min(Chunk, values.Length - start)];
            var terms = output.Slice(start, z.Length);
            PinnedPrimitives.Subtract(values.Slice(start, z.Length), mean, z);
            Divide(z, deviation);
            PinnedPrimitives.Multiply(z, -0.5, terms);
            PinnedPrimitives.Multiply(terms, z, terms);
            PinnedPrimitives.Subtract(terms, logDeviation, terms);
            PinnedPrimitives.Subtract(terms, HalfLogTwoPi, terms);
        }
    }

    /// <summary>Adds the derivatives of <see cref="LogDensity"/>, each −upstream × z / deviation, to the target.</summary>
    internal static void AccumulateDerivatives(ReadOnlySpan<double> upstream, ReadOnlySpan<double> values,
        ReadOnlySpan<double> inputs, Span<double> target)
    {
        var (mean, deviation) = (inputs[0], inputs[1]);
        if (values.Length < VectorKernels.MinimumLength)
        {
            for (var i = 0; i < values.Length; i++)
            {
                target[i] -= (upstream[i] * ((values[i] - mean) / deviation)) / deviation;
            }

            return;
        }

        Span<double> scratch = stackalloc double[Math.Min(Chunk, values.Length)];
        for (var start = 0; start < values.Length; start += Chunk)
        {
            var slopes = scratch[..Math.Min(Chunk, values.Length - start)];
            PinnedPrimitives.Subtract(values.Slice(start, slopes.Length), mean, slopes);
            Divide(slopes, deviation);
            PinnedPrimitives.Multiply(slopes, upstream.Slice(start, slopes.Length), slopes);
            Divide(slopes, deviation);
            VectorKernels.AccumulateNegated(target.Slice(start, slopes.Length), slopes);
        }
    }

    /// <summary>Writes the log density of each observation for a common standard deviation.</summary>
    /// <remarks>There is one mean, or one for each observation.</remarks>
    internal static void LogDataDensity(ReadOnlySpan<double> observed, ReadOnlySpan<double> means, double deviation,
        Span<double> output)
    {
        VectorKernels.Subtract(observed, means, output);
        // Square z / √2, because z² can overflow where the density, with half of it, fits.
        Scale(output, s_rootHalf, deviation);
        PinnedPrimitives.Multiply(output, output, output);
        PinnedPrimitives.Subtract(-(Math.Log(deviation) + HalfLogTwoPi), output, output);
    }

    /// <summary>Adds the derivatives of <see cref="LogDataDensity"/> to the targets. An empty target needs none.</summary>
    /// <remarks>
    /// The derivatives are upstream × z / s for a mean and upstream × (z² − 1) / s for the standard deviation s. The sums
    /// over the observations run in the order of <see cref="InterleavedSums"/> or of the dot product.
    /// </remarks>
    internal static void AccumulateDataDerivatives(ReadOnlySpan<double> upstream, ReadOnlySpan<double> observed,
        ReadOnlySpan<double> means, double deviation, Span<double> meanTarget, Span<double> deviationTarget)
    {
        Span<double> scratch = stackalloc double[2 * Math.Min(Chunk, observed.Length)];
        for (var start = 0; start < observed.Length; start += Chunk)
        {
            var length = Math.Min(Chunk, observed.Length - start);
            var weights = upstream.Slice(start, length);
            var z = scratch[..length];
            var slopes = scratch.Slice(length, length);
            VectorKernels.Subtract(observed.Slice(start, length), means.Length == 1 ? means : means.Slice(start, length), z);
            Scale(z, 1, deviation);
            // Divide by the deviation before the second z, because z² alone can overflow.
            PinnedPrimitives.Multiply(weights, z, slopes);
            Scale(slopes, 1, deviation);
            if (meanTarget.Length == 1)
            {
                meanTarget[0] += InterleavedSums.Sum(slopes);
            }
            else if (!meanTarget.IsEmpty)
            {
                VectorKernels.Accumulate(meanTarget.Slice(start, length), slopes);
            }

            if (!deviationTarget.IsEmpty)
            {
                deviationTarget[0] += PinnedPrimitives.Dot(slopes, z) - (InterleavedSums.Sum(weights) / deviation);
            }
        }
    }

    // Each quotient has the bits of a division. Multiplication is faster, and the reciprocal of a power of two is exact
    // unless it overflows. Standard normal effects divide by one.
    private static void Divide(Span<double> values, double divisor)
    {
        var reciprocal = 1 / divisor;
        if (double.IsPow2(divisor) && double.IsNormal(reciprocal))
        {
            PinnedPrimitives.Multiply(values, reciprocal, values);
        }
        else
        {
            PinnedPrimitives.Divide(values, divisor, values);
        }
    }

    // Multiplies by factor / divisor. One division for all the values is faster than one for each, but the quotient of a
    // very small or large divisor overflows or loses digits.
    private static void Scale(Span<double> values, double factor, double divisor)
    {
        var quotient = factor / divisor;
        if (double.IsNormal(quotient))
        {
            PinnedPrimitives.Multiply(values, quotient, values);
            return;
        }

        PinnedPrimitives.Divide(values, divisor, values);
        PinnedPrimitives.Multiply(values, factor, values);
    }
}
