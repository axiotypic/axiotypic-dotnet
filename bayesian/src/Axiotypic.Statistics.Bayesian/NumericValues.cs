// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Converts a caller's numbers to doubles. Every error names the caller's argument.</summary>
internal static class NumericValues
{
    private static readonly BigInteger s_largest = new(double.MaxValue);

    /// <summary>Returns the query points as doubles. Points that are already doubles keep their memory.</summary>
    /// <remarks>The <see cref="double"/> method that takes the result checks it again and does not keep it.</remarks>
    internal static ReadOnlySpan<double> Query<T>(ReadOnlySpan<T> query) where T : struct, INumberBase<T>
    {
        if (typeof(T) != typeof(double))
        {
            return ToDoubles(query, nameof(query));
        }

        unsafe
        {
            // SAFETY: T is double here, so this is the same span with its type spelled out.
            return MemoryMarshal.Cast<T, double>(query);
        }
    }

    internal static double[] ToDoubles<T>(ReadOnlySpan<T> values, string parameter) where T : struct, INumberBase<T>
    {
        var result = new double[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            result[i] = ToDouble(values[i], i, parameter);
        }

        return result;
    }

    private static double ToDouble<T>(T value, int index, string parameter) where T : struct, INumberBase<T>
    {
        // Check the source first. The conversion can hide a missing value or an infinity of another type.
        if (CategorySet.IsMissing(value))
        {
            throw new ArgumentException($"Missing value at index {index}.", parameter);
        }

        if (!T.IsFinite(value))
        {
            throw new ArgumentException($"The value at index {index} must be finite.", parameter);
        }

        // An integer just past the largest double rounds back to it, so the check after the conversion would miss it.
        if (typeof(T) == typeof(BigInteger) && BigInteger.Abs((BigInteger)(object)value) > s_largest)
        {
            throw new ArgumentException($"The value at index {index} does not fit in a double.", parameter);
        }

        double result;
        try
        {
            result = double.CreateChecked(value);
        }
        catch (OverflowException error)
        {
            throw new ArgumentException($"The value at index {index} does not fit in a double.", parameter, error);
        }
        catch (NotSupportedException error)
        {
            throw new ArgumentException(
                $"The value at index {index} has no conversion from {typeof(T).Name} to double.", parameter, error);
        }

        // A type with a wider range can convert to an infinity instead of throwing.
        return double.IsFinite(result)
            ? result
            : throw new ArgumentException($"The value at index {index} does not fit in a double.", parameter);
    }
}
