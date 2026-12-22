// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>Decides which points are inside a path whose contours overlap or nest.</summary>
public enum FillRule
{
    /// <summary>
    /// Count each crossing in one direction as +1 and in the other as -1. A point is inside unless the total is zero.
    /// An inner contour makes a hole only if it runs the opposite way to the outer one.
    /// </summary>
    NonZero,

    /// <summary>
    /// A point is inside if a line from it to the outside crosses the path an odd number of times. An inner contour
    /// makes a hole whichever way it runs.
    /// </summary>
    EvenOdd,
}
