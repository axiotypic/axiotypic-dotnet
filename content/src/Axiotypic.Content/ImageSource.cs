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

    /// <summary>Describes an SVG image. A Markdown writer saves the bytes as supplied, so use SVG that you trust.</summary>
    /// <param name="write">Writes the image. It need not close the stream. A writer can call it more than once, or never.</param>
    /// <returns>The source.</returns>
    public static ImageSource Svg(Action<Stream> write) => new("image/svg+xml", write);

    /// <summary>Describes a PNG image.</summary>
    /// <param name="write">Writes the image. It need not close the stream. A writer can call it more than once, or never.</param>
    /// <returns>The source.</returns>
    public static ImageSource Png(Action<Stream> write) => new("image/png", write);

    /// <summary>Passes the stream to the function that writes the image. The caller owns the stream.</summary>
    /// <param name="output">Gets the bytes.</param>
    public void WriteTo(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        _write(output);
    }

    /// <summary>The whole image, without copying the buffer.</summary>
    internal ReadOnlySpan<byte> ToBytes()
    {
        using var output = new MemoryStream();
        _write(output);
        // A stream made with this constructor exposes the written segment even if the callback closed it.
        _ = output.TryGetBuffer(out var bytes);
        return bytes.AsSpan();
    }
}
