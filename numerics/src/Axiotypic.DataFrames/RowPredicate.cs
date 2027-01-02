// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>A reusable condition on named, typed columns. It holds no frame data.</summary>
/// <remarks>Selection binds all columns before testing rows in order. Each row has a final result of
/// true, false or unknown. Only this result is subject to the unknown row policy. By default the first
/// unknown result throws <see cref="InvalidOperationException"/> with the zero-based row number.
/// Boolean conditions impose no policy. An exception from a test stops selection and propagates to the caller.</remarks>
public sealed class RowPredicate
{
    private readonly Func<PredicateColumns, Func<int, Trilean>> _bind;
    private readonly UnknownRowHandling? _unknown;

    internal RowPredicate(Func<PredicateColumns, Func<int, Trilean>> bind, UnknownRowHandling? unknown)
    {
        if (unknown.HasValue && !Enum.IsDefined(unknown.Value))
        {
            throw new ArgumentOutOfRangeException(nameof(unknown));
        }

        _bind = bind;
        _unknown = unknown;
    }

    /// <summary>Requires both conditions. A false left result skips the right test. False overrides unknown.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is null.</exception>
    /// <exception cref="ArgumentException">The conditions specify different unknown row policies.</exception>
    public RowPredicate And(RowPredicate other) => Combine(other, conjunction: true);

    /// <summary>Requires either condition. A true left result skips the right test. True overrides unknown.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is null.</exception>
    /// <exception cref="ArgumentException">The conditions specify different unknown row policies.</exception>
    public RowPredicate Or(RowPredicate other) => Combine(other, conjunction: false);

    /// <summary>Reverses true and false. Unknown stays unknown and keeps its policy.</summary>
    public RowPredicate Not() => new(columns =>
    {
        var test = _bind(columns);
        return i => !test(i);
    }, _unknown);

    internal RowSelection Select(FrameColumnIndex index)
    {
        var columns = new PredicateColumns(index);
        var test = _bind(columns);
        columns.Load();
        return RowSelection.Where(index.RowCount, test, _unknown ?? UnknownRowHandling.Reject);
    }

    private RowPredicate Combine(RowPredicate other, bool conjunction)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (_unknown.HasValue && other._unknown.HasValue && _unknown != other._unknown)
        {
            throw new ArgumentException("Both conditions must use the same unknown row policy.", nameof(other));
        }

        return new(columns =>
        {
            var left = _bind(columns);
            var right = other._bind(columns);
            return i =>
            {
                var value = left(i);
                if (conjunction)
                {
                    return value.IsFalse ? value : value & right(i);
                }

                return value.IsTrue ? value : value | right(i);
            };
        }, _unknown ?? other._unknown);
    }
}

// Bind every reference before asking even a custom series for its values.
internal sealed class PredicateColumns(FrameColumnIndex index)
{
    private Action? _load;

    internal Column<T> Bind<T>(ColumnRef<T> reference) where T : IEquatable<T>
    {
        var series = index.Typed(reference);
        if (series is ReadOnlySeries<T> readOnly)
        {
            return new(readOnly.AsReadOnlyMemory());
        }

        if (series is Series<T> mutable)
        {
            return new(mutable.AsMemory());
        }

        // A row test can capture memory but not a span. Only a custom series needs a copy.
        var column = new Column<T>(default);
        _load += () => column.Copy(series);
        return column;
    }

    internal void Load() => _load?.Invoke();

    internal sealed class Column<T>(ReadOnlyMemory<T> values) where T : IEquatable<T>
    {
        internal T this[int row] => values.Span[row];

        internal void Copy(IReadOnlySeries<T> series) => values = FrameSeries<T>.Values(series, "frame").ToArray();
    }
}
