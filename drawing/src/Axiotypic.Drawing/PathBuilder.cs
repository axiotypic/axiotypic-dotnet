// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>Records lines and curves, then makes a <see cref="Path2D"/> from them.</summary>
/// <remarks>
/// Start each contour with <see cref="MoveTo"/>, including one that follows <see cref="Close"/>. A move with nothing
/// drawn after it leaves no trace. Use a builder from one thread at a time.
/// </remarks>
public sealed class PathBuilder
{
    // An eighth of a circle of radius 1 runs from (1, 0) to (Diagonal, Diagonal). Its control points are
    // (1, Handle) and (Far, Near), where Handle is 4/3 of the tangent of a sixteenth of a half turn. Constants keep
    // the points the same on every platform.
    private const double Diagonal = 0.7071067811865476;
    private const double Handle = 0.265216489839544;
    private const double Far = Diagonal * (1 + Handle);
    private const double Near = Diagonal * (1 - Handle);

    private readonly List<PathCommand> _commands = [];
    private readonly List<PointD> _points = [];
    private readonly FillRule _fillRule;
    private PointD? _pendingStart;
    private bool _isDrawing;

    /// <summary>Creates an empty builder that uses <see cref="FillRule.NonZero"/>.</summary>
    public PathBuilder()
        : this(FillRule.NonZero)
    {
    }

    /// <summary>Creates an empty builder that uses the given fill rule.</summary>
    /// <param name="fillRule">Decides which points are inside when contours overlap or nest.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fillRule"/> is not a known rule.</exception>
    public PathBuilder(FillRule fillRule = FillRule.NonZero)
    {
        if (fillRule is not (FillRule.NonZero or FillRule.EvenOdd))
        {
            throw new ArgumentOutOfRangeException(nameof(fillRule), fillRule, "Use a known fill rule.");
        }

        _fillRule = fillRule;
    }

    /// <summary>Starts a contour. It leaves any contour before it open, unless that one was closed.</summary>
    public void MoveTo(PointD start)
    {
        _pendingStart = start;
        _isDrawing = false;
    }

    /// <summary>Draws a straight line from the current position.</summary>
    /// <exception cref="InvalidOperationException">No contour has been started.</exception>
    public void LineTo(PointD end)
    {
        Draw(PathCommand.Line);
        _points.Add(end);
    }

    /// <summary>Draws a curve with one control point from the current position.</summary>
    /// <exception cref="InvalidOperationException">No contour has been started.</exception>
    public void QuadraticTo(PointD control, PointD end)
    {
        Draw(PathCommand.Quadratic);
        _points.Add(control);
        _points.Add(end);
    }

    /// <summary>Draws a curve with two control points from the current position.</summary>
    /// <exception cref="InvalidOperationException">No contour has been started.</exception>
    public void CubicTo(PointD control1, PointD control2, PointD end)
    {
        Draw(PathCommand.Cubic);
        _points.Add(control1);
        _points.Add(control2);
        _points.Add(end);
    }

    /// <summary>Joins the contour back to its start.</summary>
    /// <remarks>Closing right after a move records a single point, which a stroke with round ends draws as a dot.</remarks>
    /// <exception cref="InvalidOperationException">No contour has been started.</exception>
    public void Close()
    {
        Draw(PathCommand.Close);
        _isDrawing = false;
    }

    /// <summary>Adds a closed rectangle as a contour of its own.</summary>
    /// <remarks>
    /// The contour starts at the top left and runs clockwise on the page, as SVG draws a rectangle. It therefore adds to
    /// another clockwise contour under <see cref="FillRule.NonZero"/> and cuts a hole under <see cref="FillRule.EvenOdd"/>.
    /// A rectangle with no width or no height is still recorded. It fills nothing, but a stroke can show it as a line or
    /// a dot.
    /// </remarks>
    public void AddRectangle(RectD rectangle)
    {
        MoveTo(new(rectangle.X, rectangle.Y));
        LineTo(new(rectangle.Right, rectangle.Y));
        LineTo(new(rectangle.Right, rectangle.Bottom));
        LineTo(new(rectangle.X, rectangle.Bottom));
        Close();
    }

