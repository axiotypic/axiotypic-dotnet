// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>A value over two inputs, drawn as a surface in a box with three axes. Make one with <c>Plots.Surface</c>.</summary>
/// <remarks>
/// <para>
/// A surface shows a shape, but it hides part of itself and its values are hard to read. Use <c>Mark.Contours</c> if the reader
/// needs values.
/// </para>
/// <para>
/// A surface never changes, and threads can share one. Each method returns a new one that shares the values. Two surfaces are equal
/// when they have equal values at equal positions, equal axes, and the same view and color.
/// </para>
/// </remarks>
public sealed class SurfacePanel : IContentSource
{
    /// <summary>The key of the table with a row for each grid position.</summary>
    internal const string TableKey = "surface";

    private SurfacePanel(ContourGrid grid)
    {
        Grid = grid;
    }

    // The public methods change only the copy.
    private SurfacePanel(SurfacePanel other)
    {
        Grid = other.Grid;
        X = other.X;
        Y = other.Y;
        Z = other.Z;
        Turn = other.Turn;
        Elevation = other.Elevation;
        Color = other.Color;
    }

    internal ContourGrid Grid { get; }

    /// <summary>Gets the axis of the first input, or null for the default.</summary>
    internal Axis? X { get; private init; }

    /// <summary>Gets the axis of the second input, or null for the default.</summary>
    internal Axis? Y { get; private init; }

    /// <summary>Gets the axis of the values, or null for the default.</summary>
    internal Axis? Z { get; private init; }

    internal double Turn { get; private init; } = 30;

    internal double Elevation { get; private init; } = 30;

    /// <summary>Gets the color that the caller chose, or null for the default.</summary>
    internal Rgba32? Color { get; private init; }

    internal static SurfacePanel Create(ContourGrid grid) => new(grid);

    /// <summary>Returns a surface with this axis for the first input, in place of any earlier one.</summary>
    /// <remarks>
    /// <para>
    /// Use a linear, logarithmic or square-root axis, in either direction. Preparation reports any other as
    /// <see cref="PlotDiagnosticCode.AxisTypeMismatch"/>, and also an axis with minor ticks. By default the axis is linear.
    /// </para>
    /// <para>
    /// The automatic limits are the first and the last position, with no margin unless you set one with
    /// <see cref="Axis.WithMargin"/>. Fixed limits cut the surface where it leaves them. The box always has a faint line at each
    /// tick, so <see cref="Axis.WithGridLines"/> has no effect.
    /// </para>
    /// </remarks>
    /// <param name="axis">The axis.</param>
    /// <exception cref="ArgumentNullException"><paramref name="axis"/> is null.</exception>
    public SurfacePanel WithX(Axis axis)
    {
        ArgumentNullException.ThrowIfNull(axis);
        return new(this) { X = axis };
    }

    /// <summary>Returns a surface with this axis for the second input, in place of any earlier one.</summary>
    /// <inheritdoc cref="WithX"/>
    public SurfacePanel WithY(Axis axis)
    {
        ArgumentNullException.ThrowIfNull(axis);
        return new(this) { Y = axis };
    }

    /// <summary>Returns a surface with this vertical axis for the values, in place of any earlier one.</summary>
    /// <remarks>
    /// <para>
    /// Use a linear, logarithmic or square-root axis, in either direction. Preparation reports any other as
    /// <see cref="PlotDiagnosticCode.AxisTypeMismatch"/>, and also an axis with minor ticks. By default the axis is linear, and has a
    /// margin of 5% beyond the lowest and the highest value.
    /// </para>
    /// <para>
    /// Fixed limits cut the surface where it leaves them. If they leave out a value, the layout has one
    /// <see cref="PlotDiagnosticCode.OutsideLimits"/> warning. The box always has a faint line at each tick, so
    /// <see cref="Axis.WithGridLines"/> has no effect.
    /// </para>
    /// </remarks>
    /// <param name="axis">The axis.</param>
    /// <exception cref="ArgumentNullException"><paramref name="axis"/> is null.</exception>
    public SurfacePanel WithZ(Axis axis)
    {
        ArgumentNullException.ThrowIfNull(axis);
        return new(this) { Z = axis };
    }

    /// <summary>Returns a surface seen from another direction. By default both angles are 30 degrees.</summary>
    /// <remarks>
    /// A view can hide the lowest or the highest point behind the rest of the surface. The summary gives the positions of both. An
    /// axis that points toward the reader has no room for its labels, and layout then reports
    /// <see cref="PlotDiagnosticCode.NotEnoughSpace"/>.
    /// </remarks>
    /// <param name="turn">
    /// How far to turn the box clockwise, seen from above, in degrees. At zero, x runs to the right and y runs away from the reader.
    /// </param>
    /// <param name="elevation">The height of the eye above the floor in degrees, from 0 up to but not including 90.</param>
    /// <exception cref="ArgumentOutOfRangeException">The turn is not finite, or the elevation is outside its range.</exception>
    public SurfacePanel WithView(double turn, double elevation)
    {
        _ = new SurfaceView(turn, elevation);
        return new(this) { Turn = turn, Elevation = elevation };
    }

    /// <summary>Returns a surface with this color in both themes. The lines on it take a darker shade.</summary>
    /// <param name="color">An opaque sRGB color. The default is a light blue.</param>
    /// <exception cref="ArgumentException">The color is not opaque, so it would show the hidden part of the surface.</exception>
    public SurfacePanel WithColor(Rgba32 color)
    {
        return color.A == byte.MaxValue
            ? new(this) { Color = color }
            : throw new ArgumentException("Use an opaque color. Another one would show the hidden part of the surface.", nameof(color));
    }

    /// <summary>Describes the surface as a figure of its own, which has no title.</summary>
    /// <inheritdoc cref="Figure.ToContent(ContentOptions)"/>
    public RichContent ToContent(ContentOptions options) => Figure.Single(this).ToContent(options);

    /// <summary>Writes the summary of the surface as text. If the surface has problems, writes those instead.</summary>
    /// <remarks>This prepares the surface, which reads every value. It does not lay the surface out.</remarks>
    public override string ToString() => Figure.Single(this).ToString();

    /// <summary>Says whether another surface has equal values at equal positions, equal axes, and the same view and color.</summary>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is SurfacePanel other
                && Turn.Equals(other.Turn)
                && Elevation.Equals(other.Elevation)
                && Color == other.Color
                && Equals(X, other.X)
                && Equals(Y, other.Y)
                && Equals(Z, other.Z)
                && Grid == other.Grid);
    }

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Grid, X, Y, Z, Turn, Elevation, Color);
}
