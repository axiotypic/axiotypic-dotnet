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

        if (!NumericsNumberHelper.HasValuesBelowDouble<T>()
            || Math.Abs(TensorPrimitives.MaxMagnitude<double>(distances)) >= DoubleConstants.SmallestPreciseScale)
        {
            return true;
        }

        var start = NumericsNumberHelper.ConvertToDecimal128(origin);
        var largest = Decimal128.Zero;

        foreach (var item in values)
        {
            largest = Decimal128.MaxMagnitude(largest, NumericsNumberHelper.ConvertToDecimal128(item) - start);
        }

        if (largest == Decimal128.Zero)
        {
            return true;
        }

        decimalExponent = GetDecimalExponent(largest);

        for (var i = 0; i < values.Length; i++)
        {
            distances[i] = (double)Decimal128.ScaleB(
                NumericsNumberHelper.ConvertToDecimal128(values[i]) - start, decimalExponent);
        }

        return true;
    }

    /// <summary>
    /// Gets the power of ten that gives a number 15 digits before the point. A <see cref="double"/> holds every whole
    /// number of that size, so a sample of numbers with few digits does not round.
    /// </summary>
    public static int GetDecimalExponent(Decimal128 largest)
    {
        return 14 - Decimal128.ILogB(largest);
    }
}
