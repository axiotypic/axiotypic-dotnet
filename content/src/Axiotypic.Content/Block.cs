// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>A part of a <see cref="RichContent"/>, such as a paragraph or a table. No other library can add a kind.</summary>
public closed class Block // F# ignores closed, so the constructor stays private protected.
{
    private protected Block()
    {
    }

    /// <summary>Writes the block with a <see cref="TextContentWriter"/> that has the default options.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    /// <remarks>
    /// Text that is already in the block stays as it is, so a number keeps the culture that it was made in. The invariant culture
    /// applies only to the counts that the writer adds, such as the number of rows that a table leaves out.
    /// </remarks>
    public sealed override string ToString() => TextContentWriter.RenderBlocks([this]);
}
