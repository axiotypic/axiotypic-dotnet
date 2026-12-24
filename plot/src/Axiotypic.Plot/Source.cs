// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

// The methods of this class have the same name as the class of factories.
using Columns = Axiotypic.Plot.Column;

namespace Axiotypic.Plot;

/// <summary>Reads typed columns from a data frame. Make one with <see cref="FromFrame"/>.</summary>
/// <remarks>
/// <para>
/// A source remembers the columns that the frame has, and their names, when the source is made. It copies the values of a
/// column the first time that a caller asks for it, and returns the same copy after that.
/// </para>
/// <para>
/// A value that changes before that first call shows in the figure. A value that changes after it does not. So do not change
/// the frame until you have asked for every column that you need.
/// </para>
/// <para>Threads can share a source.</para>
/// </remarks>
public sealed class Source
{
    // Enough to spot a name that is spelled wrong. A frame can have thousands of columns.
    private const int MaxNamesShown = 10;

    private readonly Entry[] _entries;

    // The first two columns that have each name, so that reading every column of a wide frame by name does not search it each time.
    // The second is null when only one column has the name.
    private readonly Dictionary<string, (int First, int? Second)> _positions;
    private readonly Lock _lock = new();

    private Source(Entry[] entries)
    {
        _entries = entries;
        _positions = new(entries.Length, StringComparer.Ordinal);
        for (var i = 0; i < entries.Length; i++)
        {
            if (entries[i].Name is { } name && !_positions.TryAdd(name, (i, null)) && _positions[name] is { Second: null } found)
            {
                _positions[name] = found with { Second = i };
            }
        }
    }

    /// <summary>Makes a source from the columns that a frame has now. It copies no values yet.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> is null.</exception>
    public static Source FromFrame(IReadOnlyDataFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return new([.. frame.GetReadOnlySeriesEnumerable().Select(series => new Entry(series.Name, series))]);
    }

    /// <summary>Returns the column that has a name, with its categories and value labels.</summary>
    /// <remarks>An axis with no title takes the name of its column.</remarks>
    /// <typeparam name="T">The type that the frame stores the values in. Nothing is converted.</typeparam>
    /// <param name="name">The name. Names that differ only in case are different.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// No column has the name, or several do, or the column holds another type. It is also thrown when
    /// <see cref="Columns.FromSeries{T}"/> rejects the categories.
    /// </exception>
    public Column<T> Column<T>(string name)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!_positions.TryGetValue(name, out var found))
        {
            throw new ArgumentException(
                $"The frame has no column with the name '{Preparation.Shorten(name)}'. {DescribeNames()}", nameof(name));
        }

        return found.Second is not { } second
            ? Read<T>(found.First, nameof(name))
            : throw new ArgumentException(
                $"Columns {found.First} and {second} of the frame both have the name '{Preparation.Shorten(name)}'. " +
                "Ask for one of them by its position.",
                nameof(name));
    }

    /// <summary>Returns the column at a position, with its name, categories and value labels.</summary>
    /// <remarks>Use this when columns share a name or have none.</remarks>
    /// <typeparam name="T">The type that the frame stores the values in. Nothing is converted.</typeparam>
    /// <param name="index">The position, counted from zero.</param>
    /// <exception cref="ArgumentOutOfRangeException">The frame has no column at <paramref name="index"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The column holds another type, or <see cref="Columns.FromSeries{T}"/> rejects the categories.
    /// </exception>
    public Column<T> Column<T>(int index)
        where T : IEquatable<T>
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _entries.Length);
        return Read<T>(index, nameof(index));
    }

    private Column<T> Read<T>(int index, string parameter)
        where T : IEquatable<T>
    {
        var entry = _entries[index];
        if (entry.Series is not IReadOnlySeries<T> series)
        {
            var name = entry.Name is null ? "" : $", '{Preparation.Shorten(entry.Name)}',";
            throw new ArgumentException(
                $"Column {index} of the frame{name} holds {ScalePreparation.Describe(entry.Series.ItemType)} values and not " +
                $"{ScalePreparation.Describe(typeof(T))} values.",
                parameter);
        }

        // Two threads that ask at once must get the same copy, because the frame can change after the first one has it.
        lock (_lock)
        {
            if (entry.Copy is not Column<T> copy)
            {
                // A series can get another name after the source is made. Keep the one that the caller asks for.
                copy = Columns.CopySeries(series, entry.Name, parameter);
                entry.Copy = copy;
            }

            return copy;
        }
    }

    // Stops at the last name that it shows, because a caller can ask a wide frame for many names that it does not have.
    private string DescribeNames()
    {
        if (_positions.Count == 0)
        {
            return "None of its columns has a name.";
        }

        var names = _entries.Select(entry => entry.Name).OfType<string>().Distinct(StringComparer.Ordinal).Take(MaxNamesShown);
        var shown = string.Join(", ", names.Select(name => $"'{Preparation.Shorten(name)}'"));
        var more = _positions.Count > MaxNamesShown ? $" and {_positions.Count - MaxNamesShown} more" : "";
        return $"It has {shown}{more}.";
    }

    private sealed class Entry(string? name, IReadOnlySeries series)
    {
        public string? Name { get; } = name;

        public IReadOnlySeries Series { get; } = series;

        /// <summary>Gets or sets the column that callers get, or null when nobody has asked for it.</summary>
        public object? Copy { get; set; }
    }
}
