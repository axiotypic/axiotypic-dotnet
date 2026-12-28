// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml;

namespace Axiotypic.Drawing;

/// <summary>Describes a picture in words, for people who cannot see it, and sets the names inside its file.</summary>
/// <remarks>
/// <para>
/// A browser passes the title and description to screen readers when it opens the file itself or when a page contains
/// the SVG inline. An <c>img</c> element passes on neither, so describe the picture in its <c>alt</c> attribute as well.
/// A browser that opens the file itself also shows the title as the name of the page.
/// </para>
/// <para>A blank title or description counts as none.</para>
/// </remarks>
public sealed class SvgOptions
{
    /// <summary>Gets a short name for the picture.</summary>
    /// <exception cref="ArgumentException">The text holds a character that XML does not allow.</exception>
    public string? Title { get; init => field = CheckText(value); }

    /// <summary>Gets a longer account of what the picture shows.</summary>
    /// <remarks>The file adds any text in the picture after it, so do not repeat the labels here.</remarks>
    /// <exception cref="ArgumentException">The text holds a character that XML does not allow.</exception>
    public string? Description { get; init => field = CheckText(value); }

    /// <summary>Gets the text that starts each identifier in the file. The default is none.</summary>
    /// <remarks>
    /// <para>
    /// The file names the shapes, clips and pictures that it repeats <c>symbol1</c>, <c>clip1</c>, <c>picture1</c> and
    /// so on. With the prefix <c>dose-</c> they become <c>dose-symbol1</c>, <c>dose-clip1</c> and <c>dose-picture1</c>.
    /// Nothing else in the file changes.
    /// </para>
    /// <para>
    /// Give each file a different prefix to put several inline in one HTML page. Without that, a later file shows shapes
    /// from an earlier one. Different prefixes never give the same identifier. Check that the rest of the page does not
    /// use one of them. An empty prefix counts as none.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The prefix does not start with an ASCII letter, or holds anything other than ASCII letters, digits, hyphens and
    /// underscores.
    /// </exception>
    public string? IdPrefix
    {
        get;
        init
        {
            SvgText.CheckIdPrefix(value, nameof(value));
            field = value;
        }
    }

    private static string? CheckText(string? value)
    {
        // Checking here means that a bad character cannot stop the writer halfway through a file.
        try
        {
            // Check first, because .NET counts some characters that XML does not allow as white space.
            return value is null || string.IsNullOrWhiteSpace(XmlConvert.VerifyXmlChars(value)) ? null : value;
        }
        catch (XmlException exception)
        {
            throw new ArgumentException(
                "Remove control characters and unpaired surrogates. XML does not allow them.",
                nameof(value),
                exception);
        }
    }
}
