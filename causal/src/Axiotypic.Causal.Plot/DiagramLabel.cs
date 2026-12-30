// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;
using Axiotypic.Typography;

namespace Axiotypic.Causal.Plot;

/// <summary>A label set on one line or more.</summary>
internal sealed class DiagramLabel
{
    /// <summary>Sets a label. It starts a new line at each line break, and at a space where the line would be too wide.</summary>
    internal DiagramLabel(string text, TextStyle style, double maximumWidth)
    {
        Text = text;
        // These are the characters that TextLayout refuses. ReplaceLineEndings covers all of them but the vertical tab.
        Lines = [.. text.Replace('\v', '\n').ReplaceLineEndings("\n").Split('\n')
            .SelectMany(line => Break(line, style, maximumWidth))];
        Width = Lines.Max(line => Measure(line).Width);
        LineHeight = Lines.Max(line => Measure(line).Height);
    }

    /// <summary>Gets the label as the caller wrote it.</summary>
    internal string Text { get; }
    internal ImmutableArray<TextLine> Lines { get; }
    internal double Width { get; }
    internal double LineHeight { get; }

    /// <summary>Gives the space that a line takes, relative to the start of its baseline.</summary>
    internal static RectD Measure(TextLine line)
    {
        // Include overhangs and fallback glyphs as well as the advance and the font's line metrics.
        var ink = line.InkBounds.GetValueOrDefault();
        double left = Math.Min(0, ink.Left);
        double top = Math.Min(-line.Ascent, ink.Top);
        return new(left, top, Math.Max(line.Advance, ink.Right) - left, Math.Max(line.Descent, ink.Bottom) - top);
    }

    private static List<TextLine> Break(string text, TextStyle style, double maximumWidth)
    {
        var whole = TextLayout.SingleLine(text, style);
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (Measure(whole).Width <= maximumWidth || words.Length == 0)
        {
            return [whole];
        }

        // A word that is too wide on its own keeps its full width.
        List<TextLine> lines = [];
        var line = TextLayout.SingleLine(words[0], style);
        foreach (string word in words.Skip(1))
        {
            var longer = TextLayout.SingleLine(line.Text + ' ' + word, style);
            if (Measure(longer).Width <= maximumWidth)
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
