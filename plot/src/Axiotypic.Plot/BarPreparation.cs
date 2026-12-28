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
        var sources = ImmutableArray.CreateBuilder<ImmutableArray<int>>();
        var omitted = ImmutableArray.CreateBuilder<int>();
        for (var row = 0; row < categories.Values.Length; row++)
        {
            if (categories.IsValid(row) && heights.IsValid(row))
            {
                sources.Add([row]);
            }
            else
            {
                omitted.Add(row);
            }
        }

        return new([
            KeepRows("category", categories, runs, sources.Count) with { IsCategory = true },
            KeepRows("height", heights, runs, sources.Count),
        ])
        {
            SourceRows = sources.DrainToImmutable(),
            OmittedRows = omitted.DrainToImmutable(),
        };
    }
}

/// <summary>The zero-based place of a series in each category, including those in which it has no bar.</summary>
internal readonly record struct BarGroup(int Index, int Count);
