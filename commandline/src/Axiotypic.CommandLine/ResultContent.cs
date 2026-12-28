// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Content;

namespace Axiotypic.CommandLine;

/// <summary>Content for a command result.</summary>
public static class ResultContent
{
    /// <summary>Makes a paragraph of consecutive lines. A line break inside a value stays part of the value.</summary>
    /// <param name="lines">One entry per line. Use the options of the result to format numbers and dates.</param>
    /// <returns>The paragraph, or empty content for no lines.</returns>
    /// <exception cref="ArgumentException">A line is null.</exception>
    public static RichContent Lines(IEnumerable<RichText> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var copy = lines.ToImmutableArray();
        if (copy.Contains(null!))
        {
            throw new ArgumentException("A line is missing.", nameof(lines));
        }

        return copy.IsEmpty ? RichContent.Empty : RichContent.Create(new ParagraphBlock(copy));
    }
}
