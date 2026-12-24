// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;
using Axiotypic.Typography;

namespace Axiotypic.Plot;

/// <summary>Says how much room a line of text needs, what is wrong with it, and how to draw it.</summary>
internal abstract class TextMeasurer
{
    /// <summary>Gets the height above the baseline that every line needs.</summary>
    public abstract double Ascent { get; }

    /// <summary>Gets the depth below the baseline that every line needs, as a positive distance.</summary>
    public abstract double Descent { get; }

    /// <summary>Returns the length of a line of text.</summary>
    public abstract double Measure(string text);

    /// <summary>Returns the problems with a text, or none for a measurer that knows only lengths.</summary>
    public virtual TextProblems FindProblems(string text)
    {
        return new([], StopsLayout: false);
    }

    /// <summary>Draws a text in its place. A measurer that knows only lengths draws nothing.</summary>
    public virtual void Draw(PictureBuilder picture, PlacedLabel label)
    {
    }
}

/// <summary>What is wrong with one text.</summary>
/// <param name="Items">The problems, in the order of the text.</param>
/// <param name="StopsLayout">Whether the figure cannot be drawn. If not, the text shows a replacement for each problem.</param>
internal readonly record struct TextProblems(ImmutableArray<TextDiagnostic> Items, bool StopsLayout);
