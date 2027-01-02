// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Text;

/// <summary>Says which point along a line's advance goes at the anchor.</summary>
/// <remarks>
/// Alignment uses <see cref="Typography.TextLine.Advance"/>, which runs from the first pen position to the next and
/// includes trailing spaces. Bearings and italic overhangs can extend beyond it.
/// </remarks>
public enum TextAlignment
{
    /// <summary>The baseline starts at the anchor. This is the default.</summary>
    Left = 0,

    /// <summary>The midpoint of the advance sits on the anchor.</summary>
    Center = 1,

    /// <summary>The end of the advance sits on the anchor.</summary>
    Right = 2,
}
