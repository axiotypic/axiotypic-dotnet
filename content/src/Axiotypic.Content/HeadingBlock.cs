// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Content;

/// <summary>A heading.</summary>
public sealed class HeadingBlock : Block
{
    internal const int Deepest = 6;

    /// <param name="level">The level, from 1 to 6. Number the headings of a type from 1, because a writer nests them.</param>
    /// <param name="text">The text.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is not from 1 to 6.</exception>
    public HeadingBlock(int level, RichText text)
    {
        ThrowIfNotLevel(level);
        ArgumentNullException.ThrowIfNull(text);
        (Level, Text) = (level, text);
    }

    /// <param name="level">The level, from 1 to 6. Number the headings of a type from 1, because a writer nests them.</param>
    /// <param name="text">An interpolated string that holds only strings and <see cref="RichText"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is not from 1 to 6.</exception>
    [OverloadResolutionPriority(1)]
    public HeadingBlock(int level, BlockTextHandler text)
        : this(level, text.ToText())
    {
    }

    /// <summary>The level, from 1 to 6.</summary>
    public int Level { get; }

    /// <summary>The text.</summary>
    public RichText Text { get; }

    internal static void ThrowIfNotLevel(int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, Deepest);
    }

    // Markdown and HTML have no deeper heading. The comparison comes first because the sum can overflow.
    internal override Block Nest(int level) =>
        level is 0 ? this : new HeadingBlock(level > Deepest - Level ? Deepest : Level + level, Text);
}
