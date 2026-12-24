// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>
/// Reads the values of a sample as distances from an origin, for sums that are exact and cannot overflow. They keep
/// their scale, because dividing by one could turn small distances into zeros.
/// </summary>
internal static class ExactOffsets
{
    /// <summary>
    /// Gets zero for a type whose values all convert to <see cref="double"/> without rounding, because subtracting
    /// anything else could round. For any other type, gets the origin that keeps the most digits.
    /// </summary>
    public static T GetOrigin<T>(ReadOnlySpan<T> values)
        where T : struct, INumberBase<T>
    {
        return NumericsNumberHelper.ConvertsExactlyToDouble<T>() ? T.Zero : new SampleCenter<T, double>(values).Origin;
    }

    /// <summary>Copies the distances, and returns <see langword="false"/> if one is not finite.</summary>
    public static bool TryRead<T>(ReadOnlySpan<T> values, T origin, Span<double> distances)
        where T : struct, INumberBase<T>
    {
        for (var i = 0; i < values.Length; i++)
        {
            distances[i] = NumericsNumberHelper.ConvertInputChecked<T, double>(values[i] - origin);
        }

        return TensorPrimitives.IsFiniteAll<double>(distances);
    }
}
