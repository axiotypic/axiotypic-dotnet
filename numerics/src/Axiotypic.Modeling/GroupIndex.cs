// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

/// <summary>Immutable group membership in observation order, independent of contrast coding.</summary>
public abstract class GroupIndex
{
    private readonly int[] _codes;

    private protected GroupIndex(string name, int[] codes) => (Name, _codes) = (name, codes);

    /// <summary>Gets the grouping column name.</summary>
    public string Name { get; }
    /// <summary>Gets the number of declared groups, including unused keys.</summary>
    public abstract int Count { get; }
    /// <summary>Gets the number of observations.</summary>
    public int RowCount => _codes.Length;
    /// <summary>Gets the zero-based group of each observation.</summary>
    public ReadOnlySpan<int> Codes => _codes;

    /// <summary>Snapshots a named series, preserving category equality and the declared or supplied order.</summary>
    public static GroupIndex<T> Create<T>(IReadOnlySeries<T> series, T[]? levels = null)
        where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        var name = series.Name;
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return Create(name, series, levels);
    }

    internal static GroupIndex<T> Create<T>(string name, IReadOnlySeries<T> series, T[]? levels)
        where T : notnull, IEquatable<T>
    {
        var lookup = DesignMatrixBuilder.Levels(name, series, levels);
        return new GroupIndex<T>(name, lookup, Encode(name, lookup, series.AsReadOnlySpan()));
    }

    private protected static int[] Encode<T>(string name, CategoryLookup<T> lookup, ReadOnlySpan<T> values)
        where T : notnull, IEquatable<T>
    {
        ArgumentOutOfRangeException.ThrowIfZero(values.Length);
        var codes = new int[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            codes[i] = lookup.IndexOf(values[i]);
            if (codes[i] < 0)
            {
                throw new ArgumentException($"Missing or unknown group '{name}' at row {i}.", nameof(values));
            }
        }

        return codes;
    }

    /// <summary>Checks whether another membership uses the same fitted levels, including after row selection.</summary>
    /// <remarks><c>Map</c> keeps the levels. Two groupings created separately never share them, even with equal keys.</remarks>
    public abstract bool SharesLevels(GroupIndex other);

    /// <summary>Gets the object that is the same for two groupings exactly when <see cref="SharesLevels"/> is true.</summary>
    internal abstract object LevelsIdentity { get; }

    /// <summary>Whether a row can have a key of this group and the same value of a predictor.</summary>
    internal abstract bool CanMatch(DesignInput input);

    /// <summary>Checks row alignment and the encoding of a predictor that also serves as this grouping.</summary>
    internal void ValidateRows(DesignMatrix design)
    {
        ArgumentNullException.ThrowIfNull(design);
        if (design.RowCount != RowCount)
        {
            throw new ArgumentException($"Supply one group '{Name}' per design row.", nameof(design));
        }

        if (design.Schema.Inputs.FirstOrDefault(input => input.Name == Name) is not { } shared)
        {
            return;
        }

        // The factor may use a different key order, reference or contrast coding.
        // Compare the fitted encoding of each key, never the raw group codes.
        var first = design.Schema.Term(Name).ColumnIndices[0];
        var expected = new double[shared.ColumnCount];
        for (var row = 0; row < RowCount; row++)
        {
            if (!shared.TryEncode(shared.ReadGroupKey(this, row), expected) ||
                !design.RowSpan(row).Slice(first, expected.Length).SequenceEqual(expected))
            {
                throw new ArgumentException($"Conflicting values of '{Name}' at row {row}.", nameof(design));
            }
        }
    }

    internal T KeyAt<T>(int row) where T : notnull, IEquatable<T> =>
        this is GroupIndex<T> typed ? typed.Keys[_codes[row]]
            : throw new ArgumentException($"Conflicting input types for '{Name}'.");

    /// <summary>Writes one key as text that does not depend on the current culture.</summary>
    /// <remarks>Only keys of an application's own type can differ and still give the same text.</remarks>
    internal abstract string KeyText(int index);

    internal abstract GroupIndex SelectRows(ReadOnlySpan<int> rows);

    /// <summary>Keeps the name and the fitted lookup, and drops the group of every observation.</summary>
    internal abstract GroupIndex WithoutRows();
    internal abstract void CheckSaved();
    internal abstract void Write(Utf8JsonWriter writer);
}

/// <summary>Typed keys and row membership on fitted group levels.</summary>
public sealed class GroupIndex<T> : GroupIndex where T : notnull, IEquatable<T>
{
    internal GroupIndex(string name, CategoryLookup<T> levels, int[] codes) : base(name, codes) => Levels = levels;

    /// <summary>Gets the fitted lookup and its equality rules.</summary>
    public CategoryLookup<T> Levels { get; }
    /// <summary>Gets the ordered keys, including any without observations.</summary>
    public IReadOnlyList<T> Keys => Levels.Keys;
    /// <inheritdoc/>
    public override int Count => Keys.Count;

    /// <summary>Maps prediction rows to these fitted levels. Unseen and missing keys are errors.</summary>
    public GroupIndex<T> Map(ReadOnlySpan<T> values) => new(Name, Levels, Encode(Name, Levels, values));

    /// <summary>Maps prediction keys, extending a copy of the levels for previously unseen groups.</summary>
    /// <remarks>The fitted keys keep their positions. New keys follow in first occurrence order. Missing keys fail.</remarks>
    public GroupIndex<T> MapIncludingNew(ReadOnlySpan<T> values)
    {
        var levels = Levels.Extend(values);
        return new(Name, levels, Encode(Name, levels, values));
    }

    /// <inheritdoc/>
    public override bool SharesLevels(GroupIndex other) => other is GroupIndex<T> typed && typed.Levels == Levels;

    internal override object LevelsIdentity => Levels;

    internal override bool CanMatch(DesignInput input) => input.ItemType == typeof(T) &&
        (input is not CategoricalInput<T> factor || Keys.Any(key => factor.Levels.IndexOf(key) >= 0));

    // The usual text of a date leaves out part of a second, so two keys could look the same. The types that allow a
    // missing date also use the current culture.
    internal override string KeyText(int index) => Keys[index] switch
    {
        DateTime key => key.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset key => key.ToString("O", CultureInfo.InvariantCulture),
        NaValue<DateTime> key => key.Value.ToString("O", CultureInfo.InvariantCulture),
        NaValue<DateTimeOffset> key => key.Value.ToString("O", CultureInfo.InvariantCulture),
        IFormattable key => key.ToString(null, CultureInfo.InvariantCulture),
        var key => key.ToString() ?? "",
    };

    internal override GroupIndex SelectRows(ReadOnlySpan<int> rows) =>
        new GroupIndex<T>(Name, Levels, NumericInput.SelectRows(Codes, rows));

    internal override GroupIndex WithoutRows() => new GroupIndex<T>(Name, Levels, []);
    internal override void CheckSaved() => SavedKeyType.Check(Name, Levels);
    internal override void Write(Utf8JsonWriter writer) => SavedKeyType.Of<T>(Name).Write(writer, this);
}
