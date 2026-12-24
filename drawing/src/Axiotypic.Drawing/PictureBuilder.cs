// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>Records what to paint, then makes a <see cref="Picture"/> from it.</summary>
/// <remarks>
/// <para>
/// Later marks cover earlier ones. The builder copies the points and rectangles that it is given. It leaves out marks
/// that plainly paint nothing, such as an empty path, a fill whose points are all in line, a transparent color or a pen
/// with no width.
/// </para>
/// <para>
/// A method that takes a span has an overload that takes an array. F# needs it for an array written inside the call.
/// </para>
/// <para>Use a builder from one thread at a time. A call that throws an exception records nothing.</para>
/// </remarks>
public sealed class PictureBuilder
{
    private readonly SizeD _size;
    private readonly List<PictureCommand> _commands = [];
    private RectD? _inkBounds;

    /// <summary>Creates an empty builder.</summary>
    /// <param name="size">The size of the page. Marks can lie outside it.</param>
    public PictureBuilder(SizeD size)
    {
        _size = size;
    }

    /// <summary>Fills a rectangle.</summary>
    /// <remarks>
    /// Use <see cref="FillRectangles(RectD[], Rgba32)"/> for rectangles that touch. Drawn one at a time, a faint line
    /// can show between them.
    /// </remarks>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void FillRectangle(RectD rectangle, Rgba32 color)
    {
        FillRectangles([rectangle], color);
    }

    /// <summary>Fills all the rectangles as one path, so no line shows where two of them meet.</summary>
    /// <remarks>Where rectangles overlap, a color that is partly transparent is painted once.</remarks>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void FillRectangles(ReadOnlySpan<RectD> rectangles, Rgba32 color)
    {
        // They all run the same way round, so the nonzero rule fills an overlap instead of making a hole.
        var path = new PathBuilder();
        foreach (var rectangle in rectangles)
        {
            if (rectangle is { Width: > 0, Height: > 0 })
            {
                path.MoveTo(new(rectangle.X, rectangle.Y));
                path.LineTo(new(rectangle.Right, rectangle.Y));
                path.LineTo(new(rectangle.Right, rectangle.Bottom));
                path.LineTo(new(rectangle.X, rectangle.Bottom));
                path.Close();
            }
        }

        FillPath(path.Build(), color);
    }

    /// <inheritdoc cref="FillRectangles(ReadOnlySpan{RectD}, Rgba32)"/>
    public void FillRectangles(RectD[] rectangles, Rgba32 color)
    {
        ArgumentNullException.ThrowIfNull(rectangles);

        FillRectangles(rectangles.AsSpan(), color);
    }

    /// <summary>Fills a path by its <see cref="Path2D.FillRule"/>. An open contour is filled as if it were closed.</summary>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void FillPath(Path2D path, Rgba32 color)
    {
        ArgumentNullException.ThrowIfNull(path);

        Add(new PictureCommand.Fill(path, color), Ink.OfFill(path, color));
    }

    /// <summary>Draws along a path.</summary>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void DrawPath(Path2D path, Pen pen)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(pen);

