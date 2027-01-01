// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Adds sign × elements[index] × factor to the value of each row, and the derivatives of that term.</summary>
/// <remarks>
/// The factor has one value for each row, one for all rows, or none. The sign is 1 or −1, so multiplying by it is exact.
/// Each product is rounded before the sum.
/// </remarks>
internal static class LookupKernels
{
    // Scratch for looked-up values, small enough for the stack.
    private const int Chunk = 256;

    internal static void Add(ReadOnlySpan<double> elements, double sign, ReadOnlySpan<int> indices,
        ReadOnlySpan<double> factor, Span<double> output)
    {
        indices = indices[..output.Length];
        if (factor.Length == output.Length)
        {
            for (var i = 0; i < output.Length; i++)
            {
                output[i] += sign * elements[indices[i]] * factor[i];
            }

            return;
        }

        var scale = factor.IsEmpty ? sign : sign * factor[0];
        for (var i = 0; i < output.Length; i++)
        {
            output[i] += scale * elements[indices[i]];
        }
    }

    /// <summary>Adds the derivative of each row to the element that it looks up.</summary>
    internal static void Accumulate(Span<double> target, double sign, ReadOnlySpan<int> indices,
        ReadOnlySpan<double> upstream, ReadOnlySpan<double> factor)
    {
        indices = indices[..upstream.Length];
        if (factor.Length == upstream.Length)
        {
            for (var i = 0; i < upstream.Length; i++)
            {
                target[indices[i]] += sign * upstream[i] * factor[i];
            }

            return;
        }

        var scale = factor.IsEmpty ? sign : sign * factor[0];
        for (var i = 0; i < upstream.Length; i++)
        {
            target[indices[i]] += scale * upstream[i];
        }
    }

    /// <summary>Adds the derivatives of the factor.</summary>
    internal static void AccumulateFactor(Span<double> target, double sign, ReadOnlySpan<int> indices,
        ReadOnlySpan<double> upstream, ReadOnlySpan<double> elements)
    {
        if (target.Length != 1)
        {
            Add(elements, sign, indices, upstream, target);
            return;
        }

        Span<double> scratch = stackalloc double[Math.Min(Chunk, upstream.Length)];
        for (var start = 0; start < upstream.Length; start += Chunk)
        {
            var rows = scratch[..Math.Min(Chunk, upstream.Length - start)];
            for (var i = 0; i < rows.Length; i++)
            {
                rows[i] = elements[indices[start + i]];
            }

            VectorKernels.AccumulateSumOfProducts(target, sign, upstream.Slice(start, rows.Length), rows);
        }
    }
}
