// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Records which category codes occurred in one feature column during fitting.</summary>
/// <remarks>Codes identify values in the original feature matrix. Keep the mapping from labels to
/// codes separately if you used <see cref="CategoryCodes.Encode"/>.</remarks>
public sealed class TrainingCategories
{
    // What a lookup gives for a category that the training rows did not have. It differs from every bin and from Missing.
    internal const int New = 255;
    private readonly int[] _codes;
    private readonly byte[] _bins;
    private readonly byte[]? _table;

    private TrainingCategories(int column, int[] codes, byte[] bins, int tableLimit)
    {
        Column = column;
        _codes = codes;
        _bins = bins;
        Codes = ImmutableCollectionsMarshal.AsImmutableArray(codes);
        PooledCodes = ImmutableCollectionsMarshal.AsImmutableArray(
            codes.Where((_, i) => bins[i] == BinnedColumn.Missing).ToArray());
        if (codes.Length > 0 && codes[^1] < tableLimit)
        {
            _table = new byte[codes[^1] + 1];
            Array.Fill(_table, (byte)New);
            for (var i = 0; i < codes.Length; i++)
            {
                _table[codes[i]] = bins[i];
            }
        }
    }

    /// <summary>Gets the zero-based position of the feature in the original matrix.</summary>
    public int Column { get; }

    /// <summary>Gets all distinct nonmissing training codes in increasing order, including <see cref="PooledCodes"/>.</summary>
    /// <remarks>The list excludes held-out rows and rows with zero training weight. It is learned before
    /// individual boosted trees sample their rows.</remarks>
    public IReadOnlyList<int> Codes { get; }

    /// <summary>Gets the known codes that always follow the missing direction because the column has more than 254 codes.</summary>
    /// <remarks>The model keeps the 254 codes with the highest row counts or total training weights.
    /// Earlier first appearances win ties. Pooled codes are still known, so they do not contribute to
    /// <see cref="NewCategoryCounts"/>. This limit applies to the whole fit, independently of
    /// <see cref="CategoryColumns.MinRows"/> at each node.</remarks>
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

        var index = _codes.Length <= 16 ? _codes.AsSpan().IndexOf(code) : Array.BinarySearch(_codes, code);
        return index >= 0 ? _bins[index] : New;
    }

    // The codes are not negative, apart from -1 for a missing one. This needs only one column at a time and no doubles, so that a
    // caller can supply a column of integers. Without weights every row counts once.
    internal static TrainingCategories Learn(int column, ReadOnlySpan<int> rows, ReadOnlySpan<double> weights)
    {
        // For sparse codes, sorting a short column costs less than clearing and scanning a large table.
        // Allow up to two doubles per row for each byte table and cap the retained table at 64 KiB.
        var tableLimit = (int)Math.Min(65_536, 16L * rows.Length);
        var codes = FindDistinct(rows, tableLimit);
        var bins = new byte[codes.Length];
        if (codes.Length <= BinnedColumn.Missing)
        {
            for (var i = 0; i < bins.Length; i++)
            {
                bins[i] = (byte)i;
            }

            return new TrainingCategories(column, codes, bins, tableLimit);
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

        var ranked = Enumerable.Range(0, codes.Length).OrderByDescending(i => totals[i]);
        if (totals.AsSpan().Contains(double.PositiveInfinity))
        {
            // Recount only the overflowing totals. Scaling every category could lose the distinction
            // between tiny weights. A column has fewer than 2^31 rows, so this leaves room for their sum.
            var scaled = new double[codes.Length];
            for (var row = 0; row < rows.Length; row++)
            {
                if (rows[row] >= 0)
                {
                    var index = Array.BinarySearch(codes, rows[row]);
                    if (double.IsPositiveInfinity(totals[index]))
                    {
                        scaled[index] += Math.ScaleB(weights[row], -31);
                    }
                }
            }

            ranked = ranked.ThenByDescending(i => scaled[i]);
        }

        Array.Fill(bins, BinnedColumn.Missing);
        var kept = ranked.ThenBy(i => first[i]).Take(BinnedColumn.Missing).Order();
        byte bin = 0;
        foreach (var index in kept)
        {
            bins[index] = bin++;
        }

        return new TrainingCategories(column, codes, bins, tableLimit);
    }

    // Avoid a hash table, because it is easy to choose numbers that share a hash code.
    private static int[] FindDistinct(ReadOnlySpan<int> rows, int tableLimit)
    {
        var largest = -1;
        foreach (var code in rows)
        {
            largest = Math.Max(largest, code);
        }

        if (largest < Math.Max(tableLimit, rows.Length))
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
