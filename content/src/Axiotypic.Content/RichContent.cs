// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Content;

/// <summary>What a value looks like, as a list of blocks that suits every format. It cannot be changed.</summary>
/// <remarks>
/// <para>
/// <b>A number or a date in it is already text.</b> The <see cref="ContentOptions"/> that described the value decided its
/// culture, its digits, its rows and its formatters. A writer with other options does not change them, so to change them,
/// describe the value again.
/// </para>
/// <para>
/// <b>The writer decides the rest:</b> the markup, the layout, and how many columns to show of a table that has
/// <see cref="TableBlock.CanDropColumns"/>. The counts that it adds, such as the number of rows that a table leaves out, are in
/// its own culture. A formatter of the writer does not see the values that the content came from, but one that fits a
/// <see cref="RichContent"/> still runs on the content that you give to the writer.
/// </para>
/// <para>
/// <b>An image is not captured.</b> A writer that needs the image asks its <see cref="ImageSource"/> each time.
/// </para>
/// </remarks>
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
        if (level is 0 || !Blocks.Any(block => block is HeadingBlock or RawBlock))
        {
            return this;
        }

        // A raw block can have more raw blocks in its alternative. Finish each alternative before resuming its parent.
        var parents = new Stack<(RichContent Content, ImmutableArray<Block>.Builder Done, RawBlock Raw)>();
        var content = this;
        var done = ImmutableArray.CreateBuilder<Block>(Blocks.Length);
        while (true)
        {
            while (done.Count < content.Blocks.Length)
            {
                var block = content.Blocks[done.Count];
                if (block is RawBlock raw)
                {
                    parents.Push((content, done, raw));
                    content = raw.Otherwise;
                    done = ImmutableArray.CreateBuilder<Block>(content.Blocks.Length);
                }
                else
                {
                    done.Add(block is HeadingBlock heading ? heading.Nest(level) : block);
                }
            }

            var nested = new RichContent(done.MoveToImmutable());
            if (!parents.TryPop(out var parent))
            {
                return nested;
            }

            (content, done) = (parent.Content, parent.Done);
            done.Add(new RawBlock(parent.Raw.MediaType, parent.Raw.Markup, nested));
        }
    }

    /// <summary>Writes the content with a <see cref="TextContentWriter"/> that has the default options.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    /// <remarks>
    /// Text that is already in the content stays as it is, so a number keeps the culture that it was made in. The invariant
    /// culture applies only to the counts that the writer adds, such as the number of rows that a table leaves out.
    /// </remarks>
    public override string ToString() => TextContentWriter.RenderBlocks(Blocks);
}
