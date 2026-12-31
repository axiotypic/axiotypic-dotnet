// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text;
using System.Xml;

namespace Axiotypic.Drawing;

/// <summary>Writes a picture as an SVG file.</summary>
/// <remarks>
/// <para>
/// The file stands alone. It has no script and needs no other file. One logical unit is one CSS pixel, or 1/96 of
/// a CSS inch. A viewer that shows the file in a box of another shape may show marks outside the page.
/// </para>
/// <para>
/// The writer aims to keep coordinate rounding within 0.002 units on the page. Arithmetic on large coordinates and
/// the viewer's own rounding can move points further. Writing the same picture again gives the same bytes, even
/// under a different culture.
/// </para>
/// <para>
/// Text is written as outlines, so the file needs no font. The original text is the title of each label. The description
/// of the file lists each different text once, in the order that they are first painted, after any description in the
/// options. A character that XML does not allow becomes U+FFFD. Remove sensitive content before drawing. A clip can
/// leave both the original text and the hidden geometry in the file.
/// </para>
/// <para>
/// Record a picture in the units of the page where you can, because viewers have limits. Some lose or misplace marks
/// when a nested picture is drawn at less than 1/4000 of its size or at more than 500 times its size, when marks are
/// more than 100,000 units from the page, or when pictures are nested more than 250 deep.
/// </para>
/// <para>
/// A small file can take a long time to display. For untrusted input, limit the total number of copies a viewer
/// must draw, including nested copies, and the number of dashes along each path.
/// </para>
/// <para>
/// Two files can use the same identifiers. To show both on one web page, give each its own <c>img</c> element, and
/// describe the picture in its <c>alt</c> attribute. To put both inline, write each with a different
/// <see cref="SvgOptions.IdPrefix"/>.
/// </para>
/// </remarks>
public static class SvgWriter
{
    /// <summary>Writes a picture with no title or description from the caller.</summary>
    /// <remarks>
    /// If the picture holds text, the file still has the original text. It is the title of each label, and the
    /// description of the file. It can include text that a clip hides.
    /// </remarks>
    /// <param name="picture">The picture to write.</param>
    /// <param name="stream">A writable stream for the UTF-8 file. The stream stays open.</param>
    /// <exception cref="ArgumentNullException">The picture or stream is null.</exception>
    /// <exception cref="ArgumentException">
    /// The stream is not writable, for example because it is read-only or closed. Nothing is written.
    /// </exception>
    /// <exception cref="IOException">
    /// The stream failed to accept the data. It can hold part of the file, which the caller should discard.
    /// </exception>
    public static void Write(Picture picture, Stream stream)
    {
        Write(picture, stream, new SvgOptions());
    }

    /// <summary>Writes a picture.</summary>
    /// <param name="picture">The picture to write.</param>
    /// <param name="stream">A writable stream for the UTF-8 file. The stream stays open.</param>
    /// <param name="options">The title, the description and the prefix of the identifiers.</param>
    /// <exception cref="ArgumentNullException">The picture, stream or options are null.</exception>
    /// <exception cref="ArgumentException">
    /// The stream is not writable, for example because it is read-only or closed. Nothing is written.
    /// </exception>
    /// <exception cref="IOException">
    /// The stream failed to accept the data. It can hold part of the file, which the caller should discard.
    /// </exception>
    public static void Write(Picture picture, Stream stream, SvgOptions options)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        if (!stream.CanWrite)
        {
            throw new ArgumentException("Use a writable stream.", nameof(stream));
        }

        Write(picture, picture, stream, options);
    }

    /// <summary>Writes a picture with the texts of another one in the description.</summary>
    /// <param name="picture">The picture to write.</param>
    /// <param name="labels">
    /// The picture that has the texts. It differs from <paramref name="picture"/> when an image has replaced some labels.
    /// </param>
    /// <param name="stream">Where to write it.</param>
    /// <param name="options">The title, the description and the prefix of the identifiers.</param>
    internal static void Write(Picture picture, Picture labels, Stream stream, SvgOptions options)
    {
        var plan = new SvgPlan(picture);
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),

            // Indenting a chain of groups would write a number of spaces proportional to the square of its depth.
            Indent = plan.Depth <= 64,

            // The default differs between Windows and Linux.
            NewLineChars = "\n",
        };

        // The writer owns no stream. Dispose it only after a successful flush, since closing it after a failure
        // can retry the flush and hide the original exception.
        var xml = XmlWriter.Create(stream, settings);
        var buffer = ArrayPool<char>.Shared.Rent(4096);
        try
        {
            new SvgDocument(xml, plan, buffer, options).Write(picture, labels);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer, clearArray: true);
        }

        xml.Flush();
        xml.Dispose();
    }
}
