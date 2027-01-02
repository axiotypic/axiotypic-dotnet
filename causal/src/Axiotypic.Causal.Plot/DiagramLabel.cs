// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Typography;

namespace Axiotypic.Causal.Plot;

/// <summary>A label set on one line or more.</summary>
internal sealed class DiagramLabel
{
    /// <summary>Sets a label. It starts a new line at each line break, and at a space where the line would be too wide.</summary>
    internal DiagramLabel(string text, TextStyle style, double maximumWidth)
    {
        Text = text;
        // Normalize CRLF first so a carriage return followed by a vertical tab still gives two breaks.
        Lines = [.. text.ReplaceLineEndings("\n").Replace('\v', '\n').Split('\n')
            .SelectMany(line => Break(line, style, maximumWidth))];
        Width = Lines.Max(line => line.LayoutBounds.Width);
        LineHeight = Lines.Max(line => line.LayoutBounds.Height);
    }

    /// <summary>Gets the label as the caller wrote it.</summary>
    internal string Text { get; }
    internal ImmutableArray<TextLine> Lines { get; }
    internal double Width { get; }
    internal double LineHeight { get; }

    private static List<TextLine> Break(string text, TextStyle style, double maximumWidth)
    {
        var whole = TextLayout.SingleLine(text, style);
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (whole.LayoutBounds.Width <= maximumWidth || words.Length == 0)
        {
            return [whole];
        }

        // A word that is too wide on its own keeps its full width.
        List<TextLine> lines = [];
        var line = TextLayout.SingleLine(words[0], style);
        foreach (string word in words.Skip(1))
        {
            var longer = TextLayout.SingleLine(line.Text + ' ' + word, style);
            if (longer.LayoutBounds.Width <= maximumWidth)
            {
                line = longer;
                continue;
            }

            lines.Add(line);
            line = TextLayout.SingleLine(word, style);
        }

        lines.Add(line);
        return lines;
    }
}
