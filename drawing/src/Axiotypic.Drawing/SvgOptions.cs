// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml;

namespace Axiotypic.Drawing;

/// <summary>Describes a picture in words, for people who cannot see it.</summary>
/// <remarks>A browser passes both texts to screen readers. It also shows the title as the name of the page.</remarks>
public sealed class SvgOptions
{
    /// <summary>Gets a short name for the picture.</summary>
    /// <exception cref="ArgumentException">The text holds a character that XML does not allow.</exception>
    public string? Title { get; init => field = CheckText(value); }

    /// <summary>Gets a longer account of what the picture shows.</summary>
    /// <exception cref="ArgumentException">The text holds a character that XML does not allow.</exception>
    public string? Description { get; init => field = CheckText(value); }

    private static string? CheckText(string? value)
    {
        // Checking here means that a bad character cannot stop the writer halfway through a file.
        try
        {
            return string.IsNullOrEmpty(value) ? null : XmlConvert.VerifyXmlChars(value);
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
