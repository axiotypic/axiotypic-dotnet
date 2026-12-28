// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>The heading of a column in a <see cref="TableBlock"/>.</summary>
/// <param name="Text">The text above the column.</param>
/// <param name="Alignment">Where the heading and the cells below it go.</param>
public sealed record TableHeading(RichText Text, CellAlignment Alignment = CellAlignment.Start)
{
    /// <summary>The text above the column.</summary>
    public RichText Text
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = Text ?? throw new ArgumentNullException(nameof(Text));
}
