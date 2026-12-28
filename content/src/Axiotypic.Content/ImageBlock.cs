// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>An image, with words for a reader who cannot see it.</summary>
public sealed class ImageBlock : Block
{
    /// <param name="description">
    /// What the image shows. Text and a terminal write this in place of the image, and a page gives it to a screen reader.
    /// </param>
    /// <param name="source">The image itself.</param>
    /// <exception cref="ArgumentException">The description is empty.</exception>
    public ImageBlock(string description, ImageSource source)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentNullException.ThrowIfNull(source);
        (Description, Source) = (description, source);
    }

    /// <summary>What the image shows.</summary>
    public string Description { get; }

    /// <summary>The image itself.</summary>
    public ImageSource Source { get; }

    /// <summary>A title, or <see langword="null"/> for none.</summary>
    public string? Title { get; init; }

    /// <summary>The tables behind a figure, for a page that holds the image alone. Other writers do not show them.</summary>
    public RichContent Data
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = RichContent.Empty;
}
