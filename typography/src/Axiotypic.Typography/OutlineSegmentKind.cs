// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography;

/// <summary>What one step of a glyph outline does.</summary>
public enum OutlineSegmentKind
{
    /// <summary>Starts a contour.</summary>
    Move,

    /// <summary>Draws a straight line.</summary>
    Line,

    /// <summary>Draws a curve with one control point.</summary>
    Quadratic,

    /// <summary>Draws a curve with two control points.</summary>
    Cubic,

    /// <summary>Joins the contour back to its start with a straight line.</summary>
    Close,
}
