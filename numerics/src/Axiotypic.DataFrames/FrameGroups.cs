// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>Observed groups in first occurrence order, with input positions for each group.</summary>
/// <remarks>Groups borrow the bound series. Keep values and metadata stable while using the groups.</remarks>
public sealed partial class FrameGroups
{
    private readonly int[] _keys;
    private readonly string? _name;
    private readonly int[] _offsets;
    private readonly int[] _members;

    internal FrameGroups(FrameColumnIndex source, int[] keys, string? name)
    {
        Source = source;
        _keys = keys;
        _name = name;
        // A pivot with no identifier columns places all observations in a single row.
        var (ids, count) = keys.Length == 0
            ? (new int[source.RowCount], source.RowCount == 0 ? 0 : 1)
            : Codes(keys[0], null);
        int[]? next = null;
        for (int i = 1; i < keys.Length; i++)
        {
            // Refine the current groups by the next column without allocating a tuple of cells per row.
            (next, _) = Codes(keys[i], next);
            var pairs = new Dictionary<ulong, int>(PairComparer.Instance);
            for (int row = 0; row < ids.Length; row++)
            {
                var pair = ((ulong)(uint)ids[row] << 32) | (uint)next[row];
                if (!pairs.TryGetValue(pair, out int id))
                {
                    id = pairs.Count;
                    pairs.Add(pair, id);
                }

                ids[row] = id;
            }

            count = pairs.Count;
        }

        _offsets = new int[count + 1];
        foreach (int id in ids)
        {
            _offsets[id]++;
        }

        // Convert counts to exclusive ends, then fill backwards to leave starts and preserve input order.
        int end = 0;
        for (int id = 0; id < count; id++)
        {
            MaxSize = Math.Max(MaxSize, _offsets[id]);
            end += _offsets[id];
            _offsets[id] = end;
        }

        _offsets[count] = end;
        _members = new int[ids.Length];
        for (int row = ids.Length - 1; row >= 0; row--)
        {
            _members[--_offsets[ids[row]]] = row;
        }

        (int[] Codes, int Count) Codes(int position, int[]? buffer)
        {
            var series = source[position].Series;
            return Series.OperationsFor(series).GroupCodes(series, buffer);
        }
    }

    internal FrameColumnIndex Source { get; }
    internal int MaxSize { get; }

    /// <summary>Gets the number of observed keys. Unused categories do not create groups.</summary>
    public int Count => _offsets.Length - 1;

    /// <summary>Gets whether any key occurs more than once.</summary>
    public bool HasDuplicates => MaxSize > 1;

    /// <summary>Returns the original row positions of a zero-based group in input order.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The group index is negative or at least <see cref="Count"/>.</exception>
    public RowSelection Members(int group)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(group);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(group, Count);
        return RowSelection.Create(Source.RowCount, Positions(group));
    }

    /// <summary>Returns all rows with a repeated key, including the first occurrence, in input order.</summary>
    public RowSelection DuplicateRows()
    {
        var mask = new bool[Source.RowCount];
        for (int group = 0; group < Count; group++)
        {
            var positions = Positions(group);
            if (positions.Length > 1)
            {
                foreach (int row in positions)
                {
                    mask[row] = true;
                }
            }
        }

        return RowSelection.FromMask(mask);
    }

    internal ReadOnlySpan<int> Positions(int group) =>
        _members.AsSpan(_offsets[group], _offsets[group + 1] - _offsets[group]);

    internal int[] Representatives(DuplicateRetention keep)
    {
        var result = new int[Count];
        for (int i = 0; i < result.Length; i++)
        {
            var positions = Positions(i);
            result[i] = keep == DuplicateRetention.First ? positions[0] : positions[^1];
        }

        return result;
    }

    /// <summary>Copies one key per group followed by the summaries in the requested order.</summary>
    /// <remarks>Uses the spelling of the first occurrence. Preserves key categories, unused levels and labels.</remarks>
    /// <exception cref="ArgumentException">An output name repeats or a column reference does not match.</exception>
    /// <exception cref="InvalidOperationException">A numeric summary references a categorical column,
    /// an extremum requires an order that the categories lack, or a result cannot store a missing value.</exception>
    /// <exception cref="OverflowException">A checked conversion or calculation overflows.</exception>
    public ReadOnlyDataFrame Summarize(params GroupSummary[] summaries)
    {
        ArgumentNullException.ThrowIfNull(summaries);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (int key in _keys)
        {
            names.Add(Source[key].Name!);
        }

        foreach (var summary in summaries)
        {
            ArgumentNullException.ThrowIfNull(summary, nameof(summaries));
            if (!names.Add(summary.Name))
            {
                throw new ArgumentException(
                    $"Repeated output name '{MessageText.Describe(summary.Name)}'.", nameof(summaries));
            }
        }

        var columns = new List<ReadOnlySeries>(_keys.Length + summaries.Length);
        var first = Representatives(DuplicateRetention.First);
        foreach (int key in _keys)
        {
            var series = Source[key].Series;
            columns.Add(Series.OperationsFor(series).Copy(series, first, snapshot: false));
        }

        foreach (var summary in summaries)
        {
            columns.Add(summary.Evaluate(this, summary.Name));
        }

        return new(ReadOnlyListCollection.CreateUnsafe(columns), _name);
    }

    // Data can choose pairs of codes that share a HashCode, whatever its seed is. SeededEqualityComparer would do, but
    // it covers every element type in one method, which is slow until the JIT optimizes it.
    private sealed class PairComparer : IEqualityComparer<ulong>
    {
        public static readonly PairComparer Instance = new();

        public bool Equals(ulong x, ulong y) => x == y;

        public int GetHashCode(ulong pair) => SeededHash.Compute(pair);
    }
}
