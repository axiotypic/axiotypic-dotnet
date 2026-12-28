// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Content;

/// <summary>A note or a warning that stands apart from the text around it.</summary>
public sealed class CalloutBlock : Block
{
    /// <param name="kind">Whether this is a note or a warning.</param>
    /// <param name="text">The text. The writer adds the word for the kind.</param>
    /// <exception cref="ArgumentOutOfRangeException">The kind is not one of the values of <see cref="CalloutKind"/>.</exception>
    public CalloutBlock(CalloutKind kind, RichText text)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)kind, (uint)CalloutKind.Warning, nameof(kind));
        ArgumentNullException.ThrowIfNull(text);
        (Kind, Text) = (kind, text);
    }

    /// <param name="kind">Whether this is a note or a warning.</param>
    /// <param name="text">An interpolated string that holds only strings and <see cref="RichText"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The kind is not one of the values of <see cref="CalloutKind"/>.</exception>
    [OverloadResolutionPriority(1)]
    public CalloutBlock(CalloutKind kind, BlockTextHandler text)
        : this(kind, text.ToText())
    {
    }

    /// <summary>Whether this is a note or a warning.</summary>
    public CalloutKind Kind { get; }

    /// <summary>The text, without the word for the kind.</summary>
    public RichText Text { get; }
}
