// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace Axiotypic.Content;

/// <summary>A paragraph.</summary>
public sealed class ParagraphBlock : Block
{
    /// <param name="text">The text.</param>
    public ParagraphBlock(RichText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Lines = [text];
    }

    /// <param name="text">
    /// An interpolated string that holds only strings and <see cref="RichText"/>. For a number or a date, use
    /// <see cref="ContentOptions.Text(OptionsTextHandler)"/>, which knows the culture.
    /// </param>
    [OverloadResolutionPriority(1)]
    public ParagraphBlock(BlockTextHandler text)
        : this(text.ToText())
    {
    }

    internal ParagraphBlock(ImmutableArray<RichText> lines) => Lines = lines;

    /// <summary>
    /// The lines. There is one, unless the paragraph comes from text with line breaks that a caller gave to
    /// <see cref="ContentOptions.GetContent"/> or to a <see cref="ContentWriter"/>.
    /// </summary>
    public ImmutableArray<RichText> Lines { get; }
}
