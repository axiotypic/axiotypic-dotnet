// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    public PreparedLayer HeatMap<TX, TY, T>(Layer layer, HeatMapData<TX, TY, T> data)
        where TX : notnull
        where TY : notnull
        where T : notnull
    {
        var name = layer.Key!;
        var earlier = faults.Count;
        _y.StartAtTop();
        var runs = data.IsMatrix ? WholeOf(data.Values.Values.Length) : FindRuns(data.X, data.Y);
        var (use, across, down) = data.IsMatrix
            ? (CategoryUse.Labels, WholeOf(data.X.Values.Length), WholeOf(data.Y.Values.Length))
            : (CategoryUse.Cells, runs, runs);
        var (columnOf, columns) = _x.Categorize(name, data.X, across, use);
        var (rowOf, rows) = _y.Categorize(name, data.Y, down, use);

        // Read the numbers at their original rows, so that a problem names the caller's row.
        _ = _colors.Bind(name, RowValues.Create(data.Values), runs);
        if ((long)columns.Length * rows.Length > HeatMapSource.MostCells)
        {
            Report(string.Create(
                CultureInfo.InvariantCulture,
                $"Layer '{MessageText.Describe(name)}' has {columns.Length} columns and {rows.Length} rows. A heat map can have {HeatMapSource.MostCells} cells."));
        }

        if (faults.Count > earlier)
        {
            return new(name, MarkKind.HeatMap, layer.Title, [], [], new HeatMapSource(0, 0, null), null);
        }

        var count = columns.Length * rows.Length;
        var source = data.IsMatrix ? null : FindCells();
        var values = source is null ? data.Values : Arrange(source);
        ImmutableArray<RowRun> cells = WholeOf(count);
        return new(
            name,
            MarkKind.HeatMap,
            layer.Title,
            [Places("x", columns.Length), Places("y", rows.Length)],
            cells,
            new HeatMapSource(columns.Length, rows.Length, source),
            new(
                [
                    new PreparedColumn<TX>("x", Repeat(data.X, columns, cell => cell % columns.Length)) { IsCategory = true },
                    new PreparedColumn<TY>("y", Repeat(data.Y, rows, cell => cell / columns.Length)) { IsCategory = true },
                    new PreparedColumn<T>(HeatMapSource.Value, values),
                ],
                () => [.. Enumerable.Range(0, count).Select(cell => FindRows(source, cell))],
                data.IsMatrix ? [] : new CompleteRows(runs, data.X.Values.Length).Omitted(cancellation)))
        {
            Colors = new(new PreparedColumn<T>(ColorPreparation.Channel, values)),
        };

        static ImmutableArray<RowRun> WholeOf(int length) => length == 0 ? [] : [new(0, length)];

        static ImmutableArray<int> FindRows(int[]? source, int cell) =>
            source is null ? [cell] : source[cell] < 0 ? [] : [source[cell]];

        static PreparedColumn<int> Places(string channel, int count) =>
            new(channel, Column.Share(ImmutableCollectionsMarshal.AsImmutableArray(Enumerable.Range(0, count).ToArray())));

        Column<TLabel> Repeat<TLabel>(Column<TLabel> labels, ImmutableArray<TLabel> keys, Func<int, int> place)
            where TLabel : notnull
        {
            var repeated = new TLabel[count];
            for (var cell = 0; cell < count; cell++)
            {
                cancellation.Check();
                repeated[cell] = keys[place(cell)];
            }

            return labels.WithValues(ImmutableCollectionsMarshal.AsImmutableArray(repeated));
        }

        // Finds the caller's row for each cell, or -1.
        int[] FindCells()
        {
            var source = new int[count];
            source.AsSpan().Fill(-1);
            foreach (var run in runs)
            {
                for (var row = run.Start; row < run.Start + run.Length; row++)
                {
                    cancellation.Check();
                    ref var first = ref source[(rowOf[row] * columns.Length) + columnOf[row]];
                    if (first >= 0)
                    {
                        Report(
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"Rows {first} and {row} of layer '{MessageText.Describe(name)}' have the same labels. Give one number per cell."),
                            row);
                        continue;
                    }

                    first = row;
                }
            }

            return source;
        }

        Column<T> Arrange(int[] source)
        {
            var arranged = new T[count];
            var present = new bool[count];
            for (var cell = 0; cell < count; cell++)
            {
                cancellation.Check();
                if (source[cell] is >= 0 and var row)
                {
                    arranged[cell] = data.Values.Values[row];
                    present[cell] = data.Values.IsValid(row);
                }
            }

            return data.Values.WithValues(ImmutableCollectionsMarshal.AsImmutableArray(arranged), present);
        }

        void Report(string message, int? row = null)
        {
            faults.Add(new(PlotDiagnosticCode.InvalidData, message, key, name, row: row));
        }
    }
}

/// <summary>The cells of a heat map. They are numbered from zero along the first row, then the second and so on.</summary>
/// <param name="Columns">The number of columns.</param>
/// <param name="Rows">The number of rows.</param>
/// <param name="SourceRows">The caller's row for each cell, or -1 for a cell that the data leaves out. It is null for a matrix.</param>
internal sealed record HeatMapSource(int Columns, int Rows, int[]? SourceRows) : SourceMap
{
    /// <summary>The name of the column with the numbers.</summary>
    public const string Value = "value";

    /// <summary>The most cells that a heat map can have.</summary>
    /// <remarks>
    /// A few thousand rows can name millions of pairs, so this also limits the work that small data can ask for. An axis shows each
    /// label, so a figure with more cells would not fit on any usual page.
    /// </remarks>
    public const int MostCells = 1 << 20;

    /// <summary>Finds the caller's row, or returns null for a cell that the data leaves out.</summary>
    public int? FindRow(int cell) => SourceRows is null ? cell : SourceRows[cell] is >= 0 and var row ? row : null;
}
