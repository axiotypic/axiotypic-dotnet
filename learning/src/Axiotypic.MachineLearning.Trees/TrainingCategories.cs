// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>The categories of one column that a model saw in its training rows.</summary>
public sealed class TrainingCategories
{
    // What a lookup gives for a category that the training rows did not have. It differs from every bin and from Missing.
    internal const int New = 255;
    private const int TableLimit = 65_536;
    private readonly int[] _codes;
    private readonly byte[] _bins;
    private readonly byte[]? _table;

    private TrainingCategories(int column, int[] codes, byte[] bins)
    {
        Column = column;
        _codes = codes;
        _bins = bins;
        Codes = ImmutableCollectionsMarshal.AsImmutableArray(codes);
        PooledCodes = ImmutableCollectionsMarshal.AsImmutableArray(
            codes.Where((_, i) => bins[i] == BinnedColumn.Missing).ToArray());
        if (codes.Length > 0 && codes[^1] < TableLimit)
        {
            _table = new byte[codes[^1] + 1];
            Array.Fill(_table, (byte)New);
            for (var i = 0; i < codes.Length; i++)
            {
                _table[codes[i]] = bins[i];
            }
        }
    }

    /// <summary>Gets the position of the column among the features.</summary>
    public int Column { get; }

    /// <summary>Gets every category in the training rows, in increasing order. Any other category is new to the model.</summary>
    /// <remarks>With early stopping, the held-out rows do not count.</remarks>
    public IReadOnlyList<int> Codes { get; }

    /// <summary>Gets the categories that always go the same way as the missing values, because the column has too many.</summary>
    /// <remarks>A model can tell 254 categories of a column apart. If there are more, it keeps those with the most training rows,
    /// or the most weight. Among equals it keeps those that occur first in the rows.</remarks>
    public IReadOnlyList<int> PooledCodes { get; }

    // The number of bins in use. The categories that are not pooled have the bins from 0, in the order of their codes.
    internal int BinCount => Codes.Count - PooledCodes.Count;

    // Gives the bin of a category, Missing if it is pooled or New.
    internal int GetBin(int code)
    {
        if (_table is { } table)
        {
            return code < table.Length ? table[code] : New;
        }

        var index = Array.BinarySearch(_codes, code);
        return index >= 0 ? _bins[index] : New;
    }

    // The codes are not negative, apart from -1 for a missing one. This needs only one column at a time and no doubles, so that a
    // caller can supply a column of integers. Without weights every row counts once.
    internal static TrainingCategories Learn(int column, ReadOnlySpan<int> rows, ReadOnlySpan<double> weights)
    {
        var codes = FindDistinct(rows);
        var bins = new byte[codes.Length];
        if (codes.Length <= BinnedColumn.Missing)
        {
            for (var i = 0; i < bins.Length; i++)
            {
                bins[i] = (byte)i;
            }

            return new TrainingCategories(column, codes, bins);
        }

        // Break a tie by the first row and not by the code, because a code is only a name.
        var totals = new double[codes.Length];
        var first = new int[codes.Length];
        Array.Fill(first, -1);
        for (var row = 0; row < rows.Length; row++)
        {
            if (rows[row] >= 0)
            {
                var index = Array.BinarySearch(codes, rows[row]);
                totals[index] += weights.IsEmpty ? 1 : weights[row];
                first[index] = first[index] < 0 ? row : first[index];
            }
        }

        Array.Fill(bins, BinnedColumn.Missing);
        var kept = Enumerable.Range(0, codes.Length).OrderByDescending(i => totals[i]).ThenBy(i => first[i])
            .Take(BinnedColumn.Missing).Order();
        byte bin = 0;
        foreach (var index in kept)
        {
            bins[index] = bin++;
        }

        return new TrainingCategories(column, codes, bins);
    }

    // Avoid a hash table, because it is easy to choose numbers that share a hash code.
    private static int[] FindDistinct(ReadOnlySpan<int> rows)
    {
        var largest = -1;
        foreach (var code in rows)
        {
            largest = Math.Max(largest, code);
        }

        if (largest < Math.Max(TableLimit, rows.Length))
        {
            var seen = new bool[largest + 1];
            foreach (var code in rows)
            {
                if (code >= 0)
                {
                    seen[code] = true;
                }
            }

            return [.. Enumerable.Range(0, seen.Length).Where(code => seen[code])];
        }

        var sorted = rows.ToArray();
        Array.Sort(sorted);
        var count = 0;
        foreach (var code in sorted)
        {
            if (code >= 0 && (count == 0 || sorted[count - 1] != code))
            {
                sorted[count++] = code;
            }
        }

        return sorted[..count];
    }
}
