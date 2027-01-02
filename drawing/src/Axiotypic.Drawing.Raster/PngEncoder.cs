// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.IO.Hashing;

namespace Axiotypic.Drawing.Raster;

/// <summary>PNG framing, filters and one zlib stream as specified in https://www.w3.org/TR/png-3/.</summary>
internal static class PngEncoder
{
    internal static void Write(
        Stream stream,
        RasterSize size,
        Action<Action<ReadOnlySpan<byte>>> supply,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        stream.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Span<byte> header = [0, 0, 0, 0, 0, 0, 0, 0, 8, 6, 0, 0, 0];
        BinaryPrimitives.WriteInt32BigEndian(header, size.Width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], size.Height);
        Chunk(stream, "IHDR"u8, header);
        Chunk(stream, "sRGB"u8, [0]);

        var previous = new byte[size.RowBytes];
        var best = new byte[size.RowBytes + 1];
        var trial = new byte[best.Length];
        using var chunks = new DataStream(stream, cancellationToken);
        using (var zlib = new ZLibStream(chunks, CompressionLevel.Optimal, leaveOpen: true))
        {
            try
            {
                supply(row =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (row.SequenceEqual(previous))
                    {
                        // Up gives zero residuals. An all-zero row ties with None, which comes first.
                        best[0] = row.ContainsAnyExcept((byte)0) ? (byte)2 : (byte)0;
                        best.AsSpan(1).Clear();
                        zlib.Write(best);
                        return;
                    }

                    var minimum = int.MaxValue;
                    for (byte filter = 0; filter <= 4; filter++)
                    {
                        var score = Filter(filter, row, previous, trial.AsSpan(1));
                        if (score < minimum)
                        {
                            minimum = score;
                            trial[0] = filter;
                            (best, trial) = (trial, best);
                        }

                        if (score == 0)
                        {
                            break;
                        }
                    }

                    zlib.Write(best);
                    row.CopyTo(previous);
                });
            }
            catch
            {
                // Disposal can write the zlib trailer. Never retry a failed user stream or hide its first error.
                chunks.Abandon();
                throw;
            }
        }

        chunks.Flush();
        cancellationToken.ThrowIfCancellationRequested();
        Chunk(stream, "IEND"u8, []);
        cancellationToken.ThrowIfCancellationRequested();
    }

    // PNG section 12. Choose the smallest sum of absolute signed residuals, including the first row.
    internal static int Filter(byte kind, ReadOnlySpan<byte> row, ReadOnlySpan<byte> above, Span<byte> output)
    {
        var score = 0;
        for (var i = 0; i < row.Length; i++)
        {
            var a = i < 4 ? 0 : row[i - 4];
            var b = above[i];
            var prediction = kind switch
            {
                0 => 0,
                1 => a,
                2 => b,
                3 => (a + b) / 2,
                4 => Paeth(a, b, i < 4 ? 0 : above[i - 4]),
                _ => throw new ArgumentOutOfRangeException(nameof(kind)),
            };
            var delta = unchecked((byte)(row[i] - prediction));
            output[i] = delta;
            score += Math.Min((int)delta, 256 - delta);
        }

        return score;
    }

    private static int Paeth(int a, int b, int c)
    {
        var da = Math.Abs(b - c);
        var db = Math.Abs(a - c);
        var dc = Math.Abs(a + b - (2 * c));
        return da <= db && da <= dc ? a : db <= dc ? b : c;
    }

    private static void Chunk(Stream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        var crc = new Crc32();
        crc.Append(type);
        crc.Append(payload);
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, payload.Length);
        stream.Write(word);
        stream.Write(type);
        stream.Write(payload);
        BinaryPrimitives.WriteUInt32BigEndian(word, crc.GetCurrentHashAsUInt32());
        stream.Write(word);
    }

    private sealed class DataStream(Stream destination, CancellationToken cancellationToken) : Stream
    {
        private readonly byte[] _data = new byte[32 * 1024];
        private int _used;
        private bool _abandoned;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            while (!_abandoned && !buffer.IsEmpty)
            {
                var count = Math.Min(_data.Length - _used, buffer.Length);
                buffer[..count].CopyTo(_data.AsSpan(_used));
                _used += count;
                buffer = buffer[count..];
                if (_used == _data.Length)
                {
                    Flush();
                }
            }
        }

        public override void Flush()
        {
            if (_used > 0 && !_abandoned)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Chunk(destination, "IDAT"u8, _data.AsSpan(0, _used));
                _used = 0;
            }
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        internal void Abandon()
        {
            _abandoned = true;
        }
    }
}
