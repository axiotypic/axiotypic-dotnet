// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling.Tables;

/// <summary>A named dimension with an explicit order of distinct, nonmissing level keys.</summary>
/// <remarks>Names and string keys use ordinal equality. Keys must retain their equality behavior.</remarks>
public abstract class TableAxis
{
    private TableAxis(string name, string? label, int levelCount)
    {
        Name = name;
        Label = label ?? name;
        LevelCount = levelCount;
    }

    /// <summary>Gets the axis identifier and source column name.</summary>
    public string Name { get; }

    /// <summary>Gets the display label. It does not identify an axis.</summary>
    public string Label { get; }

    /// <summary>Gets the number of declared levels, including unobserved levels.</summary>
    public int LevelCount { get; }

    /// <summary>Copies the keys in the supplied order, with the default equality for the key type.</summary>
    /// <exception cref="ArgumentException">The name is blank or levels are empty, missing or repeated.</exception>
    public static TableAxis Create<T>(string name, T[] levels, string? label = null) where T : notnull, IEquatable<T>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentOutOfRangeException.ThrowIfZero(levels.Length, nameof(levels));
        return new Ordered<T>(name, levels, label);
    }

    /// <summary>Gets the original keys and the lookup for their zero-based positions.</summary>
    /// <exception cref="ArgumentException">The requested type differs from the axis key type.</exception>
    public CategoryLookup<T> Levels<T>() where T : notnull, IEquatable<T> =>
        this is Ordered<T> axis ? axis.Lookup : throw new ArgumentException(
            $"Wrong key type for '{MessageText.Describe(Name)}'.");

    internal abstract bool SameKeys(TableAxis other);

    internal abstract int IndexOfKey(object key);

    internal abstract int[] Encode(FrameColumnIndex frame, int stride, int[] cells);

    /// <summary>Assigns one level position to each row. The caller must supply valid positions.</summary>
    internal abstract GroupIndex ToGroups(int[] codes);

    private sealed class Ordered<T>(string name, T[] levels, string? label) : TableAxis(name, label, levels.Length)
        where T : notnull, IEquatable<T>
    {
        internal CategoryLookup<T> Lookup { get; } = DesignMatrixBuilder.Lookup<T>(name, levels, null, null);

        internal override int IndexOfKey(object key) => key is T value ? Lookup.IndexOf(value) : -1;

        internal override bool SameKeys(TableAxis other) =>
            other is Ordered<T> typed && (this == other || Lookup.Keys.SequenceEqual(typed.Lookup.Keys));

        internal override GroupIndex ToGroups(int[] codes) => new GroupIndex<T>(Name, Lookup, codes);

        internal override int[] Encode(FrameColumnIndex frame, int stride, int[] cells)
        {
            var column = frame.Typed(new ColumnRef<T>(Name));
            var categories = FrameSeries<T>.Categories(column, nameof(frame));
            if (categories is { IsEmpty: true })
                categories = null;
            if (categories is not null && !UsesDefaultKeys(categories))
                throw new ArgumentException(
                    $"Column '{MessageText.Describe(Name)}' requires unambiguous default key equality.", nameof(frame));

            var values = FrameSeries<T>.Values(column, nameof(frame));
            if (values.Length != frame.RowCount)
                throw new ArgumentException(
                    $"Column '{MessageText.Describe(Name)}' supplies {values.Length} rows. Expected {frame.RowCount}.",
                    nameof(frame));

            // A custom series can report a length without supplying the rows. Allocate only after reading the first span.
            if (cells.Length == 0 && !values.IsEmpty)
                cells = new int[values.Length];

            for (var row = 0; row < values.Length; row++)
            {
                if (CategorySet.IsMissing(values[row]))
                    throw new ArgumentException($"Missing key for '{MessageText.Describe(Name)}' at row {row}.",
                        nameof(frame));
                if (categories is not null && !categories.Contains(values[row]))
                    throw new ArgumentException($"Undeclared category for '{MessageText.Describe(Name)}' at row {row}.",
                        nameof(frame));
                var level = Lookup.IndexOf(values[row]);
                if (level < 0)
                    throw new ArgumentException($"Unknown key for '{MessageText.Describe(Name)}' at row {row}.",
                        nameof(frame));
                cells[row] = checked(cells[row] + level * stride);
            }

            return cells;
        }

        private static bool UsesDefaultKeys(IReadOnlyCategorySet<T> categories)
        {
            var rules = CategorySet.GetComparers(categories);
            return rules.Equality == EqualityComparer<T>.Default || rules.Equality is SeededEqualityComparer<T>
                || ReferenceEquals(rules.Equality, StringComparer.Ordinal) || ReferenceEquals(rules.Sort, StringComparer.Ordinal);
        }
    }
}
