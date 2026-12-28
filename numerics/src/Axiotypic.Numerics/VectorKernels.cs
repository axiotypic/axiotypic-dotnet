// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>Chooses between a <see cref="TensorPrimitives"/> kernel and a scalar loop by span length.</summary>
/// <remarks>Both paths give the same bits, so the choice affects only speed.</remarks>
internal static class VectorKernels
{
    /// <summary>The shortest span for which a TensorPrimitives call is faster than a scalar loop.</summary>
    public const int MinimumLength = 16;

    /// <summary>Returns whether every value is finite. An empty span passes.</summary>
    /// <remarks>
    /// <see cref="TensorPrimitives.IsFiniteAll{T}(ReadOnlySpan{T})"/> returns false for an empty span.
    /// </remarks>
    public static bool AllFinite(ReadOnlySpan<double> values)
    {
        if (values.Length >= MinimumLength)
        {
            return TensorPrimitives.IsFiniteAll(values);
        }

        foreach (var value in values)
        {
            if (!double.IsFinite(value))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Returns the largest absolute value, NaN if any value is NaN, or zero for an empty span.</summary>
    /// <remarks>
    /// <see cref="TensorPrimitives.MaxMagnitude{T}(ReadOnlySpan{T})"/> also keeps the sign of the value, which no caller
    /// here needs. On Arm64 in .NET 11.0.1 that takes about 17 times as long for 1,000 values.
    /// </remarks>
    public static double MaxAbs(ReadOnlySpan<double> values)
    {
        // On a processor with four doubles per vector, reducing four running maxima costs more than it saves
        // for the short columns of a small QR factorization.
        if (Vector<double>.Count == 4 && values.Length is > 0 and < 32)
        {
            return Math.Abs(TensorPrimitives.MaxMagnitude(values));
        }

        // Vector.Max and Math.Max both return NaN if either value is NaN.
        var largest = 0.0;
        if (Vector.IsHardwareAccelerated)
        {
            var width = Vector<double>.Count;
            Vector<double> first = default, second = default, third = default, fourth = default;
            while (values.Length >= 4 * width)
            {
                first = Vector.Max(first, Vector.Abs(new Vector<double>(values)));
                second = Vector.Max(second, Vector.Abs(new Vector<double>(values[width..])));
                third = Vector.Max(third, Vector.Abs(new Vector<double>(values[(2 * width)..])));
                fourth = Vector.Max(fourth, Vector.Abs(new Vector<double>(values[(3 * width)..])));
                values = values[(4 * width)..];
            }

            while (values.Length >= width)
            {
                first = Vector.Max(first, Vector.Abs(new Vector<double>(values)));
                values = values[width..];
            }

            first = Vector.Max(Vector.Max(first, second), Vector.Max(third, fourth));
            for (var lane = 0; lane < width; lane++)
            {
                largest = Math.Max(largest, first[lane]);
            }
        }

        foreach (var value in values)
        {
            largest = Math.Max(largest, Math.Abs(value));
        }

        return largest;
    }

    /// <summary>Returns the smallest and the largest value of a non-empty span, or NaN if any value is NaN.</summary>
    /// <remarks>
    /// One pass takes less time than <see cref="TensorPrimitives.Min{T}(ReadOnlySpan{T})"/> and
    /// <see cref="TensorPrimitives.Max{T}(ReadOnlySpan{T})"/> together. Of two zeros, the negative one is smaller.
    /// </remarks>
    public static (double Smallest, double Largest) GetRange(ReadOnlySpan<double> values)
    {
        var (smallest, largest) = (values[0], values[0]);
        if (Vector.IsHardwareAccelerated && values.Length >= Vector<double>.Count)
        {
            var width = Vector<double>.Count;
            var low = new Vector<double>(values);
            var high = low;
            values = values[width..];
            while (values.Length >= width)
            {
                var next = new Vector<double>(values);
                (low, high) = (Vector.Min(low, next), Vector.Max(high, next));
                values = values[width..];
            }

            for (var lane = 0; lane < width; lane++)
            {
                (smallest, largest) = (Math.Min(smallest, low[lane]), Math.Max(largest, high[lane]));
            }
        }

        foreach (var value in values)
        {
            (smallest, largest) = (Math.Min(smallest, value), Math.Max(largest, value));
        }

        return (smallest, largest);
    }

    /// <summary>Writes the fused <c>x[i] * y + addend[i]</c>, rounded once, to each destination element.</summary>
    public static void FusedMultiplyAdd(ReadOnlySpan<double> x, double y, ReadOnlySpan<double> addend,
        Span<double> destination)
    {
        if (x.Length >= MinimumLength)
        {
            PinnedPrimitives.FusedMultiplyAdd(x, y, addend, destination);
            return;
        }

        for (var i = 0; i < x.Length; i++)
        {
            destination[i] = Math.FusedMultiplyAdd(x[i], y, addend[i]);
        }
    }
}
