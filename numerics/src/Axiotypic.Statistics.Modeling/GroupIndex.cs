// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Immutable group membership in observation order, independent of contrast coding.</summary>
/// <remarks>
/// The code for a row selects the group whose effects apply to that observation. Two pupils
/// at the same school share a code. Codes are positions in the declared key list, so a school
/// identifier of 100 can have code zero.
/// </remarks>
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

    /// <summary>Copies the row keys and assigns codes using the series' equality rules and resolved level order.</summary>
    /// <remarks>Supply levels for a series without categories. For an unordered category set you can choose the
    /// key order. For an ordered set any supplied levels must match its order.</remarks>
    public static GroupIndex<T> Create<T>(IReadOnlySeries<T> series, T[]? levels = null)
        where T : notnull, IEquatable<T> => Create(DesignMatrixBuilder.SeriesName(series), series, levels);

    internal static GroupIndex<T> Create<T>(string name, IReadOnlySeries<T> series, T[]? levels)
        where T : notnull, IEquatable<T>
    {
        var lookup = DesignMatrixBuilder.Levels(name, series, levels);
        var values = FrameSeries<T>.Values(series, nameof(series));
        return new GroupIndex<T>(name, lookup, Encode(name, lookup, values, nameof(series)));
    }

    private protected static int[] Encode<T>(string name, CategoryLookup<T> lookup, ReadOnlySpan<T> values,
        [CallerArgumentExpression(nameof(values))] string? parameter = null) where T : notnull, IEquatable<T>
    {
        ArgumentOutOfRangeException.ThrowIfZero(values.Length, parameter);
        var codes = new int[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            codes[i] = lookup.IndexOf(values[i]);
            if (codes[i] < 0)
            {
                throw new ArgumentException($"Missing or unknown group '{MessageText.Describe(name)}' at row {i}.",
                    parameter);
            }
        }

        return codes;
    }

    /// <summary>Checks whether another membership uses the same fitted levels, including after row selection.</summary>
    /// <remarks><c>Map</c> keeps the levels. Two groupings created separately never share them, even with equal keys.</remarks>
    public abstract bool SharesLevels(GroupIndex other);

    /// <summary>Gets the type of the keys.</summary>
    internal abstract Type KeyType { get; }

    /// <summary>Maps a column of keys of the exact type to these levels. A missing or unknown key is an error.</summary>
    internal abstract GroupIndex MapSeries(IReadOnlySeries series, string parameter);

    /// <summary>Gets the object that is the same for two groupings exactly when <see cref="SharesLevels"/> is true.</summary>
    internal abstract object LevelsIdentity { get; }

    /// <summary>Whether a row can have a key of this group and the same value of a predictor.</summary>
    internal abstract bool CanMatch(DesignInput input);

    /// <summary>Checks row alignment and the encoding of a predictor that also serves as this grouping.</summary>
    /// <param name="design">The rows to compare with the group of each row.</param>
    /// <param name="parameter">The name of the caller's input, for the error.</param>
    internal void ValidateRows(DesignMatrix design, string parameter = "design")
    {
        ArgumentNullException.ThrowIfNull(design);
        if (design.RowCount != RowCount)
        {
            throw new ArgumentException($"Supply one group '{MessageText.Describe(Name)}' per design row.", parameter);
        }

        if (design.Schema.FindMainEffect(Name) is not { } term)
        {
            return;
        }

        // The factor may use a different key order, reference or contrast coding.
        // Compare the fitted encoding of each key, never the raw group codes.
        var shared = term.Inputs[0];
        var first = term.ColumnIndices[0];
        var expected = new double[shared.ColumnCount];
        for (var row = 0; row < RowCount; row++)
        {
            ValidateRow(shared, row, design.RowSpan(row).Slice(first, expected.Length), expected, parameter);
        }
    }

    /// <summary>Checks that the columns of a predictor with the name of this group encode the key of the row.</summary>
    internal void ValidateRow(DesignInput shared, int row, ReadOnlySpan<double> columns, Span<double> expected, string parameter)
    {
        if (!shared.TryEncode(shared.ReadGroupKey(this, row, parameter), expected) || !columns.SequenceEqual(expected))
        {
            throw new ArgumentException($"Conflicting values of '{MessageText.Describe(Name)}' at row {row}.", parameter);
        }
    }

    internal T KeyAt<T>(int row, string parameter) where T : notnull, IEquatable<T> =>
        this is GroupIndex<T> typed ? typed.Keys[_codes[row]]
            : throw new ArgumentException($"Conflicting input types for '{MessageText.Describe(Name)}'.", parameter);

    /// <summary>Writes one key as text that does not depend on the current culture.</summary>
    /// <remarks>Only keys of an application's own type can differ and still give the same text.</remarks>
    internal abstract string KeyText(int index);

    internal abstract GroupIndex SelectRows(ReadOnlySpan<int> rows);

    /// <summary>Keeps the name and the fitted lookup, and drops the group of every observation.</summary>
    internal abstract GroupIndex WithoutRows();
    internal abstract void CheckSaved();
    internal abstract void Write(Utf8JsonWriter writer);
}
