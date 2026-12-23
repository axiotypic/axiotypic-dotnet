// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Converts a caller's numbers to doubles. Every error names the caller's argument.</summary>
internal static class NumericValues
{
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

        double result;
        try
        {
            result = double.CreateChecked(value);
        }
        catch (OverflowException error)
        {
            throw new ArgumentException($"The value at index {index} does not fit in a double.", parameter, error);
        }

        // A type with a wider range, such as BigInteger, converts to an infinity instead of throwing.
        return double.IsFinite(result)
            ? result
            : throw new ArgumentException($"The value at index {index} does not fit in a double.", parameter);
    }
}
