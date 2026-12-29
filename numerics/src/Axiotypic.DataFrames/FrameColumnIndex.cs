// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

// One operation owns this index. A second operation must see replacements and renames in a mutable frame.
internal sealed class FrameColumnIndex
{
    private readonly Dictionary<string, (int First, int? Second)> _positions;
    private readonly (string? Name, IReadOnlySeries Series)[] _columns;

    internal FrameColumnIndex(IReadOnlyDataFrame frame, string parameterName = "frame")
    {
        var count = GetColumnCount(frame, parameterName);
        _columns = new (string?, IReadOnlySeries)[count];
        _positions = new(count, StringComparer.Ordinal);
        int? length = null;
        for (var i = 0; i < count; i++)
        {
            var series = Read(frame, i, ref length, parameterName);
            var name = series.Name;
            _columns[i] = (name, series);
            if (name is not null && !_positions.TryAdd(name, (i, null)) && _positions[name] is { Second: null } found)
            {
                _positions[name] = (found.First, i);
                HasDuplicateNames = true;
            }
        }

        RowCount = length.GetValueOrDefault();
    }

    internal int Count => _columns.Length;
    internal int RowCount { get; }
    internal int NameCount => _positions.Count;
    internal IEnumerable<string> Names => _positions.Keys;
    internal bool HasDuplicateNames { get; }
    internal (string? Name, IReadOnlySeries Series) this[int index] => _columns[index];
    internal bool TryFind(string name, out (int First, int? Second) match) => _positions.TryGetValue(name, out match);

    internal FrameIssue? Find(ColumnRef field, out int position)
    {
        if (!TryFind(field.Name, out var match))
        {
            position = -1;
            return new(FrameIssueCode.Missing, field.Name, field.ItemType);
        }

        position = match.First;
        if (match.Second is not null)
        {
            return new(FrameIssueCode.Ambiguous, field.Name, field.ItemType, position, match.Second);
        }

        var series = _columns[position].Series;
        return series.ItemType == field.ItemType && field.Accepts(series)
            ? null
            : new(FrameIssueCode.WrongType, field.Name, field.ItemType, position, actualType: series.ItemType);
    }

    internal int Require(ColumnRef field, string parameterName)
    {
        if (Find(field, out var position) is { } issue)
        {
            throw new ArgumentException(issue.ToString(), parameterName);
        }

        return position;
    }

    internal IReadOnlySeries<T> Typed<T>(ColumnRef<T> field, string parameterName = "frame") where T : IEquatable<T> =>
        (IReadOnlySeries<T>)_columns[Require(field, parameterName)].Series;

    internal ReadOnlySpan<T> Values<T>(ColumnRef<T> field, string parameterName = "frame") where T : IEquatable<T> =>
        FrameSeries<T>.Values(Typed(field, parameterName), parameterName);

    internal static int GetColumnCount(IReadOnlyDataFrame frame, string parameterName = "frame")
    {
        var count = frame.Count;
        return count < 0 || count > Array.MaxLength
            ? throw new ArgumentException($"The frame reports an invalid column count of {count}.", parameterName)
            : count;
    }

    internal static IReadOnlySeries Read(IReadOnlyDataFrame frame, int index, ref int? length, string parameterName = "frame")
    {
        // DataFrame can share a caller's list. Even a built-in frame can contain a custom series.
        var series = frame[index];
        ArgumentNullException.ThrowIfNull(series, parameterName);
        var actual = series.Length;
        if (actual < 0)
        {
            throw new ArgumentException($"Column {index} has negative length {actual}.", parameterName);
        }

        length ??= actual;
        if (length != actual)
        {
            throw new ArgumentException($"Column {index} has length {actual}. Expected {length} rows.", parameterName);
        }

        var type = series.ItemType;
        if (type is null || !Series.TryGetDataType(type, out _))
        {
            throw new ArgumentException($"Column {index} has unsupported element type {type}.", parameterName);
        }

        return series;
    }
}