    /// <summary>Adds a closed circle as a contour of its own.</summary>
    /// <remarks>
    /// This records the same contour as <see cref="AddEllipse"/> with two equal radii. A circle with no radius is still
    /// recorded. It fills nothing, but a stroke with round or square ends shows it as a dot.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The radius is negative or not finite, or the circle reaches too far for a coordinate.
    /// </exception>
    public void AddCircle(PointD center, double radius)
    {
        CheckCircle(center, radius);
        AddEllipse(center, radius, radius);
    }

    /// <summary>Adds a closed ellipse as a contour of its own. Equal radii give a circle.</summary>
    /// <remarks>
    /// Eight cubic curves approximate the ellipse. For a circle, the approximation error is below 0.0005% of the
    /// radius before rounding the coordinates. Far from the origin, rounding can hide a small radius.
    /// The contour starts at the right and runs clockwise on the page, so it adds to another clockwise contour under
    /// <see cref="FillRule.NonZero"/> and cuts a hole under <see cref="FillRule.EvenOdd"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A radius is negative or not finite, or the ellipse reaches too far for a coordinate.
    /// </exception>
    public void AddEllipse(PointD center, double radiusX, double radiusY)
    {
        // Check the whole ellipse first, so that a failure adds nothing.
        _ = Finite.Length(radiusX);
        _ = Finite.Length(radiusY);
        Finite.Edge(Math.Abs(center.X) + radiusX, radiusX);
        Finite.Edge(Math.Abs(center.Y) + radiusY, radiusY);

        AddEllipseContour(
            new(center.X - radiusX, center.Y - radiusY), center, new(center.X + radiusX, center.Y + radiusY), radiusX, radiusY);
    }

    /// <summary>Makes a path from everything recorded so far.</summary>
    /// <remarks>The builder can carry on. Later changes do not affect the paths that it has made.</remarks>
    /// <exception cref="OverflowException">The path is too wide or tall to have finite bounds.</exception>
    public Path2D Build()
    {
        return new([.. _commands], [.. _points], _fillRule);
    }

    /// <summary>Throws the exceptions that <see cref="AddCircle"/> documents.</summary>
    internal static void CheckCircle(PointD center, double radius)
    {
        _ = Finite.Length(radius);
        if (!double.IsFinite(Math.Max(Math.Abs(center.X), Math.Abs(center.Y)) + radius))
        {
            throw new ArgumentOutOfRangeException(
                nameof(radius), radius, "Use a smaller radius. The circle reaches too far for a coordinate.");
        }
    }

    /// <summary>Adds the ellipse that touches all four sides of a rectangle, even where its center has to be rounded.</summary>
    internal void AddInscribedEllipse(RectD bounds)
    {
        var (radiusX, radiusY) = (bounds.Width / 2, bounds.Height / 2);
        AddEllipseContour(
            new(bounds.X, bounds.Y),
            new(bounds.X + radiusX, bounds.Y + radiusY),
            new(bounds.Right, bounds.Bottom),
            radiusX,
            radiusY);
    }

    private void AddEllipseContour(PointD topLeft, PointD center, PointD bottomRight, double radiusX, double radiusY)
    {
        MoveTo(At(0, 1, 0));
        for (var quarter = 0; quarter < 4; quarter++)
        {
            CubicTo(At(quarter, 1, Handle), At(quarter, Far, Near), At(quarter, Diagonal, Diagonal));
            CubicTo(At(quarter, Near, Far), At(quarter, Handle, 1), At(quarter, 0, 1));
        }

        Close();

        PointD At(int quarter, double x, double y)
        {
            (x, y) = quarter switch
            {
                0 => (x, y),
                1 => (-y, x),
                2 => (-x, -y),
                _ => (y, -x),
            };
            return new(
                Between(topLeft.X, center.X, bottomRight.X, radiusX, x), Between(topLeft.Y, center.Y, bottomRight.Y, radiusY, y));
        }

        // The center can round as far as an edge. Take the edges as they are, and keep the other points between them.
        static double Between(double low, double middle, double high, double radius, double unit)
        {
            return unit switch
            {
                1 => high,
                -1 => low,
                _ => Math.Clamp(middle + (radius * unit), low, high),
            };
        }
    }

    private void Draw(PathCommand command)
    {
        if (_pendingStart is { } start)
        {
            _commands.Add(PathCommand.Move);
            _points.Add(start);
            _pendingStart = null;
            _isDrawing = true;
        }
        else if (!_isDrawing)
        {
            throw new InvalidOperationException("Call MoveTo to start a contour first.");
        }

        _commands.Add(command);
    }
}
