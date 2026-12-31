// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.DataFrames;

/// <summary>Extensions over <see cref="IReadOnlyDataFrame"/>.</summary>
public static partial class DataFrameExtensions
{
    /// <summary>
    /// Tries to find the column named <paramref name="name"/> in
    /// <paramref name="dataFrame"/>. Returns <see langword="true"/> when found
    /// (with <paramref name="series"/> set to the column) and
    /// <see langword="false"/> otherwise.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="dataFrame"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
    public static bool TryGetSeries(
        this IReadOnlyDataFrame dataFrame,
        string name,
        [NotNullWhen(true)] out IReadOnlySeries? series)
    {
        ArgumentNullException.ThrowIfNull(dataFrame);
        ArgumentNullException.ThrowIfNull(name);

        series = dataFrame[name];

        return series is not null;
    }
}
