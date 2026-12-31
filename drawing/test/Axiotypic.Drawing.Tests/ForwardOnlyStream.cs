// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Tests;

/// <summary>Accepts writes in order and refuses every other operation, as a pipe or a network stream does.</summary>
/// <remarks>
/// It wraps a <see cref="MemoryStream"/> rather than derive from one, because a memory stream reads its own
/// <see cref="Length"/> as it grows, so an override that throws would break ordinary writes.
/// </remarks>
internal sealed class ForwardOnlyStream : Stream
{
    private readonly MemoryStream _content = new();

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => _content.CanWrite;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>Runs after each write.</summary>
    internal Action? AfterWrite { get; init; }

    /// <summary>Runs before the type of a PNG image data chunk is written.</summary>
    internal Action? OnData { get; init; }

    public override void Write(byte[] buffer, int offset, int count)
    {
        Write(buffer.AsSpan(offset, count));
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (buffer.SequenceEqual("IDAT"u8))
        {
            OnData?.Invoke();
        }

        _content.Write(buffer);
        AfterWrite?.Invoke();
    }

    public override void Flush()
    {
        _content.Flush();
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    internal byte[] ToArray() => _content.ToArray();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _content.Dispose();
        }

        base.Dispose(disposing);
    }
}
