// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Processes;

/// <summary>
/// Reads the same lines as <see cref="StreamReader.ReadLineAsync(CancellationToken)"/>, but stops at one that is too long. So
/// a line that never ends cannot fill the memory. It leaves the stream open.
/// </summary>
/// <param name="stream">What to read.</param>
/// <param name="encoding">The encoding, unless the stream starts with the byte order mark of another.</param>
/// <param name="maxLength">The most characters in a line.</param>
/// <param name="fail">Makes the exception for a longer line.</param>
internal sealed class LineReader(Stream stream, Encoding encoding, int maxLength, Func<Exception> fail) : IDisposable
{
    /// <summary>
    /// The most bytes that are read at a time. Each read can wait for the processor, for 10 milliseconds or more on a busy
    /// computer with Windows. .NET reads 4096 bytes, and at that pace 16 MB took 45 seconds.
    /// </summary>
    public const int ReadSize = 32 * 1024;

    // The reader asks for more bytes at once if it got as many as it has room for, even if it already has the end of a line.
    // The program may not write more for a long time. So the reader has room for more than it ever gets, even if the start of
    // a byte order mark is left from the read before.
    private const int SpareSize = 8;

    private readonly StreamReader _reader = new(new PartStream(stream), encoding, detectEncodingFromByteOrderMarks: true, ReadSize + SpareSize);
    private readonly char[] _buffer = new char[4096];

    // What the buffer still holds.
    private int _position;
    private int _end;

    // The last line ended with a carriage return. A line feed right after it belongs to the same end.
    private bool _skipsLineFeed;

    /// <summary>Reads a line, or <see langword="null"/> at the end of the stream.</summary>
    public async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        // The start of a line that is longer than what the buffer held. It is not kept for the next line, because it would
        // keep its room too.
        StringBuilder? start = null;
        while (true)
        {
            if (_position == _end)
            {
                _position = 0;
                _end = await _reader.ReadAsync(_buffer, cancellationToken).ConfigureAwait(false);
                if (_end is 0)
                {
                    return start?.ToString();
                }
            }

            if (_skipsLineFeed)
            {
                _skipsLineFeed = false;
                if (_buffer[_position] is '\n')
                {
                    _position++;
                    continue;
                }
            }

            var rest = _buffer.AsSpan(_position, _end - _position);
            var length = rest.IndexOfAny('\r', '\n');
            var part = length < 0 ? rest : rest[..length];
            if ((start?.Length ?? 0) + part.Length > maxLength)
            {
                throw fail();
            }

            if (length < 0)
            {
                start = (start ?? new StringBuilder()).Append(part);
                _position = _end;
                continue;
            }

            _skipsLineFeed = rest[length] is '\r';
            _position += length + 1;
            return start is null ? part.ToString() : start.Append(part).ToString();
        }
    }

    public void Dispose() => _reader.Dispose();

    /// <summary>Gives at most <see cref="ReadSize"/> bytes at a time. It leaves the inner stream open.</summary>
    private sealed class PartStream(Stream inner) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.ReadAsync(buffer[..Math.Min(buffer.Length, ReadSize)], cancellationToken);

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
