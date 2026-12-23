// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>The exact values behind a statistic that a layer draws. Get one from <see cref="PreparedFigure.Table"/>.</summary>
/// <remarks>The table of a fitted line has one row, with the intercept and the slope.</remarks>
public sealed class PreparedTable
{
    internal PreparedTable(ImmutableArray<PreparedColumn> columns)
    {
        Columns = columns;
    }

    /// <summary>Gets the columns. They have equal lengths.</summary>
    internal ImmutableArray<PreparedColumn> Columns { get; }
}
