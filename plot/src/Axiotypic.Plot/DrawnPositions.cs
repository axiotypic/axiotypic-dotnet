// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>Remembers where the rows of a layer went, to find different values that share a position.</summary>
internal sealed class DrawnPositions
{
    private readonly PreparedLayer _layer;

    // Arrays of the full size take less memory than lists that grow, even when most rows are outside the limits.
    private readonly int[] _rows;
    private readonly double[] _x;
    private readonly double[] _y;
    private int _count;

    public DrawnPositions(PreparedLayer layer)
    {
        _layer = layer;
        var length = layer.Runs.Sum(static run => run.Length);
        (_rows, _x, _y) = (new int[length], new double[length], new double[length]);
    }

    /// <summary>Adds a row that is drawn. Add each one once.</summary>
    public void Add(int row, PointD position)
    {
        (_rows[_count], _x[_count], _y[_count]) = (row, position.X, position.Y);
        _count++;
    }

    /// <summary>Reports each channel of the layer in which different values share a position. Call it once, after the last row.</summary>
    public void FindLosses(PreparedPanel panel, ImmutableArray<PlotDiagnostic>.Builder losses)
    {
        // Preparation puts x first and y second. Finding them changes the order of the rows, so the first channel needs a copy.
        FindLosses(panel, _layer.Channels[0], _x.AsSpan(0, _count), _rows.AsSpan(0, _count).ToArray(), losses);
        FindLosses(panel, _layer.Channels[1], _y.AsSpan(0, _count), _rows.AsSpan(0, _count), losses);
    }

    private void FindLosses(
        PreparedPanel panel,
        PreparedColumn column,
        Span<double> sorted,
        Span<int> rows,
        ImmutableArray<PlotDiagnostic>.Builder losses)
    {
        if (AreAllDifferent(sorted))
        {
            return;
        }

        // Sort rather than hash, because it is easy to choose numbers that share a hash code.
        sorted.Sort(rows);
        var count = 0;
        (int Earlier, int Later) first = (0, int.MaxValue);
        for (int start = 0, end; start < sorted.Length; start = end)
        {
            for (end = start + 1; end < sorted.Length && sorted[end] == sorted[start]; end++)
            {
            }

            if (end - start > 1 && FindOther(rows[start..end], column) is { } found)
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
        var isFit = _layer.Source is FitSource;
        var subject = isFit
            ? $"The two ends of layer '{Preparation.Shorten(_layer.Key)}'"
            : string.Create(
                CultureInfo.InvariantCulture, $"Rows {first.Earlier} and {first.Later} of layer '{Preparation.Shorten(_layer.Key)}'");
        var (one, other) = (Describe(column, first.Earlier), Describe(column, first.Later));
        var others = count == 1 ? "" : string.Create(CultureInfo.InvariantCulture, $" This happens at {count} positions.");
        losses.Add(new(
            PlotDiagnosticCode.PrecisionLoss,
            $"{subject} have the values {one} and {other} in the {column.Name} channel. The difference is too small to show on this " +
            $"{column.Name} axis, so they share a position.{others}",
            panel.Key,
            _layer.Key,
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
        foreach (var row in rows[1..])
        {
            if (!AreEqual(column, rows[0], row))
            {
                return (rows[0], row);
            }
        }

        return null;
    }

    // Positions that only go up or only go down are the usual case for one axis, and need no sort.
    private static bool AreAllDifferent(ReadOnlySpan<double> positions)
    {
        var (rises, falls) = (true, true);
        for (var i = 1; i < positions.Length && (rises || falls); i++)
        {
            rises &= positions[i] > positions[i - 1];
            falls &= positions[i] < positions[i - 1];
        }

        return rises || falls;
    }

    private static bool AreEqual(PreparedColumn column, int first, int second)
    {
        // Two numbers with the same kind of short form are equal when the forms are. Exact numbers are far slower to make.
        var (one, other) = (column.ReadShort(first), column.ReadShort(second));
        return one.Double is { } oneDouble && other.Double is { } otherDouble ? oneDouble == otherDouble
            : one.Trillionths is { } oneCount && other.Trillionths is { } otherCount ? oneCount == otherCount
            : column.ReadExact(first) == column.ReadExact(second);
    }
}
