// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Content;

/// <summary>What a value looks like, as a list of blocks that suits every format. It cannot be changed.</summary>
public sealed class RichContent
{
    private RichContent(ImmutableArray<Block> blocks) => Blocks = blocks;

    /// <summary>No content.</summary>
    public static RichContent Empty { get; } = new([]);

    /// <summary>The blocks, in order.</summary>
    public ImmutableArray<Block> Blocks { get; }

    /// <summary>Makes content from blocks.</summary>
    /// <param name="blocks">The blocks, in order. The content copies them.</param>
    /// <returns>The content.</returns>
    /// <exception cref="ArgumentException">A block is null.</exception>
    public static RichContent Create(params Block[] blocks) => Empty.Add(blocks);

    /// <summary>Makes content that ends with more blocks. This content does not change.</summary>
    /// <param name="blocks">The blocks to add, in order.</param>
    /// <returns>The longer content.</returns>
    /// <exception cref="ArgumentException">A block is null.</exception>
    public RichContent Add(params Block[] blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        return Array.IndexOf(blocks, null) >= 0 ? throw new ArgumentException("A block is missing.", nameof(blocks))
            : blocks.Length is 0 ? this : new RichContent(Blocks.AddRange(blocks));
    }

    /// <summary>Makes content that ends with other content. This content does not change.</summary>
    /// <param name="content">What to add.</param>
    /// <returns>The longer content.</returns>
    public RichContent Add(RichContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Blocks.IsEmpty ? this : new RichContent(Blocks.AddRange(content.Blocks));
    }

    /// <summary>Lowers each heading, so that the content can be part of a larger report.</summary>
    /// <param name="level">How many levels to lower the headings. None goes below level 6.</param>
    /// <returns>The same content with other headings.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The number is negative.</exception>
    public RichContent Nest(int level = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        return level is 0 ? this : new RichContent([.. Blocks.Select(block => block.Nest(level))]);
    }

    /// <summary>Writes the content with a <see cref="TextContentWriter"/>, in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public override string ToString() => TextContentWriter.RenderBlocks(Blocks);
}
