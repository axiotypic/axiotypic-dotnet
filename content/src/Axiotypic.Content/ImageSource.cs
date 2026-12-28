// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>Where the bytes of an image come from. Nothing makes them until a writer asks.</summary>
public sealed class ImageSource
{
    private readonly Action<Stream> _write;

    private ImageSource(string mediaType, Action<Stream> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        (MediaType, _write) = (mediaType, write);
    }

    /// <summary>The format of the image, <c>image/svg+xml</c> or <c>image/png</c>.</summary>
    public string MediaType { get; }

    /// <summary>Describes an SVG image.</summary>
    /// <param name="write">Writes the image. It need not close the stream. A writer can call it more than once, or never.</param>
    /// <returns>The source.</returns>
    public static ImageSource Svg(Action<Stream> write) => new("image/svg+xml", write);

    /// <summary>Describes a PNG image.</summary>
    /// <param name="write">Writes the image. It need not close the stream. A writer can call it more than once, or never.</param>
    /// <returns>The source.</returns>
    public static ImageSource Png(Action<Stream> write) => new("image/png", write);

    /// <summary>Makes the image. Whoever created the stream closes it.</summary>
    /// <param name="output">Gets the bytes.</param>
    public void WriteTo(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        _write(output);
    }

    /// <summary>The whole image. This is safe even if the function closes the stream, which it need not do.</summary>
    internal byte[] ToBytes()
    {
        using var output = new MemoryStream();
        _write(output);
        return output.ToArray();
    }
}
