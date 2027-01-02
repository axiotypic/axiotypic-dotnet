// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Raster;

/// <summary>Writes a picture as SVG with some of its named parts as embedded PNG images.</summary>
/// <remarks>
/// A bitmap opens faster than a dense part does, and it can make the file smaller. A sparse part is smaller as vectors.
/// Zooming in on a bitmap shows its pixels. Everything outside the chosen parts stays a vector.
/// </remarks>
public static class MixedSvgWriter
{
    /// <summary>Writes a picture and turns the named parts into images.</summary>
    /// <remarks>
    /// <para>
    /// A name selects every part that has it, including parts of nested pictures. Give a part its name with
    /// <see cref="PictureBuilder.DrawPart"/>. Without any names, the file is the same as from <see cref="SvgWriter"/>.
    /// </para>
    /// <para>
    /// Each image covers the visible marks and a small margin. Clips around it still apply. Adjacent selected parts
    /// in the same picture share an image. The limits of <see cref="Rasterizer"/> apply to each image.
    /// All images are ready before writing starts, so exceeding a limit writes nothing.
    /// </para>
    /// <para>
    /// The description of the file still holds the text of labels that become pixels.
    /// </para>
    /// <para>
    /// The edges of an image lie between pixels of the page, so showing the page at this scale keeps the image sharp. A
    /// nested picture loses this if it is slanted, turned by anything but quarter turns or drawn in several places. Then
    /// a viewer blends neighboring pixels. A scale of 1, 2 or 4 also suits a page that is shown at its own size.
    /// </para>
    /// <para>
    /// Copies of a picture share one image, and the largest copy that shows sets its size. With more than 4,096 different
    /// copies, or 65,536 of all pictures together, the image can be larger than any of them needs.
    /// </para>
    /// </remarks>
    /// <param name="picture">The recorded picture.</param>
    /// <param name="stream">Where to write the file, in UTF-8. The stream stays open.</param>
    /// <param name="parts">
    /// The names of the parts to turn into images. If reading them throws, the exception reaches the caller and
    /// nothing is written.
    /// </param>
    /// <param name="scale">
    /// Pixels per logical unit of the page. A logical inch is 96 units, so 3.125 gives 300 pixels per inch. A part that
    /// is drawn enlarged gets more pixels to match, separately across and down.
    /// </param>
    /// <param name="options">The title, the description and the prefix of the identifiers.</param>
    /// <param name="cancellationToken">
    /// Stops reading names and preparing images. Writing the file is not interrupted.
    /// </param>
    /// <exception cref="ArgumentNullException">The picture, stream or list of parts is null.</exception>
    /// <exception cref="ArgumentException">
    /// The picture has no part with one of the names, or the stream is not writable, for example because it is read-only
    /// or closed. Nothing is written.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale is not positive and finite, or it makes an image too large.</exception>
    /// <exception cref="RasterizationException">
    /// A part needs too much geometry or work, or cannot be drawn. Or a named part is inside more than 256 nested pictures.
    /// </exception>
    /// <exception cref="OverflowException">A calculation on the geometry overflows.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    /// <exception cref="IOException">
    /// The stream failed to accept the data. It can hold part of the file, which the caller should discard.
    /// </exception>
    public static void Write(
        Picture picture,
        Stream stream,
        IEnumerable<string> parts,
        double scale,
        SvgOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(parts);
        if (!stream.CanWrite)
        {
            throw new ArgumentException("Use a writable stream.", nameof(stream));
        }

        if (!double.IsFinite(scale) || scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "Use a positive finite scale.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in parts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _ = names.Add(name);
        }

        // The iterator can cancel even as it finishes, including when there are no names.
        cancellationToken.ThrowIfCancellationRequested();
        var mixed = names.Count == 0 ? picture : new PartImages(picture, names, scale, cancellationToken).Replace();
        cancellationToken.ThrowIfCancellationRequested();
        SvgWriter.Write(mixed, picture, stream, options ?? new SvgOptions());
    }
}
