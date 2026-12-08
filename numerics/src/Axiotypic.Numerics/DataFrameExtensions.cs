// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Numerics;

/// <summary>Extensions over <see cref="IReadOnlyDataFrame"/>.</summary>
public static class DataFrameExtensions
{
    /// <summary>
    /// Tries to find the column named <paramref name="name"/> in
    /// <paramref name="dataFrame"/>. Returns <see langword="true"/> when found
    /// (with <paramref name="series"/> set to the column) and
    /// <see langword="false"/> otherwise.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="dataFrame"/> is <see langword="null"/>.</exception>
    public static bool TryGetSeries(
        this IReadOnlyDataFrame dataFrame,
        string name,
        [NotNullWhen(true)] out IReadOnlySeries? series)
    {
        ArgumentNullException.ThrowIfNull(dataFrame);

        series = dataFrame[name];

        if (series is null)
        {
            return false;
        }

        return true;
    }
}