        Add(new PictureCommand.Stroke(path, pen), Ink.OfStroke(path, pen));
    }

    /// <summary>Draws a straight line.</summary>
    /// <remarks>If the two points are the same, the line shows only as the cap of the pen.</remarks>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void DrawLine(PointD start, PointD end, Pen pen)
    {
        DrawPolyline([start, end], pen);
    }

    /// <summary>Draws straight lines from each point to the next. It does not join the last point to the first.</summary>
    /// <remarks>Fewer than two points draw nothing.</remarks>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void DrawPolyline(ReadOnlySpan<PointD> points, Pen pen)
    {
        ArgumentNullException.ThrowIfNull(pen);

        if (points.Length >= 2)
        {
            var commands = new PathCommand[points.Length];
            commands.AsSpan().Fill(PathCommand.Line);
            commands[0] = PathCommand.Move;
            DrawPath(new Path2D(commands, points.ToArray(), FillRule.NonZero), pen);
        }
    }

    /// <inheritdoc cref="DrawPolyline(ReadOnlySpan{PointD}, Pen)"/>
    public void DrawPolyline(PointD[] points, Pen pen)
    {
        ArgumentNullException.ThrowIfNull(points);

        DrawPolyline(points.AsSpan(), pen);
    }

    /// <summary>Fills a copy of one shape at each position.</summary>
    /// <remarks>
    /// The origin of the shape goes to each position. The picture holds the shape once, however many positions there are.
    /// </remarks>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32 fill)
    {
        ArgumentNullException.ThrowIfNull(symbol);

        AddSymbols(symbol, positions, fill, null);
    }

    /// <inheritdoc cref="DrawSymbols(Path2D, ReadOnlySpan{PointD}, Rgba32)"/>
    public void DrawSymbols(Path2D symbol, PointD[] positions, Rgba32 fill)
    {
        ArgumentNullException.ThrowIfNull(positions);

        DrawSymbols(symbol, positions.AsSpan(), fill);
    }

    /// <summary>Fills and outlines a copy of one shape at each position.</summary>
    /// <remarks>
    /// The origin of the shape goes to each position. The picture holds the shape once, however many positions there are.
    /// Each copy is finished before the next, so a later one covers the outline of an earlier one. To draw only the
    /// outline, fill with <see cref="Colors.Transparent"/>.
    /// </remarks>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32 fill, Pen outline)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        ArgumentNullException.ThrowIfNull(outline);

        AddSymbols(symbol, positions, fill, outline);
    }

    /// <inheritdoc cref="DrawSymbols(Path2D, ReadOnlySpan{PointD}, Rgba32, Pen)"/>
    public void DrawSymbols(Path2D symbol, PointD[] positions, Rgba32 fill, Pen outline)
    {
        ArgumentNullException.ThrowIfNull(positions);

        DrawSymbols(symbol, positions.AsSpan(), fill, outline);
    }

    /// <summary>Places another picture in this one.</summary>
    /// <param name="picture">The picture to place. It is not cut off at its page.</param>
    /// <param name="transform">The transform from <paramref name="picture"/> to this one.</param>
    /// <exception cref="ArgumentException"><paramref name="transform"/> has no inverse.</exception>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void DrawPicture(Picture picture, Affine2D transform)
    {
        AddPicture(picture, transform, null);
    }

    /// <summary>Places the part of another picture that lies inside a rectangle.</summary>
    /// <param name="picture">The picture to place.</param>
    /// <param name="transform">The transform from <paramref name="picture"/> to this one.</param>
    /// <param name="clip">
    /// The part to show, in the coordinates of <paramref name="picture"/>. The transform moves and turns it too.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="transform"/> has no inverse.</exception>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void DrawPicture(Picture picture, Affine2D transform, RectD clip)
    {
        AddPicture(picture, transform, clip);
    }

    /// <summary>Makes a picture from everything recorded so far.</summary>
    /// <remarks>The builder can carry on. Later marks do not affect the pictures that it has made.</remarks>
    public Picture Build()
    {
        return new(_size, _inkBounds, [.. _commands]);
    }

    /// <summary>Places the outlines of a text, and records the text beside them.</summary>
    /// <param name="outlines">The outlines, measured from the start of the baseline.</param>
    /// <param name="baseline">Where the baseline starts.</param>
    /// <param name="text">The original text. It can hold characters that a file format does not allow.</param>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    internal void DrawOutlinedText(Picture outlines, PointD baseline, string text)
    {
        var place = Affine2D.Translation(baseline.X, baseline.Y);
        Add(new PictureCommand.Nested(outlines, place, null, text), Ink.OfNested(outlines, place, null));
    }

    private void AddSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32 fill, Pen? outline)
    {
        var filled = Ink.OfFill(symbol, fill);
        var outlined = outline is null ? null : Ink.OfStroke(symbol, outline);
        var ink = Ink.OfCopies(Ink.Union(filled, outlined), positions);
        if (ink is not null)
        {
            Add(
                new PictureCommand.Symbols(
                    symbol,
                    [.. positions],
                    filled is null ? null : fill,
                    outlined is null ? null : outline),
                ink);
        }
    }

    private void AddPicture(Picture picture, Affine2D transform, RectD? clip)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (!transform.TryInvert(out _))
        {
            throw new ArgumentException(
                "Use a transform that has an inverse. In C#, default(Affine2D) has none. Start from Affine2D.Identity.",
                nameof(transform));
        }

        Add(new PictureCommand.Nested(picture, transform, clip), Ink.OfNested(picture, transform, clip));
    }

    private void Add(PictureCommand command, RectD? ink)
    {
        if (ink is not null)
        {
            // Find the bounds first, so that a failure adds nothing.
            _inkBounds = Ink.Union(_inkBounds, ink);
            _commands.Add(command);
        }
    }
}
