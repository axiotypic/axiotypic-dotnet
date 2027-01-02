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
        (Heading, ValueSelector) = (heading, value);
    }

    /// <summary>The text above the column.</summary>
    public string Heading { get; }

    /// <summary>The function that gives the value for a row.</summary>
    public Func<TRow, object?> ValueSelector { get; }

    /// <summary>The same as <see cref="ValueSelector"/>, which replaces it.</summary>
    [Obsolete("Use ValueSelector instead. It is the same function.")]
    public Func<TRow, object?> Value => ValueSelector;

    /// <summary>
    /// Where the heading and the values go. By default this is <see langword="null"/>, and a column goes to the end if it has at
    /// least one number and all its other values are numbers or null. Other columns go to the start.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of those of <see cref="CellAlignment"/>.</exception>
    public CellAlignment? Alignment { get; init => field = value is { } chosen ? TableHeading.Defined(chosen, nameof(value)) : null; }

    /// <summary>
    /// The format of the numbers or dates, such as <c>F2</c>. If it is <see langword="null"/> or empty, a value goes to the
    /// <see cref="ContentOptions.Formatters"/>, and a floating-point number follows <see cref="ContentOptions.MaxDigits"/> only if
    /// no formatter fits it. Any other format comes before both for a number or a date, and the table has no note about rounding
    /// it. An <see cref="ICustomFormatter"/> in the <see cref="ContentOptions.FormatProvider"/> can use a format for any value
    /// that does not describe itself.
    /// </summary>
    public string? Format { get; init; }
}
