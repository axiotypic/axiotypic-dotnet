// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography;

/// <summary>
/// One step of a contour, in unscaled font units with y pointing up. It ends at (<paramref name="X"/>,
/// <paramref name="Y"/>). A quadratic uses the first control point, and a cubic uses both. A control point that is not
/// used is zero.
/// </summary>
/// <param name="Kind">What the step does.</param>
/// <param name="X">The horizontal position of the end.</param>
/// <param name="Y">The vertical position of the end.</param>
/// <param name="Control1X">The horizontal position of the first control point.</param>
/// <param name="Control1Y">The vertical position of the first control point.</param>
/// <param name="Control2X">The horizontal position of the second control point.</param>
/// <param name="Control2Y">The vertical position of the second control point.</param>
public readonly record struct OutlineSegment(
    OutlineSegmentKind Kind,
    double X,
    double Y,
    double Control1X,
    double Control1Y,
    double Control2X,
    double Control2Y);
