// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>A column for <see cref="TableBlock.Create"/>.</summary>
/// <typeparam name="TRow">What each row of the table comes from.</typeparam>
public sealed class ContentColumn<TRow>
{
    /// <param name="heading">The text above the column.</param>
    /// <param name="value">
    /// Gives the value for a row. A <see langword="null"/> leaves the cell empty. A <see cref="RichText"/> keeps its style.
    /// </param>
    public ContentColumn(string heading, Func<TRow, object?> value)
    {
        ArgumentNullException.ThrowIfNull(heading);
        ArgumentNullException.ThrowIfNull(value);
        (Heading, Value) = (heading, value);
    }

    /// <summary>The text above the column.</summary>
    public string Heading { get; }

    /// <summary>Gives the value for a row.</summary>
    public Func<TRow, object?> Value { get; }

    /// <summary>
    /// Where the heading and the values go. By default, a column goes to the end if it has at least one number and all its
    /// other values are numbers or null. Other columns go to the start.
    /// </summary>
    public CellAlignment? Alignment { get; init; }

    /// <summary>
    /// The format of the numbers or dates, such as <c>F2</c>. If it is <see langword="null"/>, floating-point numbers follow
    /// <see cref="ContentOptions.MaxDigits"/>.
    /// </summary>
    public string? Format { get; init; }
}
