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
    private const int TableLimit = 65_536;
    private const int ScanLimit = 16;
    private const int ProbeLimit = 16;
    private readonly int[] _codes;
    private readonly byte[] _bins;
    private readonly byte[]? _table;
    private readonly int[]? _slots;
    private readonly int _shift;

    private TrainingCategories(int column, int[] codes, byte[] bins, int tableLimit)
    {
        Column = column;
        _codes = codes;
        _bins = bins;
        Codes = ImmutableCollectionsMarshal.AsImmutableArray(codes);
        PooledCodes = codes.Length <= BinnedColumn.Missing ? [] : ImmutableCollectionsMarshal.AsImmutableArray(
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
        else if (codes.Length > ScanLimit && codes[^1] < TableLimit)
        {
            // Between two and four slots per code, within the same 16-byte budget per training row.
            _shift = int.LeadingZeroCount(codes.Length) - 1;
            _slots = BuildIndex(codes, bins, _shift);
        }
    }

    /// <summary>Gets the zero-based position of the feature in the original matrix.</summary>
    public int Column { get; }

    /// <summary>Gets all distinct nonmissing training codes in increasing order, including <see cref="PooledCodes"/>.</summary>
    /// <remarks>The list excludes held-out rows and rows with zero training weight. It is learned before
    /// individual boosted trees sample their rows. If the model comes from a <see cref="BinnedTable"/> and the column has more
    /// than 254 codes, the list instead has the codes of every row in the table.</remarks>
    public IReadOnlyList<int> Codes { get; }

    /// <summary>Gets the known codes that always follow the missing direction because the column has more than 254 codes.</summary>
    /// <remarks>The model keeps the 254 codes with the highest row counts or total training weights.
    /// Earlier first appearances win ties. Pooled codes are still known, so they do not contribute to
    /// <see cref="NewCategoryCounts"/>. This limit applies to the whole fit, independently of
    /// <see cref="CategoryColumns.MinRows"/> at each node.</remarks>
    public IReadOnlyList<int> PooledCodes { get; }

    // The positions in Codes of the codes with a bin of their own. A code's place in this list is its bin.
    internal int[] KeptPositions => [.. Enumerable.Range(0, _codes.Length).Where(i => _bins[i] != BinnedColumn.Missing)];

    // A checked value always maps to one of the 256 positions in a split's category set.
    internal int Encode(double value) => double.IsNaN(value) ? BinnedColumn.Missing : GetBin((int)value);

    // Keep direct table access small enough to inline.
    internal int GetBin(int code)
    {
        if (_table is { } table)
        {
            return code < table.Length ? table[code] : New;
        }

        return FindBin(code);
    }

    private int FindBin(int code)
    {
        if (_codes.Length <= ScanLimit)
        {
            // No pooling, so a code's position is its bin.
            var bin = _codes.AsSpan().IndexOf(code);
            return bin >= 0 ? bin : New;
        }

        if (_slots is { } slots)
        {
            var slot = FirstSlot(code, _shift);
            for (var probe = 0; probe < ProbeLimit; probe++)
            {
                var entry = slots[slot];
                if (entry == 0)
                {
                    break;
                }

                if ((entry >> 8) == code)
                {
                    return (entry & 255) - 1;
                }

                slot = (slot + 1) & (slots.Length - 1);
            }

            return New;
        }

        var index = Array.BinarySearch(_codes, code);
        return index >= 0 ? _bins[index] : New;
    }

    // A 16-bit code and its bin plus one fit in one positive int. Zero marks an unused slot.
    // Fall back to the sorted codes if a cluster would make insertion or lookup expensive.
    private static int[]? BuildIndex(int[] codes, byte[] bins, int shift)
    {
        var slots = new int[1 << (32 - shift)];
        for (var i = 0; i < codes.Length; i++)
        {
            var slot = FirstSlot(codes[i], shift);
            var probes = 1;
            while (slots[slot] != 0)
            {
                if (probes++ == ProbeLimit)
                {
                    return null;
                }

                slot = (slot + 1) & (slots.Length - 1);
            }

            slots[slot] = (codes[i] << 8) + bins[i] + 1;
        }

        return slots;
    }

    // Multiplicative hashing with floor(2^32 / golden ratio). See Knuth, The Art of Computer Programming,
    // vol. 3, section 6.4, https://www-cs-faculty.stanford.edu/~knuth/taocp.html.
    private static int FirstSlot(int code, int shift) => (int)(unchecked((uint)code * 2_654_435_769u) >> shift);

    // Rebuilds what a fit learned. The codes are increasing and not negative, and so are the positions of the kept ones.
    // The table gets no more than 16 bytes per code, so a short list with a large code cannot use much memory.
    internal static TrainingCategories Restore(int column, int[] codes, ReadOnlySpan<int> keptPositions)
    {
        var bins = new byte[codes.Length];
        Array.Fill(bins, BinnedColumn.Missing);
        for (var bin = 0; bin < keptPositions.Length; bin++)
        {
            bins[keptPositions[bin]] = (byte)bin;
        }

        return new TrainingCategories(column, codes, bins, (int)Math.Min(TableLimit, 16L * codes.Length));
    }

    // Leaves out the categories that none of the given number of rows has. Every code has a bin of its own, and the remaining
    // codes get the bins that Learn would give them.
    internal TrainingCategories Restrict(ReadOnlySpan<bool> found, int rows)
    {
        var codes = new List<int>();
        for (var i = 0; i < _codes.Length; i++)
        {
            if (found[i])
            {
                codes.Add(_codes[i]);
            }
        }

        return new TrainingCategories(Column, [.. codes], [.. Enumerable.Range(0, codes.Count).Select(bin => (byte)bin)],
            (int)Math.Min(TableLimit, 16L * rows));
    }

    // The codes are not negative, apart from -1 for a missing one. This needs only one column at a time and no doubles, so that a
    // caller can supply a column of integers. Without weights every row counts once.
    internal static TrainingCategories Learn(int column, ReadOnlySpan<int> rows, ReadOnlySpan<double> weights,
        CancellationToken cancellationToken)
    {
        // For sparse codes, sorting a short column costs less than clearing and scanning a large table.
        // Allow up to two doubles per row for each byte table and cap the retained table at 64 KiB.
        var tableLimit = (int)Math.Min(TableLimit, 16L * rows.Length);
        var codes = FindDistinct(rows, tableLimit, cancellationToken);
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
            if (row % BinnedColumn.CancellationBlock == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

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
                if (row % BinnedColumn.CancellationBlock == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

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

        cancellationToken.ThrowIfCancellationRequested();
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
    private static int[] FindDistinct(ReadOnlySpan<int> rows, int tableLimit, CancellationToken cancellationToken)
    {
        var largest = -1;
        for (var row = 0; row < rows.Length; row++)
        {
            if (row % BinnedColumn.CancellationBlock == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            largest = Math.Max(largest, rows[row]);
        }

        if (largest < Math.Max(tableLimit, rows.Length))
        {
            var seen = new bool[largest + 1];
            for (var row = 0; row < rows.Length; row++)
            {
                if (row % BinnedColumn.CancellationBlock == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                if (rows[row] >= 0)
                {
                    seen[rows[row]] = true;
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            return [.. Enumerable.Range(0, seen.Length).Where(code => seen[code])];
        }

        var sorted = rows.ToArray();
        Array.Sort(sorted);
        cancellationToken.ThrowIfCancellationRequested();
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
