// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Content;

/// <summary>The heading of a column in a <see cref="TableBlock"/>.</summary>
/// <param name="Text">The text above the column.</param>
/// <param name="Alignment">Where the heading and the cells below it go.</param>
/// <exception cref="ArgumentOutOfRangeException">The alignment is not one of the values of <see cref="CellAlignment"/>.</exception>
public sealed record TableHeading(RichText Text, CellAlignment Alignment = CellAlignment.Start)
{
    // This comes first because ToString lists the members in the order of their declarations.
    /// <summary>Where the heading and the cells below it go.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of those of <see cref="CellAlignment"/>.</exception>
    public CellAlignment Alignment { get; init => field = Defined(value); } = Defined(Alignment);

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

    // The compiler gives the name that the caller knows: Alignment for the constructor, or value for the property.
    internal static CellAlignment Defined(CellAlignment alignment, [CallerArgumentExpression(nameof(alignment))] string? name = null)
    {
        // The comparison is signed so that the error has the number that the caller gave.
        ArgumentOutOfRangeException.ThrowIfNegative((int)alignment, name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)alignment, (int)CellAlignment.End, name);
        return alignment;
    }
}
