// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Modeling.Tables;

/// <summary>One symbolic product of axis contrasts. The intercept is the empty product.</summary>
public sealed class ColumnRecipe
{
    internal ColumnRecipe(TableTerm term, int index, IReadOnlyList<TableCoding> coding)
    {
        Term = term;
        var levels = ImmutableArray.CreateBuilder<int>(term.Axes.Count);
        levels.Count = term.Axes.Count;
        // A term involving a singleton has width zero, so it never reaches this loop.
        for (var i = term.Axes.Count - 1; i >= 0; i--)
        {
            var width = term.Axes[i].LevelCount - 1;
            levels[i] = coding[term.AxisIndices[i]].LevelIndex(index % width);
            index /= width;
        }

        LevelIndices = levels.MoveToImmutable();
    }

    /// <summary>Gets the originating term, including its ordered axis indices and protection.</summary>
    public TableTerm Term { get; }

    /// <summary>Gets the position of the positive level for each factor, in term order.</summary>
    public IReadOnlyList<int> LevelIndices { get; }
}
