// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Internal.Fonts;

/// <summary>
/// The edges of the space that a glyph takes, in the coordinates of its points. A TrueType reader numbers four points
/// at these edges after the points of the glyph. They are called phantom points, and a composite can align a component
/// by one of them.
/// </summary>
/// <param name="Left">The horizontal position that belongs at the pen.</param>
/// <param name="Right">The horizontal position of the next pen.</param>
/// <param name="Top">The vertical position that belongs at the pen in vertical text.</param>
/// <param name="Bottom">The vertical position of the next pen in vertical text.</param>
internal readonly record struct GlyphMetrics(int Left, int Right, int Top, int Bottom)
{
    /// <summary>The number of phantom points.</summary>
    public const int PointCount = 4;

    /// <summary>Gets a phantom point, by its place after the last point of the glyph.</summary>
    public Point GetPoint(int index)
    {
        return index switch
        {
            0 => new(Left, 0, true),
            1 => new(Right, 0, true),
            2 => new(0, Top, true),
            _ => new(0, Bottom, true),
        };
    }
}
