// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>Where the bytes of an image come from. Nothing makes them until a writer asks.</summary>
/// <remarks>
/// <b>No async lambda.</b> The image is complete when the function that writes it returns. C# accepts an <c>async</c> lambda for
/// the function, but it returns at its first <c>await</c> that has to wait. The image then has only the bytes that came before, and
/// an error after it can end the program. If you have to wait for an image, get all of its bytes first and give the writer a function
/// that copies them, such as <c>output => output.Write(bytes)</c>. You can wait for them inside the function of
/// <see cref="MarkdownContentWriter.SaveAsync"/> or <see cref="HtmlContentWriter.SaveAsync"/>.
/// </remarks>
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
    /// <param name="write">
    /// Writes the whole image before it returns, so it cannot be an <c>async</c> lambda. It need not close the stream. A writer can
    /// call it more than once, or never.
    /// </param>
    /// <returns>The source.</returns>
    public static ImageSource Svg(Action<Stream> write) => new("image/svg+xml", write);

    /// <summary>Describes a PNG image.</summary>
    /// <param name="write">
    /// Writes the whole image before it returns, so it cannot be an <c>async</c> lambda. It need not close the stream. A writer can
    /// call it more than once, or never.
    /// </param>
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
