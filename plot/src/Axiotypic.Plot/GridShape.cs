// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Plot;

/// <summary>One entry per occupied cell, in the same order as the panels. No storage for trailing blanks.</summary>
internal sealed class GridShape(int rows, int columns, ImmutableArray<int> cells)
{
    public static GridShape Single { get; } = new(1, 1, [0]);

    public int Rows { get; } = rows;

    public int Columns { get; } = columns;

    public ImmutableArray<int> Cells { get; } = cells;

    public ImmutableArray<string> Keys { get; } = ImmutableArray.CreateRange(cells,
        cell => string.Create(CultureInfo.InvariantCulture, $"panel-{cell + 1}"));

    public int IndexOf(string panelKey)
    {
        ArgumentNullException.ThrowIfNull(panelKey);
        var index = Keys.IndexOf(panelKey);
        return index >= 0 ? index : throw new ArgumentException($"No panel has the key '{panelKey}'.", nameof(panelKey));
    }

    public static ArgumentException Ambiguous(string key) =>
        new($"Multiple panels have a layer with the key '{key}'. Supply a panel key as well.", nameof(key));
}
