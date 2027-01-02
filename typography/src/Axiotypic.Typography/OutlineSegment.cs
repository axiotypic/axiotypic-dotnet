// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Typography;

/// <summary>
/// One step of a contour, in unscaled font units with y pointing up. It ends at (<see cref="X"/>, <see cref="Y"/>). A
/// quadratic uses the first control point, and a cubic uses both. A control point that is not used is zero.
/// </summary>
/// <remarks>
/// <see cref="FontFace.GetOutline"/> makes these values, and <see cref="GlyphOutline.Segments"/> holds them. Read
/// <see cref="Kind"/> first, because a control point at zero can also be a real one. Two segments are equal if all their
/// properties are equal. The default value is a move to (0, 0). <c>System.Text.Json</c> can write a segment, but reading
/// one throws a <see cref="NotSupportedException"/>.
/// </remarks>
public readonly record struct OutlineSegment : IJsonOnDeserializing
{
    internal OutlineSegment(
        OutlineSegmentKind kind, double x, double y, double control1X, double control1Y, double control2X, double control2Y)
    {
        Kind = kind;
        X = x;
        Y = y;
        Control1X = control1X;
        Control1Y = control1Y;
        Control2X = control2X;
        Control2Y = control2Y;
    }

    /// <summary>Gets what the step does.</summary>
    public OutlineSegmentKind Kind { get; }

    /// <summary>Gets the horizontal position of the end.</summary>
    public double X { get; }

    /// <summary>Gets the vertical position of the end.</summary>
    public double Y { get; }

    /// <summary>Gets the horizontal position of the first control point.</summary>
    public double Control1X { get; }

    /// <summary>Gets the vertical position of the first control point.</summary>
    public double Control1Y { get; }

    /// <summary>Gets the horizontal position of the second control point.</summary>
    public double Control2X { get; }

    /// <summary>Gets the vertical position of the second control point.</summary>
    public double Control2Y { get; }

    // Without this, a read would ignore the JSON and give the default value, because no property can be set.
    void IJsonOnDeserializing.OnDeserializing()
    {
        throw new NotSupportedException("Only a font makes an OutlineSegment. Read the JSON into a type of your own.");
    }
}
