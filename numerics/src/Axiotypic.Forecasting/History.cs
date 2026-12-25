// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Forecasting;

/// <summary>Reads past values, and averages numbers of any size.</summary>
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
    /// Adds up values and rounds once, so that small values survive when large ones cancel. The result is infinite only
    /// if the total is too large, and NaN if a value is.
    /// </summary>
    /// <remarks>
    /// Use this for the total of a forecast and for the total of what happened, so that they round alike. A range of no
    /// width would otherwise miss a total that repeats exactly.
    /// </remarks>
    public static double Sum(ReadOnlySpan<double> values)
    {
        var sum = new ExactProductSum();
        foreach (var value in values)
        {
            if (double.IsNaN(value))
            {
                return double.NaN;
            }

            sum.AddProduct(value, 1.0);
        }

        return sum.GetSum();
    }

    /// <summary>Gets the mean of numbers that are zero or more, or NaN if there are none.</summary>
    public static double Mean(ReadOnlySpan<double> values)
    {
        if (values.IsEmpty)
        {
            return double.NaN;
        }

        var sum = new ExactProductSum();
        foreach (var value in values)
        {
            if (double.IsPositiveInfinity(value))
            {
                return value;
            }

            sum.AddProduct(value, 1.0);
        }

        return sum.GetSum(values.Length);
    }

    /// <summary>
    /// Gets the mean size of the change from one period to the next in each of several histories, or NaN where no two
    /// neighbors are both known. The first history holds the first <paramref name="firstLength"/> values, which must be
    /// at least two, and each of the others holds one value more than the history before it.
    /// </summary>
    /// <remarks>
    /// The sum is exact, so one running sum gives each history the same mean as a sum of its own.
    /// </remarks>
    public static double[] MeanAbsoluteChanges(ReadOnlySpan<double> values, int firstLength, int histories)
    {
        var means = new double[histories];
        var sum = new ExactProductSum();
        var count = 0;
        for (var length = 2; length < firstLength + histories; length++)
        {
            var before = values[length - 2];
            var after = values[length - 1];
            if (!double.IsNaN(before) && !double.IsNaN(after))
            {
                var change = new ExactProductSum();
                change.AddProduct(after, 1.0);
                change.AddProduct(before, -1.0);
                sum.AddMagnitude(change);
                count++;
            }

            if (length >= firstLength)
            {
                means[length - firstLength] = count == 0 ? double.NaN : sum.GetSum(count);
            }
        }

        return means;
    }
}
