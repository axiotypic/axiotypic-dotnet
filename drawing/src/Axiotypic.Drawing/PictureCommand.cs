// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Drawing;

/// <summary>One step of a <see cref="Picture"/>. Each writer replays the steps in order.</summary>
/// <remarks>A picture holds only steps that can paint something, so a writer need not check for the others.</remarks>
internal abstract record PictureCommand
{
    private PictureCommand()
    {
    }

    /// <summary>Paints the inside of a path.</summary>
    internal sealed record Fill(Path2D Path, Rgba32 Color) : PictureCommand
    {
        /// <summary>Gets the item number of each contour, or an empty array if they have none.</summary>
        public ImmutableArray<int> Items { get; init; } = [];
    }

    /// <summary>Draws along a path.</summary>
    internal sealed record Stroke(Path2D Path, Pen Pen) : PictureCommand;

    /// <summary>
    /// Paints one shape with its origin at each position. Each copy is filled and then outlined before the next one.
    /// </summary>
    /// <param name="Symbol">The shape.</param>
    /// <param name="Positions">Where the origin of the shape goes.</param>
    /// <param name="FillColor">The fill, or no value where it would paint nothing.</param>
    /// <param name="Outline">The outline, or <see langword="null"/> where it would paint nothing.</param>
    internal sealed record Symbols(Path2D Symbol, ImmutableArray<PointD> Positions, Rgba32? FillColor, Pen? Outline)
        : PictureCommand
    {
        /// <summary>Gets the item number of each position, or an empty array if they have none.</summary>
        public ImmutableArray<int> Items { get; init; } = [];
    }

    /// <summary>Replays another picture through a transform.</summary>
    /// <param name="Picture">The picture to replay.</param>
    /// <param name="Transform">The transform from that picture to this one. It has an inverse.</param>
    /// <param name="Clip">A rectangle in the coordinates of that picture. Nothing shows outside it.</param>
    /// <param name="Text">The text that the picture shows as outlines, or <see langword="null"/> for any other.</param>
    internal sealed record Nested(Picture Picture, Affine2D Transform, RectD? Clip, string? Text = null) : PictureCommand
    {
        /// <summary>Gets the item number of the whole picture, or no value if it has none.</summary>
        public int? Item { get; init; }
    }

    /// <summary>Shows a PNG image that already holds the pixels of some marks.</summary>
    /// <remarks>
    /// Only the writer of SVG with bitmaps makes this step, in a copy of the picture that no caller sees. The other
    /// writers never meet it.
    /// </remarks>
    /// <param name="Png">The whole PNG file.</param>
    /// <param name="Area">The rectangle that the image fills.</param>
    internal sealed record Image(ArraySegment<byte> Png, RectD Area) : PictureCommand;
}
