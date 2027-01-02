// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Drawing;

/// <summary>Records what to paint, then makes a <see cref="Picture"/> from it.</summary>
/// <remarks>
/// <para>
/// Later marks cover earlier ones. The builder copies the points, rectangles and item numbers it receives. It leaves out marks
/// that plainly paint nothing, such as an empty path, a fill whose points are all in line, a transparent color or a pen
/// with no width.
/// </para>
/// <para>
/// A method that takes a span has an overload that takes an array. F# needs it for an array written inside the call.
/// </para>
/// <para>
/// The methods with <c>Numbered</c> in their names take item numbers, which say what each shape stands for, such as a row of a
/// table. Shapes with the same number show the same item. The numbers do not change how the picture looks. A
/// <see cref="PictureSink"/> receives them.
/// </para>
/// <para>Use a builder from one thread at a time. A call that throws an exception records nothing.</para>
/// </remarks>
public sealed class PictureBuilder
{
    private readonly SizeD _size;
    private readonly List<PictureCommand> _commands = [];
    private readonly List<PicturePart> _parts = [];
    private readonly List<Picture> _hidden = [];
    private bool _hasNames;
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
    /// <remarks>
    /// Overlaps receive the color once. Rectangles whose opposite edges round to the same coordinate are skipped.
    /// </remarks>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void FillRectangles(ReadOnlySpan<RectD> rectangles, Rgba32 color)
    {
        if (color.A == 0)
        {
            return;
        }

        // Count the contours first so both arrays can go straight into the path without growing or copying.
        var count = 0;
        foreach (var rectangle in rectangles)
        {
            if (HasArea(rectangle))
            {
                count++;
            }
        }

        if (count == 0)
        {
            return;
        }

        ReadOnlySpan<PathCommand> contour =
            [PathCommand.Move, PathCommand.Line, PathCommand.Line, PathCommand.Line, PathCommand.Close];
        var commands = new PathCommand[checked(count * contour.Length)];
        var points = new PointD[checked(count * 4)];
        var i = 0;
        foreach (var rectangle in rectangles)
        {
            if (HasArea(rectangle))
            {
                contour.CopyTo(commands.AsSpan(i * contour.Length));
                points[4 * i] = new(rectangle.X, rectangle.Y);
                points[(4 * i) + 1] = new(rectangle.Right, rectangle.Y);
                points[(4 * i) + 2] = new(rectangle.Right, rectangle.Bottom);
                points[(4 * i) + 3] = new(rectangle.X, rectangle.Bottom);
                i++;
            }
        }

        // The contours run the same way round, so the nonzero rule fills an overlap.
        FillPath(new Path2D(commands, points, FillRule.NonZero), color);

        // Test the coordinates we record. Far from the origin even a positive width can round away.
        static bool HasArea(RectD rectangle) => rectangle.X < rectangle.Right && rectangle.Y < rectangle.Bottom;
    }

    /// <inheritdoc cref="FillRectangles(ReadOnlySpan{RectD}, Rgba32)"/>
    public void FillRectangles(RectD[] rectangles, Rgba32 color)
    {
        ArgumentNullException.ThrowIfNull(rectangles);

        FillRectangles(rectangles.AsSpan(), color);
    }

    /// <summary>Draws the outline of a rectangle. The stroke is centered on the edges.</summary>
    /// <remarks>
    /// Dashes start at the top left and run clockwise. A rectangle with no width or no height shows as a line. One with
    /// neither shows only as the cap of the pen.
    /// </remarks>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void DrawRectangle(RectD rectangle, Pen pen)
    {
        ArgumentNullException.ThrowIfNull(pen);

        if (pen.IsVisible)
        {
            var path = new PathBuilder();
            path.AddRectangle(rectangle);
            DrawPath(path.Build(), pen);
        }
    }

    /// <summary>Fills the ellipse that touches all four sides of a rectangle.</summary>
    /// <remarks>
    /// The curve is that of <see cref="PathBuilder.AddEllipse"/>. An ellipse with no width or no height paints nothing.
    /// </remarks>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void FillEllipse(RectD bounds, Rgba32 color)
    {
        if (color.A > 0)
        {
            FillPath(Ellipse(bounds), color);
        }
    }

