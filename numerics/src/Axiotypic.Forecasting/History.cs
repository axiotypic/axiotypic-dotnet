// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Forecasting;

/// <summary>Reads past values, and scales them.</summary>
internal static class History
{
    /// <summary>Copies the values of a series as doubles, with NaN for a missing one.</summary>
    /// <exception cref="ArgumentException">A value is infinite.</exception>
    public static double[] Read<T>(IReadOnlySeries<T> history)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(history);
        var source = history.AsReadOnlySpan();
        var values = new double[source.Length];
        for (var i = 0; i < values.Length; i++)
        {
            // NA converts to NaN.
            values[i] = double.CreateChecked(source[i]);
        }

        ThrowIfInfinite(values);

        return values;
    }

    /// <exception cref="ArgumentException">A value is infinite.</exception>
    public static void ThrowIfInfinite(ReadOnlySpan<double> history)
    {
        for (var i = 0; i < history.Length; i++)
        {
            if (double.IsInfinity(history[i]))
            {
                throw new ArgumentException(
                    $"The value at row {i} is infinite. Use NaN for a missing value.", nameof(history));
            }
        }
    }

    /// <summary>
    /// Gets the exponent of the power of two that brings the largest magnitude to between 1 and 2. Sums and squares of
    /// the scaled values then neither overflow nor lose small values to underflow.
    /// </summary>
    /// <remarks>Scaling by a power of two is exact, except for a result so small that it cannot matter.</remarks>
    public static int GetScale(ReadOnlySpan<double> values)
    {
        var largest = 0.0;
        foreach (var value in values)
        {
            // This skips NaN.
            if (Math.Abs(value) > largest)
            {
                largest = Math.Abs(value);
            }
        }

        return largest == 0.0 ? 0 : -Math.ILogB(largest);
    }
}
