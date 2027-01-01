// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A named positive vector length, with an optional name for each element.</summary>
/// <remarks>
/// For example, a dimension with the names north and south gives a parameter two
/// elements. Element 0 refers to north and element 1 to south. Use <see cref="ForGroups"/>
/// when a grouping should also determine which element goes with each observation.
/// </remarks>
public sealed partial class Dimension
{
    // The text of each group key, or an empty array if two keys give the same text. Null until a summary needs it.
    private string[]? _keyTexts;

    /// <summary>Creates a named dimension.</summary>
    public Dimension(string name, int length)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        Name = name;
        Length = length;
    }

    /// <summary>Creates a named dimension with a name for each element, in order. A summary shows these names.</summary>
    /// <remarks>The constructor copies the names. They are compared exactly, so <c>North</c> and <c>north</c> differ.</remarks>
    /// <exception cref="ArgumentException">There are no names, or one is null, blank or repeated.</exception>
    public Dimension(string name, IReadOnlyList<string> elementNames)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(elementNames);
        string[] names = [.. elementNames];
        if (names.Length == 0)
        {
            throw new ArgumentException("Supply at least one element name.", nameof(elementNames));
        }

        var seen = new HashSet<string>(names.Length, StringComparer.Ordinal);
        for (var i = 0; i < names.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(names[i]))
            {
                throw new ArgumentException($"The element name at position {i} is missing.", nameof(elementNames));
            }

            if (!seen.Add(names[i]))
            {
                throw new ArgumentException($"The element name '{names[i]}' is repeated.", nameof(elementNames));
            }
        }

        Name = name;
        Length = names.Length;
        ElementNames = Array.AsReadOnly(names);
    }

    private Dimension(Dimension names, Dimension origin)
    {
        (Name, Length, ElementNames) = (names.Name, names.Length, names.ElementNames);
        (HasTrainingRows, Basis, Kernel) = (origin.HasTrainingRows, origin.Basis, origin.Kernel);
        HoldsCoefficients = origin.HoldsCoefficients;
        (RowLength, CellNames) = (names.RowLength, names.CellNames);
    }

    /// <summary>Creates a named dimension tied to the exact lookup used by the supplied groups.</summary>
    /// <remarks>
    /// A summary shows each group key as text that does not depend on the current culture. Dates have their ISO 8601
    /// form. Two keys of your own type can give the same text. The summary then shows positions for all of them.
    /// </remarks>
    public static Dimension ForGroups(GroupIndex groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return new Dimension(groups.Name, groups.Count) { Groups = groups };
    }

    // Names each cell of a table after its row and its column. The cells of a row are side by side.
    internal static Dimension ForCells(Dimension rows, Dimension columns)
    {
        var names = new string[checked(rows.Length * columns.Length)];
        for (var i = 0; i < names.Length; i++)
        {
            var (row, column) = Math.DivRem(i, columns.Length);
            names[i] = $"{Component(rows, row)}, {Component(columns, column)}";
        }

        return new Dimension($"{rows.Name}, {columns.Name}", names);

        // Quote a component that could be mistaken for part of its neighbor. Double any quotes inside it.
        static string Component(Dimension dimension, int element)
        {
            var text = dimension.ElementLabel(element) ?? $"{element}";
            return text.AsSpan().ContainsAny(',', '"')
                ? "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
                : text;
        }
    }

    // The names of the cells do not show the type of a key or how two keys compare, so a table keeps its groups as well.
    internal static Dimension ForTable(Dimension rows, Dimension columns)
    {
        var cells = ForCells(rows, columns);
        return new Dimension(cells.Name, cells.ElementNames!)
        {
            RowGroups = rows.Groups,
            ColumnGroups = columns.Groups,
            HasCellsNamedAfterKeys = rows.Groups is not null || columns.Groups is not null,
        };
    }

    // The shares of several groups. The parameter already keeps the groups of the rows.
    internal static Dimension ForShares(Dimension groups, Dimension categories)
    {
        var cells = ForCells(groups, categories);
        return new Dimension(cells.Name, cells.ElementNames!) { ColumnGroups = categories.Groups, HasCellsNamedAfterKeys = true };
    }

    // Reads back a table. The length is the number of cells, so each set of groups must divide it.
    internal Dimension? WithTableGroups(GroupIndex? rows, GroupIndex? columns)
    {
        var fits = (rows, columns) is ({ }, { }) ? (long)rows.Count * columns.Count == Length
            : Length % (rows ?? columns)!.Count == 0;
        return fits ? new Dimension(Name, ElementNames!) { RowGroups = rows, ColumnGroups = columns, HasCellsNamedAfterKeys = true } : null;
    }

    // Reads back the shares of several groups. A file has the groups on the parameter, so their dimension does not show them.
    internal Dimension WithCellsNamedAfterKeys() =>
        HasCellsNamedAfterKeys ? this : new Dimension(this, this) { HasCellsNamedAfterKeys = true };

    /// <summary>Gets the fitted membership for group dimensions.</summary>
    public GroupIndex? Groups { get; private init; }

    // The groups of the rows and the columns of a table, if groupings declared them. The shares of several groups have only
    // those of their categories, as columns.
    internal GroupIndex? RowGroups { get; private init; }

    internal GroupIndex? ColumnGroups { get; private init; }

    internal bool HasTableGroups => RowGroups is not null || ColumnGroups is not null;

    // The names of these cells come from group keys. The dimension of shares always has this, even if it has no groups of its
    // own, because the parameter keeps the groups of the rows.
    internal bool HasCellsNamedAfterKeys { get; private init; }

    // A saved file must say that it holds a value for each training row.
    internal bool HasTrainingRows { get; init; }

    // The number of values in each row, such as one count per category. The values of a row are side by side.
    internal int RowLength { get; init; } = 1;

    // A name for each value of a row, such as the answer that a probability belongs to.
    internal string[]? CellNames { get; init; }

    // What a file must know about recorded values stays with them under any name and dimension.
    // A caller can take the dimension of a curve's coefficients and give it to other values. Those are not coefficients.
    // In the same way, only a table and the shares of several groups keep their groups. Other values keep the names.
    internal static Dimension? ForOtherValues(Dimension? chosen) =>
        chosen is { HoldsCoefficients: true } or { HasCellsNamedAfterKeys: true } ? new Dimension(chosen, chosen) { HoldsCoefficients = false } : chosen;

    internal static Dimension? ForRecord(Dimension? chosen, Dimension? origin) =>
        origin is not ({ HasTrainingRows: true } or { Basis: not null }) ? ForOtherValues(chosen)
            : chosen is null || chosen == origin ? origin : new Dimension(chosen, origin);

    /// <summary>Gets the dimension name.</summary>
    public string Name { get; }
    /// <summary>Gets the number of elements.</summary>
    public int Length { get; }
    /// <summary>Gets the element names that the caller supplied, or null. For groups, see the keys in <see cref="Groups"/>.</summary>
    public IReadOnlyList<string>? ElementNames { get; }

    /// <summary>Gets the text that identifies an element, or null if only its position does.</summary>
    internal string? ElementLabel(int element)
    {
        if (Groups is null)
        {
            if (RowLength == 1)
            {
                return ElementNames?[element];
            }

            var (row, cell) = Math.DivRem(element, RowLength);
            return CellNames is { } names ? $"{row}, {names[cell]}" : $"{row}, {cell}";
        }

        var texts = _keyTexts ??= KeyTexts(Groups);
        return texts.Length == 0 ? null : texts[element];
    }

    /// <summary>Gets whether something other than a position identifies each element.</summary>
    internal bool HasLabels => ElementNames is not null || Groups is not null || CellNames is not null;

    private static string[] KeyTexts(GroupIndex groups)
    {
        var texts = new string[groups.Count];
        var seen = new HashSet<string>(texts.Length, StringComparer.Ordinal);
        for (var i = 0; i < texts.Length; i++)
        {
            texts[i] = groups.KeyText(i);
            if (!seen.Add(texts[i]))
            {
                return [];
            }
        }

        return texts;
    }
}
