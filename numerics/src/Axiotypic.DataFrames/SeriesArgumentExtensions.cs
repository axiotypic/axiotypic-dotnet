// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>Checks of series that throw <see cref="NumericsArgumentException"/>.</summary>
public static class SeriesArgumentExtensions
{
    extension(NumericsArgumentException)
    {
        /// <summary>Throws when the series in <paramref name="collection"/> are not all of equal <see cref="IReadOnlySeries.Length"/>.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="collection"/> or any element in <paramref name="collection"/> is <see langword="null"/>.</exception>
        public static void ThrowIfNotEqualLength(IReadOnlyCollection<IReadOnlySeries> collection)
        {
            ArgumentNullException.ThrowIfNull(collection);

            if (collection.Count == 0)
            {
                return;
            }

            int? length = null;
            foreach (var series in collection)
            {
                length = CheckLength(series, length, nameof(collection));
            }
        }
    }

    // Check every column before the frame assigns any names. A span avoids boxing the list enumerator.
    internal static void ValidateColumns<T>(ReadOnlySpan<T> columns, string parameterName) where T : IReadOnlySeries
    {
        int? length = null;
        foreach (var series in columns)
        {
            length = CheckLength(series, length, parameterName);
        }
    }

    private static int CheckLength(IReadOnlySeries series, int? expected, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(series, parameterName);
        var length = series.Length;
        if (expected.HasValue && length != expected.GetValueOrDefault())
        {
            NumericsArgumentException.Throw("Each collection must have the same length.");
        }

        return length;
    }
}
