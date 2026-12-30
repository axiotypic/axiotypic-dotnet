// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    private void GroupBars()
    {
        // Series colors can be shared between panels. Places depend only on bar layers in this panel.
        var count = _layers.Count(layer => layer.Kind == MarkKind.Bars);
        var index = 0;
        _layers = ImmutableArray.CreateRange(_layers, layer => layer.Kind == MarkKind.Bars
            ? layer with { Group = new(index++, count) }
            : layer);
    }

    private static PreparedTable BarTable<T, THeight>(Column<T> categories, Column<THeight> heights, ImmutableArray<RowRun> runs)
        where T : notnull
        where THeight : notnull
    {
        var rows = new CompleteRows(runs, categories.Values.Length);
        return new([
            rows.Keep("category", categories) with { IsCategory = true },
            rows.Keep("height", heights),
        ], rows);
    }
}

/// <summary>The zero-based place of a series in each category, including those in which it has no bar.</summary>
internal readonly record struct BarGroup(int Index, int Count);
