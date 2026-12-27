// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

// One operation owns this index. A second operation must see replacements and renames in a mutable frame.
internal sealed class FrameColumnIndex
{
    private readonly Dictionary<string, (int First, int? Second)> _positions;
    private readonly (string? Name, IReadOnlySeries Series)[] _columns;

    internal FrameColumnIndex(IReadOnlyDataFrame frame)
    {
        var count = frame.Count;
        _columns = new (string?, IReadOnlySeries)[count];
        _positions = new(count, StringComparer.Ordinal);
        int? length = null;
        for (var i = 0; i < count; i++)
        {
            var series = Read(frame, i, ref length);
            var name = series.Name;
            _columns[i] = (name, series);
            if (name is not null && !_positions.TryAdd(name, (i, null)) && _positions[name] is { Second: null } found)
            {
                _positions[name] = (found.First, i);
            }
        }
    }

    internal int Count => _columns.Length;
    internal int NameCount => _positions.Count;
    internal (string? Name, IReadOnlySeries Series) this[int index] => _columns[index];
    internal bool TryFind(string name, out (int First, int? Second) match) => _positions.TryGetValue(name, out match);

    internal static IReadOnlySeries Read(IReadOnlyDataFrame frame, int index, ref int? length)
    {
        var series = frame[index];
        if (frame is not (DataFrame or ReadOnlyDataFrame))
        {
            ArgumentNullException.ThrowIfNull(series, nameof(frame));
            var actual = series.Length;
            if (actual < 0)
            {
                throw new ArgumentException($"Column {index} has negative length {actual}.", nameof(frame));
            }

            length ??= actual;
            if (length != actual)
            {
                throw new ArgumentException($"Column {index} has length {actual}. Expected {length} rows.", nameof(frame));
            }

            if (!Series.TryGetDataType(series.ItemType, out _))
            {
                throw new ArgumentException($"Column {index} has unsupported element type {series.ItemType}.", nameof(frame));
            }
        }

        return series;
    }
}
