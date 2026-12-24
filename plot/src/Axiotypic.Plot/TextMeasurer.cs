// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography;

namespace Axiotypic.Plot;

/// <summary>Says how much room a line of text needs. The layout asks nothing else about text.</summary>
internal abstract class TextMeasurer
{
    /// <summary>Gets the height above the baseline that every line needs.</summary>
    public abstract double Ascent { get; }

    /// <summary>Gets the depth below the baseline that every line needs, as a positive distance.</summary>
    public abstract double Descent { get; }

    /// <summary>Returns the length of a line of text.</summary>
    public abstract double Measure(string text);
}

/// <summary>Estimates the room for text from the size of its style alone.</summary>
/// <remarks>
/// Labels have no ink yet, so nothing shows if the estimate is a little wrong. The change that draws them measures the glyphs
/// that it draws.
/// </remarks>
internal sealed class EstimatedTextMeasurer(TextStyle style) : TextMeasurer
{
    // Shares of the em size. DejaVu Sans has digits 0.636 wide, an ascent of 0.928 and a descent of 0.236. Its capital
    // letters are up to 0.99 wide and its narrowest letters 0.28, so a title can be some way off.
    private const double Advance = 0.65;
    private const double AscentShare = 0.93;
    private const double DescentShare = 0.24;

    public override double Ascent => AscentShare * style.Size;

    public override double Descent => DescentShare * style.Size;

    public override double Measure(string text)
    {
        return text.EnumerateRunes().Count() * (Advance * style.Size);
    }
}
