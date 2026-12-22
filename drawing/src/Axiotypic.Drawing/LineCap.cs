// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>The shape of a stroke at the two ends of an open contour, and at the ends of each dash.</summary>
public enum LineCap
{
    /// <summary>Stop at the end point, with a square edge. A contour with no length draws nothing.</summary>
    Butt,

    /// <summary>Add half a disc beyond the end point. A contour with no length draws a dot.</summary>
    Round,

    /// <summary>Go on for half the width beyond the end point. A contour with no length draws a square.</summary>
    Square,
}
