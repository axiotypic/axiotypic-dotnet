// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>One entry per occupied cell, in the same order as the panels. No storage for trailing blanks.</summary>
internal sealed class GridShape(int rows, int columns, ImmutableArray<int> cells, GridSharing sharing = default)
{
    public static GridShape Single { get; } = new(1, 1, [0]);

    /// <summary>Gets the shape of a figure that holds a surface, which is not in any cell.</summary>
    public static GridShape Empty { get; } = new(1, 1, []);

    public int Rows { get; } = rows;

    public int Columns { get; } = columns;

    public ImmutableArray<int> Cells { get; } = cells;

    public GridSharing Sharing { get; } = sharing;

    public IEnumerable<IGrouping<int, int>> Groups(AxisSharing scope) =>
        Enumerable.Range(0, Cells.Length).GroupBy(i => scope switch
        {
            AxisSharing.Grid => 0,
            AxisSharing.Row => Cells[i] / Columns,
            AxisSharing.Column => Cells[i] % Columns,
            _ => i,
        });

    public ImmutableArray<string> Keys { get; } = ImmutableArray.CreateRange(cells,
        cell => string.Create(CultureInfo.InvariantCulture, $"panel-{cell + 1}"));

    public int IndexOf(string panelKey)
    {
        ArgumentNullException.ThrowIfNull(panelKey);
        var index = Keys.IndexOf(panelKey);
        return index >= 0 ? index : throw new ArgumentException($"No panel has the key '{MessageText.Describe(panelKey)}'.", nameof(panelKey));
    }

    public static ArgumentException Ambiguous(string key) =>
        new($"Multiple panels have a layer with the key '{MessageText.Describe(key)}'. Supply a panel key as well.", nameof(key));
}

internal readonly record struct GridSharing(AxisSharing X, AxisSharing Y, bool Legend, bool Colors);
