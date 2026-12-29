// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>The name and columns that <see cref="DataFrame"/> and <see cref="ReadOnlyDataFrame"/> have in common.</summary>
public interface IReadOnlyDataFrame
{
    /// <summary>Gets the optional frame name.</summary>
    string? Name { get; }

    /// <summary>Gets the number of columns in the frame.</summary>
    int Count { get; }

    /// <summary>Gets the column at <paramref name="index"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside <c>[0, Count)</c>.</exception>
    IReadOnlySeries this[int index] { get; }

    /// <summary>Gets the column with the given <paramref name="name"/>, or <see langword="null"/> when no column has that name.</summary>
    IReadOnlySeries? this[string name] { get; }

    /// <summary>Returns an enumerable over the frame's columns as <see cref="IReadOnlySeries"/>.</summary>
    IEnumerable<IReadOnlySeries> GetReadOnlySeriesEnumerable();
}
