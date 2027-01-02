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

    /// <summary>
    /// Copies the distances as <see cref="TryRead{T}(ReadOnlySpan{T}, T, Span{double})"/> does. If all are so small that
    /// converting them to <see cref="double"/> could round them or make them zero, multiplies them by ten to the power
    /// of <paramref name="decimalExponent"/> first.
    /// </summary>
    public static bool TryRead<T>(ReadOnlySpan<T> values, T origin, Span<double> distances, out int decimalExponent)
        where T : struct, INumberBase<T>
    {
        decimalExponent = 0;

        if (!TryRead(values, origin, distances))
        {
            return false;
        }

        if (NumericsNumberHelper.HasValuesBelowDouble<T>()
            && Math.Abs(TensorPrimitives.MaxMagnitude<double>(distances)) < DoubleConstants.SmallestPreciseScale)
        {
            decimalExponent = GetDecimalExponent(GetLargestDistance(values, origin));

            if (decimalExponent != 0)
            {
                ReadScaled(values, origin, decimalExponent, distances);
            }
        }

        return true;
    }

    /// <summary>
    /// Copies the distances, multiplied by ten to the power of <paramref name="decimalExponent"/> before they become
    /// doubles. Use this and the two methods below only if
    /// <see cref="NumericsNumberHelper.HasValuesBelowDouble{T}"/> is true.
    /// </summary>
    public static void ReadScaled<T>(ReadOnlySpan<T> values, T origin, int decimalExponent, Span<double> distances)
        where T : struct, INumberBase<T>
    {
        var start = NumericsNumberHelper.ConvertToDecimal128(origin);

        for (var i = 0; i < values.Length; i++)
        {
            // Scaling up by a power of ten does not round.
            distances[i] = (double)Decimal128.ScaleB(
                NumericsNumberHelper.ConvertToDecimal128(values[i]) - start, decimalExponent);
        }
    }

    /// <summary>Gets the size of the largest distance, which can be too small for a <see cref="double"/>.</summary>
    public static Decimal128 GetLargestDistance<T>(ReadOnlySpan<T> values, T origin)
        where T : struct, INumberBase<T>
    {
        var start = NumericsNumberHelper.ConvertToDecimal128(origin);
        var largest = Decimal128.Zero;

        foreach (var item in values)
        {
            largest = Decimal128.MaxMagnitude(largest, NumericsNumberHelper.ConvertToDecimal128(item) - start);
        }

        return Decimal128.Abs(largest);
    }

    /// <summary>
    /// Gets the power of ten that gives the largest distance 15 digits before the point, or zero if distances of its
    /// size need no scaling. A <see cref="double"/> holds every whole number with 15 digits, so distances with few
    /// digits do not round.
    /// </summary>
    public static int GetDecimalExponent(Decimal128 largest)
    {
        return largest == Decimal128.Zero || (double)largest >= DoubleConstants.SmallestPreciseScale
            ? 0
            : 14 - Decimal128.ILogB(largest);
    }
}
