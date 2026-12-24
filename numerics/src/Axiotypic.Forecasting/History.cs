// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Forecasting;

/// <summary>Reads past values, and adds up numbers of any size.</summary>
internal static class History
{
    /// <summary>Copies the values of a series as doubles, with NaN for a missing one.</summary>
    /// <param name="history">The series.</param>
    /// <param name="parameter">The name that the caller gives the series, for an exception.</param>
    /// <exception cref="ArgumentException">A value is infinite.</exception>
    public static double[] Read<T>(IReadOnlySeries<T> history, string parameter)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(history, parameter);
        var source = history.AsReadOnlySpan();
        var values = new double[source.Length];
        for (var i = 0; i < values.Length; i++)
        {
            // NA converts to NaN.
            values[i] = double.CreateChecked(source[i]);
        }

        ThrowIfInfinite(values, parameter);

        return values;
    }

    /// <exception cref="ArgumentException">A value is infinite.</exception>
    public static void ThrowIfInfinite(ReadOnlySpan<double> history, string parameter)
    {
        for (var i = 0; i < history.Length; i++)
        {
            if (double.IsInfinity(history[i]))
            {
                throw new ArgumentException(
                    $"The value at row {i} is infinite. Use NaN for a missing value.", parameter);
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

    /// <summary>
    /// Adds up values from the first to the last. The result is infinite only if the total is too large, and NaN if a
    /// value is.
    /// </summary>
    /// <remarks>
    /// Use this for the total of a forecast and for the total of what happened, so that they round alike. A range of no
    /// width would otherwise miss a total that repeats exactly.
    /// </remarks>
    public static double Sum(ReadOnlySpan<double> values)
    {
        // Enough for the largest number of values that a span can hold.
        const int headroom = 32;
        var sum = 0.0;
        var scaled = 0.0;
        foreach (var value in values)
        {
            sum += value;
            scaled += Math.ScaleB(value, -headroom);
        }

        // A sum can overflow part way and still have a total that fits.
        return double.IsInfinity(sum) ? Math.ScaleB(scaled, headroom) : sum;
    }
}
