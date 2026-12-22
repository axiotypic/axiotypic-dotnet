// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Xml;

namespace Axiotypic.Drawing;

/// <summary>Writes a picture as an SVG file.</summary>
/// <remarks>
/// <para>
/// The file stands alone. It has no script and needs no other file. One logical unit is one CSS pixel, which is 1/96 of
/// an inch. The page cuts off whatever lies outside it.
/// </para>
/// <para>
/// Every point is within 0.002 units of its exact place on the page. The culture of the thread does not affect the
/// file, and writing a picture again gives the same bytes.
/// </para>
/// <para>
/// Two files can use the same identifiers. To show both on one web page, give each its own <c>img</c> element.
/// </para>
/// </remarks>
public static class SvgWriter
{
    /// <summary>Writes a picture with no title or description.</summary>
    /// <param name="picture">The picture to write.</param>
    /// <param name="stream">Where to write it, in UTF-8. The stream stays open.</param>
    /// <exception cref="InsufficientExecutionStackException">Pictures are nested thousands deep.</exception>
    public static void Write(Picture picture, Stream stream)
    {
        Write(picture, stream, new SvgOptions());
    }

    /// <summary>Writes a picture.</summary>
    /// <param name="picture">The picture to write.</param>
    /// <param name="stream">Where to write it, in UTF-8. The stream stays open.</param>
    /// <param name="options">The title and description.</param>
    /// <exception cref="InsufficientExecutionStackException">Pictures are nested thousands deep.</exception>
    public static void Write(Picture picture, Stream stream, SvgOptions options)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);

        var plan = new SvgPlan(picture);
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = true,

            // The default differs between Windows and Linux.
            NewLineChars = "\n",
        };
        using var xml = XmlWriter.Create(stream, settings);
        new SvgDocument(xml, plan).Write(picture, options);
    }
}
