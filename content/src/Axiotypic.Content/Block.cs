// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>A part of a <see cref="RichContent"/>, such as a paragraph or a table. No other library can add a kind.</summary>
public closed class Block // F# ignores closed, so the constructor stays private protected.
{
    private protected Block()
    {
    }

    /// <summary>Writes the block with a <see cref="TextContentWriter"/>, in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public sealed override string ToString() => TextContentWriter.RenderBlocks([this]);

    /// <summary>The block with its headings lowered.</summary>
    internal virtual Block Nest(int level) => this;
}
