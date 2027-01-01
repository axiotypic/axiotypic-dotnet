// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>Receives the marks of a picture in paint order. Derive from it to draw a picture on a screen or in another format.</summary>
/// <remarks>
/// <para>
/// Pass it to <see cref="Picture.Replay"/>. Every shape arrives as a path, whichever method of
/// <see cref="PictureBuilder"/> recorded it. Coordinates are those of the picture that holds the mark, so apply the
/// transform and the clip of each picture that has begun and not ended.
/// </para>
/// <para>
/// The same <see cref="Path2D"/>, <see cref="Pen"/> or <see cref="Picture"/> object can arrive many times, also from
/// different pictures. They never change, so a sink can prepare each object once and find it again by reference.
/// </para>
/// <para>
/// Some marks have item numbers, which say what each shape stands for. Whoever drew the picture decides what the numbers
/// mean. They arrive through the methods with <c>Numbered</c> in their names. A sink that does not override those gets the
/// same marks without the numbers.
/// </para>
/// <para>
/// A later version can add a method for a new kind of mark. It will be virtual, so existing sinks keep working. Unless the
/// older methods can draw the same thing, it throws <see cref="NotSupportedException"/>. A mark is never left out without
/// an error.
/// </para>
/// </remarks>
public abstract class PictureSink
{
    /// <summary>Fills a path by its <see cref="Path2D.FillRule"/>. An open contour is filled as if it were closed.</summary>
    /// <param name="path">The shape.</param>
    /// <param name="color">The color, which is never fully transparent.</param>
    public abstract void FillPath(Path2D path, Rgba32 color);

    /// <summary>Fills a path whose contours have item numbers.</summary>
    /// <remarks>
    /// By default, this drops the numbers and calls <see cref="FillPath(Path2D, Rgba32)"/>. Contours can overlap, so fill the
    /// path as a whole unless its contours are known to be apart.
    /// </remarks>
    /// <param name="path">The shape.</param>
    /// <param name="items">
    /// The number of each contour. A contour starts at each <see cref="PathCommand.Move"/>. The span is valid only during the call.
    /// </param>
    /// <param name="color">The color, which is never fully transparent.</param>
    public virtual void FillNumberedPath(Path2D path, ReadOnlySpan<int> items, Rgba32 color)
    {
        FillPath(path, color);
    }

    /// <summary>Draws along a path.</summary>
    /// <param name="path">The line.</param>
    /// <param name="pen">The pen. Its width is in the coordinates of the path, so a transform changes it too.</param>
    public abstract void DrawPath(Path2D path, Pen pen);

    /// <summary>Draws a copy of one shape at each position. Finish each copy before the next, with its outline on top.</summary>
    /// <param name="symbol">The shape. Its origin goes to each position.</param>
    /// <param name="positions">The positions. The span is valid only during the call.</param>
    /// <param name="fill">The fill, or no value for an outline alone.</param>
    /// <param name="outline">The outline, or <see langword="null"/> for a fill alone. At least one of the two has a value.</param>
    public abstract void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32? fill, Pen? outline);

    /// <summary>Draws a copy of one shape at each position, where the copies have item numbers.</summary>
    /// <remarks>
    /// By default, this drops the numbers and calls
    /// <see cref="DrawSymbols(Path2D, ReadOnlySpan{PointD}, Rgba32?, Pen?)"/>.
    /// </remarks>
    /// <param name="symbol">The shape. Its origin goes to each position.</param>
    /// <param name="positions">The positions. The span is valid only during the call.</param>
    /// <param name="items">The number of each position. The span is valid only during the call.</param>
    /// <param name="fill">The fill, or no value for an outline alone.</param>
    /// <param name="outline">The outline, or <see langword="null"/> for a fill alone. At least one of the two has a value.</param>
    public virtual void DrawNumberedSymbols(
        Path2D symbol, ReadOnlySpan<PointD> positions, ReadOnlySpan<int> items, Rgba32? fill, Pen? outline)
    {
        DrawSymbols(symbol, positions, fill, outline);
    }

    /// <summary>Starts a picture that is placed inside the current one.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="transform">The transform from <paramref name="picture"/> to the current picture. It has an inverse.</param>
    /// <param name="clip">
    /// The part to show, in the coordinates of <paramref name="picture"/>, or no value to show it all. The page of a picture
    /// does not limit what it shows.
    /// </param>
    /// <returns>
    /// Whether to replay the marks of the picture now. After <see langword="false"/>, they do not arrive, and neither does the
    /// call to <see cref="EndPicture"/>. A sink that keeps a prepared copy of the picture can place that instead.
    /// </returns>
    public abstract bool BeginPicture(Picture picture, Affine2D transform, RectD? clip);

    /// <summary>Starts a picture that has an item number and is placed inside the current one.</summary>
    /// <remarks>
    /// By default, this drops the number and calls <see cref="BeginPicture(Picture, Affine2D, RectD?)"/>. The picture ends with
    /// <see cref="EndPicture"/>, as any other.
    /// </remarks>
    /// <param name="picture">The picture.</param>
    /// <param name="transform">The transform from <paramref name="picture"/> to the current picture. It has an inverse.</param>
    /// <param name="clip">The part to show, in the coordinates of <paramref name="picture"/>, or no value to show it all.</param>
    /// <param name="item">The number for everything in the picture.</param>
    /// <returns>Whether to replay the marks of the picture now.</returns>
    public virtual bool BeginNumberedPicture(Picture picture, Affine2D transform, RectD? clip, int item)
    {
        return BeginPicture(picture, transform, clip);
    }

    /// <summary>Ends the picture that began last.</summary>
    public abstract void EndPicture();

    /// <summary>Starts a line of text.</summary>
    /// <remarks>By default, a text is a picture of its outlines. Override this to keep the text for a search or a screen reader.</remarks>
    /// <param name="text">The original text. It can hold control characters and unpaired surrogates.</param>
    /// <param name="outlines">The shapes of the glyphs, measured from the start of the baseline.</param>
    /// <param name="baseline">Where the baseline starts in the current picture.</param>
    /// <returns>Whether to replay the outlines now, as for <see cref="BeginPicture(Picture, Affine2D, RectD?)"/>.</returns>
    public virtual bool BeginText(string text, Picture outlines, PointD baseline)
    {
        return BeginPicture(outlines, Affine2D.CreateTranslation(baseline.X, baseline.Y), null);
    }

    /// <summary>Ends the text that began last. By default, this calls <see cref="EndPicture"/>.</summary>
    public virtual void EndText()
    {
        EndPicture();
    }

    /// <summary>Starts the marks that <see cref="PictureBuilder.DrawPart"/> drew under a name. By default, this does nothing.</summary>
    /// <remarks>
    /// Parts can be inside each other, and each ends in the picture where it began. A part with no marks begins and ends too.
    /// A nested picture that shows nothing where it is placed is not recorded, so neither it nor its parts arrive. The names of
    /// the parts around a mark, outermost first, can find the same mark in another drawing.
    /// </remarks>
    /// <param name="name">The name. Several parts can have the same one.</param>
    public virtual void BeginPart(string name)
    {
    }

    /// <summary>Ends the part that began last. By default, this does nothing.</summary>
    public virtual void EndPart()
    {
    }
}
