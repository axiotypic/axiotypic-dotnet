// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>The shape of a stroke where two parts of a contour meet at an angle.</summary>
public enum LineJoin
{
    /// <summary>
    /// Extend the outer edges until they meet in a point. Where the point would pass the <see cref="Pen.MiterLimit"/>,
    /// use <see cref="Bevel"/>.
    /// </summary>
    Miter,

    /// <summary>Round the corner off with part of a disc.</summary>
    Round,

    /// <summary>Cut the corner off with a straight edge.</summary>
    Bevel,
}
