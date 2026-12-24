// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Forecasting;

/// <summary>Reads past values, and averages numbers of any size.</summary>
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

    /// <summary>Gets the mean of numbers that are zero or more, or NaN if there are none.</summary>
    public static double Mean(ReadOnlySpan<double> values)
    {
        if (values.IsEmpty)
        {
            return double.NaN;
        }

        if (values.Contains(double.PositiveInfinity))
        {
            return double.PositiveInfinity;
        }

        var scale = GetScale(values);
        var sum = 0.0;
        foreach (var value in values)
        {
            sum += Math.ScaleB(value, scale);
        }

        return Math.ScaleB(sum / values.Length, -scale);
    }

    /// <summary>
    /// Gets the mean size of the change from one period to the next, or NaN if no two neighbors are both known.
    /// </summary>
    public static double MeanAbsoluteChange(ReadOnlySpan<double> history)
    {
        var scale = GetScale(history);
        var sum = 0.0;
        var count = 0;
        for (var i = 1; i < history.Length; i++)
        {
            var change = Math.ScaleB(history[i], scale) - Math.ScaleB(history[i - 1], scale);
            if (!double.IsNaN(change))
            {
                sum += Math.Abs(change);
                count++;
            }
        }

        return Math.ScaleB(sum / count, -scale);
    }
}
