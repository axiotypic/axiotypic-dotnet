// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>What a line of Markdown is part of. Some characters have a meaning only in one of these.</summary>
internal enum MarkdownPlace
{
    /// <summary>A line of a paragraph, a list item or a quote.</summary>
    Line,

    /// <summary>A heading.</summary>
    Heading,

    /// <summary>A cell of a table, where a pipe ends the cell even inside code.</summary>
    Cell,

    /// <summary>The description of an image.</summary>
    Description,
}
