// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>Remembers where the rows of a layer went, to find different values that share a position.</summary>
internal sealed class DrawnPositions
{
    private readonly List<int> _rows = [];
    private readonly List<double> _x = [];
    private readonly List<double> _y = [];

    public void Add(int row, PointD position)
    {
        _rows.Add(row);
        _x.Add(position.X);
        _y.Add(position.Y);
    }

    /// <summary>Reports each channel of the layer in which different values share a position.</summary>
    public void FindLosses(PreparedPanel panel, PreparedLayer layer, ImmutableArray<PlotDiagnostic>.Builder losses)
    {
        // Preparation puts x first and y second.
        FindLosses(panel, layer, layer.Channels[0], _x, losses);
        FindLosses(panel, layer, layer.Channels[1], _y, losses);
    }

    private void FindLosses(
        PreparedPanel panel,
        PreparedLayer layer,
        PreparedColumn column,
        List<double> positions,
        ImmutableArray<PlotDiagnostic>.Builder losses)
    {
        // Sort rather than hash, because it is easy to choose numbers that share a hash code.
        var sorted = positions.ToArray();
        var rows = _rows.ToArray();
        Array.Sort(sorted, rows);
        var count = 0;
        (int Earlier, int Later) first = (0, int.MaxValue);
        for (int start = 0, end; start < sorted.Length; start = end)
        {
            for (end = start + 1; end < sorted.Length && sorted[end] == sorted[start]; end++)
            {
            }

            if (end - start > 1 && FindOther(rows.AsSpan(start, end - start), column) is { } found)
            {
                count++;
                first = found.Later < first.Later ? found : first;
            }
        }

        if (count == 0)
        {
            return;
        }

        // A fit has no rows of its own to name.
        var isFit = layer.Source is FitSource;
        var subject = isFit
            ? $"The two ends of layer '{Preparation.Shorten(layer.Key)}'"
            : string.Create(
                CultureInfo.InvariantCulture, $"Rows {first.Earlier} and {first.Later} of layer '{Preparation.Shorten(layer.Key)}'");
        var (one, other) = (Describe(column, first.Earlier), Describe(column, first.Later));
        var others = count == 1 ? "" : string.Create(CultureInfo.InvariantCulture, $" This happens at {count} positions.");
        losses.Add(new(
            PlotDiagnosticCode.PrecisionLoss,
            $"{subject} have the values {one} and {other} in the {column.Name} channel. The difference is too small to show on this " +
            $"{column.Name} axis, so they share a position.{others}",
            panel.Key,
            layer.Key,
            column.Name,
            isFit ? null : first.Later));
    }

    // An integer can have any number of digits.
    private static string Describe(PreparedColumn column, int row)
    {
        return Preparation.Shorten(column.Describe(row));
    }

    /// <summary>Finds the first of some rows, and the next one with another value. Returns null when all values are equal.</summary>
    private static (int Earlier, int Later)? FindOther(Span<int> rows, PreparedColumn column)
    {
        // The rows of one position are in no particular order after the sort.
        rows.Sort();
        var value = column.ReadExact(rows[0]);
        foreach (var row in rows[1..])
        {
            if (column.ReadExact(row) != value)
            {
                return (rows[0], row);
            }
        }

        return null;
    }
}
