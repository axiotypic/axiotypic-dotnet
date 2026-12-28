// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Modeling.Tables;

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
        this is Ordered<T> axis ? axis.Lookup : throw new ArgumentException($"Wrong key type for '{Name}'.");

    internal abstract bool SameKeys(TableAxis other);

    internal abstract void Encode(FrameColumnIndex frame, int stride, int[] cells);

    private sealed class Ordered<T>(string name, T[] levels, string? label) : TableAxis(name, label, levels.Length)
        where T : notnull, IEquatable<T>
    {
        internal CategoryLookup<T> Lookup { get; } = new(levels);

        internal override bool SameKeys(TableAxis other) =>
            other is Ordered<T> typed && (this == other || Lookup.Keys.SequenceEqual(typed.Lookup.Keys));

        internal override void Encode(FrameColumnIndex frame, int stride, int[] cells)
        {
            var column = frame.Typed(new ColumnRef<T>(Name));
            if (column.IsCategorical)
            {
                if (column.Categories is not IReadOnlyCategorySet<T> categories || !UsesDefaultKeys(categories))
                    throw new ArgumentException($"Column '{Name}' requires unambiguous default key equality.", nameof(frame));
            }

            var values = FrameSeries<T>.Values(column, nameof(frame));
            for (var row = 0; row < values.Length; row++)
            {
                if (CategorySet.IsMissing(values[row]))
                    throw new ArgumentException($"Missing key for '{Name}' at row {row}.", nameof(frame));
                var level = Lookup.IndexOf(values[row]);
                if (level < 0)
                    throw new ArgumentException($"Unknown key for '{Name}' at row {row}.", nameof(frame));
                cells[row] = checked(cells[row] + level * stride);
            }
        }

        private static bool UsesDefaultKeys(IReadOnlyCategorySet<T> categories)
        {
            var rules = CategorySet.GetComparers(categories);
            return rules.Equality == EqualityComparer<T>.Default || rules.Equality is SeededEqualityComparer<T>
                || ReferenceEquals(rules.Equality, StringComparer.Ordinal) || ReferenceEquals(rules.Sort, StringComparer.Ordinal);
        }
    }
}
