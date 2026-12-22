// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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

    /// <summary>Writes the fused <c>x[i] * y + addend[i]</c>, rounded once, to each destination element.</summary>
    public static void FusedMultiplyAdd(ReadOnlySpan<double> x, double y, ReadOnlySpan<double> addend,
        Span<double> destination)
    {
        if (x.Length >= MinimumLength)
        {
            TensorPrimitives.FusedMultiplyAdd(x, y, addend, destination);
            return;
        }

        for (var i = 0; i < x.Length; i++)
        {
            destination[i] = Math.FusedMultiplyAdd(x[i], y, addend[i]);
        }
    }
}
