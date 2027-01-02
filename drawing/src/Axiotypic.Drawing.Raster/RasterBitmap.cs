// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;

namespace Axiotypic.Drawing.Raster;

/// <summary>Owns a bitmap until disposal. Copy any rows that must outlive it.</summary>
/// <remarks>Do not dispose the bitmap while a reader is using it or a span returned by it.</remarks>
public sealed class RasterBitmap : IDisposable
{
    private readonly RasterSize _size;
    private IMemoryOwner<byte>? _owner;

    internal RasterBitmap(RasterSize size)
        : this(size, MemoryPool<byte>.Shared.Rent(checked(size.RowBytes * size.Height)))
    {
    }

    internal RasterBitmap(RasterSize size, IMemoryOwner<byte> owner)
    {
        _size = size;
        _owner = owner;
    }

    /// <summary>Gets the number of pixels across.</summary>
    public int Width => _size.Width;

    /// <summary>Gets the number of rows.</summary>
    public int Height => _size.Height;

    /// <summary>Gets the bytes in one row, which is four times the width.</summary>
    public int RowBytes => _size.RowBytes;

    internal Span<byte> Pixels
    {
        get
        {
            ObjectDisposedException.ThrowIf(_owner is null, this);
            return _owner.Memory.Span[..(RowBytes * Height)];
        }
    }

    /// <summary>Gets the straight sRGB RGBA bytes of a row, valid until disposal. Row zero is at the top.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside the bitmap.</exception>
    /// <exception cref="ObjectDisposedException">The bitmap has been disposed.</exception>
    public ReadOnlySpan<byte> GetRowSpan(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Height);
        return Pixels.Slice(row * RowBytes, RowBytes);
    }

    /// <summary>Copies the rows, leaving any padding untouched. The last row needs no padding.</summary>
    /// <param name="destination">The caller's buffer.</param>
    /// <param name="stride">Bytes between row starts, at least <see cref="RowBytes"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The stride is too small.</exception>
    /// <exception cref="ArgumentException">The destination is too short.</exception>
    /// <exception cref="ObjectDisposedException">The bitmap has been disposed.</exception>
    public void CopyPixelsTo(Span<byte> destination, int stride)
    {
        _size.Validate(destination, stride);
        var pixels = Pixels;
        for (var y = 0; y < Height; y++)
        {
            pixels.Slice(y * RowBytes, RowBytes).CopyTo(destination[(y * stride)..]);
        }
    }

    /// <summary>Returns the pixel buffer to its pool. Repeated calls do nothing.</summary>
    public void Dispose()
    {
        Interlocked.Exchange(ref _owner, null)?.Dispose();
    }
}