    /// <summary>Draws the outline of the ellipse that touches all four sides of a rectangle.</summary>
    /// <remarks>
    /// The stroke is centered on the curve of <see cref="PathBuilder.AddEllipse"/>, so half its width lies outside the
    /// rectangle. Dashes start at the right and run clockwise. An ellipse with no width or no height shows as a line. One
    /// with neither shows only as the cap of the pen.
    /// </remarks>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void DrawEllipse(RectD bounds, Pen pen)
    {
        ArgumentNullException.ThrowIfNull(pen);

        if (pen.IsVisible)
        {
            DrawPath(Ellipse(bounds), pen);
        }
    }

    /// <summary>Fills a circle. One with no radius paints nothing.</summary>
    /// <remarks>
    /// Use <see cref="DrawSymbols(Path2D, PointD[], Rgba32)"/> for many circles of the same size. The picture then holds the
    /// shape once.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The radius is negative or not finite, or the circle reaches too far for a coordinate.
    /// </exception>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void FillCircle(PointD center, double radius, Rgba32 color)
    {
        PathBuilder.CheckCircle(center, radius);

        if (color.A > 0)
        {
            FillPath(Circle(center, radius), color);
        }
    }

    /// <summary>Draws the outline of a circle. The stroke is centered on the curve.</summary>
    /// <remarks>
    /// Dashes start at the right and run clockwise. A circle with no radius shows only as the cap of the pen.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The radius is negative or not finite, or the circle reaches too far for a coordinate.
    /// </exception>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void DrawCircle(PointD center, double radius, Pen pen)
    {
        PathBuilder.CheckCircle(center, radius);
        ArgumentNullException.ThrowIfNull(pen);

        if (pen.IsVisible)
        {
            DrawPath(Circle(center, radius), pen);
        }
    }

    /// <summary>Fills a path by its <see cref="Path2D.FillRule"/>. An open contour is filled as if it were closed.</summary>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void FillPath(Path2D path, Rgba32 color)
    {
        ArgumentNullException.ThrowIfNull(path);

        AddFill(path, [], color);
    }

    /// <summary>Fills a path by its <see cref="Path2D.FillRule"/>, and records which item each contour shows.</summary>
    /// <param name="path">The shape. An open contour is filled as if it were closed.</param>
    /// <param name="items">
    /// One number for each <see cref="PathCommand.Move"/> in the built path, in order. A move with no following
    /// command leaves no contour. The numbers can have any value.
    /// </param>
    /// <param name="color">The color.</param>
    /// <exception cref="ArgumentException">The numbers are not as many as the contours.</exception>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void FillNumberedPath(Path2D path, ReadOnlySpan<int> items, Rgba32 color)
    {
        ArgumentNullException.ThrowIfNull(path);
        CheckItems(items, path.Commands.Count(PathCommand.Move), "contour");

        AddFill(path, items, color);
    }

    /// <inheritdoc cref="FillNumberedPath(Path2D, ReadOnlySpan{int}, Rgba32)"/>
    public void FillNumberedPath(Path2D path, int[] items, Rgba32 color)
    {
        ArgumentNullException.ThrowIfNull(items);

        FillNumberedPath(path, items.AsSpan(), color);
    }

    /// <summary>Draws along a path.</summary>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void DrawPath(Path2D path, Pen pen)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(pen);

        if (Ink.OfStroke(path, pen) is { } ink)
        {
            Add(new PictureCommand.Stroke(path, pen), ink);
        }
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

        if (points.Length >= 2 && pen.IsVisible)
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

