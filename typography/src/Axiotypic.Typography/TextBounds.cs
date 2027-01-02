// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Typography;

/// <summary>
/// The edges of a text, in the units of the page. They count from the start of the baseline, with y pointing down, so
/// <paramref name="Top"/> is negative above the baseline.
/// </summary>
/// <remarks>
/// <see cref="TextLine.InkBounds"/> has the edges of what a line paints, and <see cref="TextLine.LayoutBounds"/> those of
/// the space that it needs. The constructor accepts any numbers and does not put the edges in order.
/// </remarks>
/// <param name="Left">The left edge. It is negative if the text starts before the first pen position.</param>
/// <param name="Top">The top edge.</param>
/// <param name="Right">The right edge. It can lie beyond the last pen position.</param>
/// <param name="Bottom">The bottom edge.</param>
public readonly record struct TextBounds(double Left, double Top, double Right, double Bottom)
{
    /// <summary>The distance from <see cref="Left"/> to <see cref="Right"/>.</summary>
    /// <remarks>
    /// It is negative if the right edge is to the left of the left edge, and infinite if a <see cref="double"/> cannot hold
    /// the distance between two finite edges.
    /// </remarks>
    [JsonIgnore]
    public double Width => Right - Left;

    /// <summary>The distance from <see cref="Top"/> down to <see cref="Bottom"/>.</summary>
    /// <remarks>
    /// It is negative if the bottom edge is above the top edge, and infinite if a <see cref="double"/> cannot hold the
    /// distance between two finite edges.
    /// </remarks>
    [JsonIgnore]
    public double Height => Bottom - Top;
}
