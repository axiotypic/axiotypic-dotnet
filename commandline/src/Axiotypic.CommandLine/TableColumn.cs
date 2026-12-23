// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine;

/// <summary>Where a value goes in its column.</summary>
public enum TableAlignment
{
    /// <summary>At the left, which suits text.</summary>
    Left,

    /// <summary>At the right, which suits numbers.</summary>
    Right,
}

/// <summary>A column of a table. A tool makes a <see cref="TableColumn{TRow}"/>.</summary>
public abstract class TableColumn
{
    private protected TableColumn(string heading)
    {
        ArgumentNullException.ThrowIfNull(heading);
        Heading = DisplayText.Escape(heading);
    }

    /// <summary>The text above the column.</summary>
    public string Heading { get; }

    /// <summary>Where the heading and the values go. The default is <see cref="TableAlignment.Left"/>.</summary>
    public TableAlignment Alignment { get; init; }
}

/// <summary>A column of a table, and how to get its value from an item.</summary>
/// <typeparam name="TRow">The type of an item.</typeparam>
public sealed class TableColumn<TRow> : TableColumn
{
    private readonly Func<TRow, object?> _value;

    /// <summary>Makes a column.</summary>
    /// <param name="heading">The text above the column.</param>
    /// <param name="value">Gets the value from an item. <see langword="null"/> leaves its place empty.</param>
    public TableColumn(string heading, Func<TRow, object?> value) : base(heading)
    {
        ArgumentNullException.ThrowIfNull(value);
        _value = value;
    }

    /// <summary>
    /// The .NET format of a number or a date, such as <c>N0</c>. The culture is <see cref="ResultWriter{T}.Culture"/>.
    /// </summary>
    public string? Format { get; init; }

    internal string TextOf(TRow item) => DisplayText.Of(_value(item), Format);
}