        AddSymbols(symbol, positions, [], fill, null);
    }

    /// <inheritdoc cref="DrawSymbols(Path2D, ReadOnlySpan{PointD}, Rgba32)"/>
    public void DrawSymbols(Path2D symbol, PointD[] positions, Rgba32 fill)
    {
        ArgumentNullException.ThrowIfNull(positions);

        DrawSymbols(symbol, positions.AsSpan(), fill);
    }

    /// <summary>Fills a copy of one shape at each position, and records which item each copy shows.</summary>
    /// <remarks>
    /// The origin of the shape goes to each position. The picture holds the shape once, however many positions there are.
    /// </remarks>
    /// <param name="symbol">The shape.</param>
    /// <param name="positions">The positions.</param>
    /// <param name="items">One number for each position. They can have any value.</param>
    /// <param name="fill">The color.</param>
    /// <exception cref="ArgumentException">The numbers are not as many as the positions.</exception>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void DrawNumberedSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, ReadOnlySpan<int> items, Rgba32 fill)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        CheckItems(items, positions.Length, "position");

        AddSymbols(symbol, positions, items, fill, null);
    }

    /// <inheritdoc cref="DrawNumberedSymbols(Path2D, ReadOnlySpan{PointD}, ReadOnlySpan{int}, Rgba32)"/>
    [OverloadResolutionPriority(1)] // An array beside a collection expression fits both overloads.
    public void DrawNumberedSymbols(Path2D symbol, PointD[] positions, int[] items, Rgba32 fill)
    {
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(items);

        DrawNumberedSymbols(symbol, positions.AsSpan(), items.AsSpan(), fill);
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

        AddSymbols(symbol, positions, [], fill, outline);
    }

    /// <inheritdoc cref="DrawSymbols(Path2D, ReadOnlySpan{PointD}, Rgba32, Pen)"/>
    public void DrawSymbols(Path2D symbol, PointD[] positions, Rgba32 fill, Pen outline)
    {
        ArgumentNullException.ThrowIfNull(positions);

        DrawSymbols(symbol, positions.AsSpan(), fill, outline);
    }

    /// <summary>Fills and outlines a copy of one shape at each position, and records which item each copy shows.</summary>
    /// <remarks>
    /// The origin of the shape goes to each position. The picture holds the shape once, however many positions there are.
    /// Each copy is finished before the next, so a later one covers the outline of an earlier one. To draw only the
    /// outline, fill with <see cref="Colors.Transparent"/>.
    /// </remarks>
    /// <param name="symbol">The shape.</param>
    /// <param name="positions">The positions.</param>
    /// <param name="items">One number for each position. They can have any value.</param>
    /// <param name="fill">The color inside the outline.</param>
    /// <param name="outline">The pen for the outline.</param>
    /// <exception cref="ArgumentException">The numbers are not as many as the positions.</exception>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void DrawNumberedSymbols(
        Path2D symbol, ReadOnlySpan<PointD> positions, ReadOnlySpan<int> items, Rgba32 fill, Pen outline)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        ArgumentNullException.ThrowIfNull(outline);
        CheckItems(items, positions.Length, "position");

        AddSymbols(symbol, positions, items, fill, outline);
    }

    /// <inheritdoc cref="DrawNumberedSymbols(Path2D, ReadOnlySpan{PointD}, ReadOnlySpan{int}, Rgba32, Pen)"/>
    [OverloadResolutionPriority(1)] // An array beside a collection expression fits both overloads.
    public void DrawNumberedSymbols(Path2D symbol, PointD[] positions, int[] items, Rgba32 fill, Pen outline)
    {
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(items);

        DrawNumberedSymbols(symbol, positions.AsSpan(), items.AsSpan(), fill, outline);
    }

    /// <summary>Places another picture in this one.</summary>
    /// <param name="picture">The picture to place. It is not cut off at its page.</param>
    /// <param name="transform">The transform from <paramref name="picture"/> to this one.</param>
    /// <exception cref="ArgumentException"><see cref="Affine2D.TryInvert"/> returns false for the transform.</exception>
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
    /// <exception cref="ArgumentException"><see cref="Affine2D.TryInvert"/> returns false for the transform.</exception>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void DrawPicture(Picture picture, Affine2D transform, RectD clip)
    {
        AddPicture(picture, transform, clip);
    }

    /// <summary>Places the part of another picture that lies inside a rectangle, and records which item it shows.</summary>
    /// <param name="picture">The picture to place.</param>
    /// <param name="transform">The transform from <paramref name="picture"/> to this one.</param>
    /// <param name="clip">
    /// The part to show, in the coordinates of <paramref name="picture"/>. The transform moves and turns it too.
    /// </param>
    /// <param name="item">The number for the whole picture. It can have any value.</param>
    /// <exception cref="ArgumentException"><see cref="Affine2D.TryInvert"/> returns false for the transform.</exception>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void DrawNumberedPicture(Picture picture, Affine2D transform, RectD clip, int item)
    {
        AddPicture(picture, transform, clip, item: item);
    }

    /// <summary>Draws the marks of another picture here and gives them a name.</summary>
    /// <remarks>
    /// <para>
    /// The result looks the same as if each mark had been drawn on this builder. <see cref="SvgWriter"/> writes the same
    /// file, without the name. A writer that treats some marks differently can find them by it.
    /// </para>
    /// <para>
    /// Several parts can have the same name. Names inside <paramref name="picture"/> still work. The size of its page has
    /// no effect.
    /// </para>
    /// </remarks>
    /// <param name="picture">The marks, in the coordinates of this page.</param>
    /// <param name="name">The name. Names that differ only in case are different.</param>
    /// <exception cref="ArgumentNullException">The picture or name is null.</exception>
    /// <exception cref="ArgumentException">The name is empty or only white space.</exception>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public void DrawPart(Picture picture, string name)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        // Find the bounds first, so that a failure adds nothing.
        _inkBounds = Ink.Union(_inkBounds, picture.InkBounds);
        var start = _commands.Count;
        _commands.AddRange(picture.Commands);
        _parts.Add(new(name, start, picture.Commands.Length, picture.InkBounds, Depth: 0));
        foreach (var part in picture.Parts)
        {
            _parts.Add(part with { Start = start + part.Start, Depth = part.Depth + 1 });
        }

        _hidden.AddRange(picture.Hidden);
        _hasNames = true;
    }

    /// <summary>Makes a picture from everything recorded so far.</summary>
    /// <remarks>The builder can carry on. Later marks do not affect the pictures that it has made.</remarks>
    public Picture Build()
    {
        return new(_size, _inkBounds, [.. _commands], [.. _parts], [.. _hidden], _hasNames);
    }

    /// <summary>Places the outlines of a text, and records the text beside them.</summary>
    /// <param name="outlines">The outlines, measured from the start of the baseline.</param>
    /// <param name="baseline">Where the baseline starts.</param>
    /// <param name="text">The original text. It can hold characters that a file format does not allow.</param>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    internal void DrawOutlinedText(Picture outlines, PointD baseline, string text)
    {
        AddPicture(outlines, Affine2D.CreateTranslation(baseline.X, baseline.Y), null, text);
    }

    private static Path2D Ellipse(RectD bounds)
    {
        var path = new PathBuilder();
        path.AddInscribedEllipse(bounds);
        return path.Build();
    }

    private static Path2D Circle(PointD center, double radius)
    {
        var path = new PathBuilder();
        path.AddCircle(center, radius);
        return path.Build();
    }

    private static void CheckItems(ReadOnlySpan<int> items, int count, string shape)
    {
        if (items.Length != count)
        {
            throw new ArgumentException($"Give one number for each {shape}. There are {items.Length} for {count}.", nameof(items));
        }
    }

    private void AddFill(Path2D path, ReadOnlySpan<int> items, Rgba32 color)
    {
        if (Ink.OfFill(path, color) is { } ink)
        {
            Add(new PictureCommand.Fill(path, color) { Items = [.. items] }, ink);
        }
    }

    private void AddSymbols(
        Path2D symbol, ReadOnlySpan<PointD> positions, ReadOnlySpan<int> items, Rgba32 fill, Pen? outline)
    {
        if (positions.IsEmpty)
        {
            return;
        }

        var filled = Ink.OfFill(symbol, fill);
        var outlined = outline is null ? null : Ink.OfStroke(symbol, outline);
        if (Ink.OfCopies(Ink.Union(filled, outlined), positions) is { } ink)
        {
            var symbols = new PictureCommand.Symbols(
                symbol,
                [.. positions],
                filled is null ? null : fill,
                outlined is null ? null : outline)
            {
                Items = [.. items],
            };
            Add(symbols, ink);
        }
    }

    private void AddPicture(Picture picture, Affine2D transform, RectD? clip, string? text = null, int? item = null)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (!transform.TryInvert(out _))
        {
            throw new ArgumentException(
                "Use a transform that has an inverse. In C#, default(Affine2D) has none. Start from Affine2D.Identity.",
                nameof(transform));
        }

        if (Ink.OfNested(picture, transform, clip) is { } ink)
        {
            Add(new PictureCommand.Nested(picture, transform, clip, text) { Item = item }, ink);
        }
        else if (picture.HasNames)
        {
            _hidden.Add(picture);
        }

        _hasNames |= picture.HasNames;
    }

    private void Add(PictureCommand command, RectD ink)
    {
        // Find the bounds first, so that a failure adds nothing.
        _inkBounds = Ink.Union(_inkBounds, ink);
        _commands.Add(command);
    }
}
