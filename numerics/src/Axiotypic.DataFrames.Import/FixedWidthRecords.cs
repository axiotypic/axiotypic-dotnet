// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Import;

// Finds each record in the stream and holds only the bytes around the current one.
internal sealed class FixedWidthRecords
{
    // CR and LF.
    internal const int LineEndingLength = 2;

    private const int BlockSize = 65_536;
    private readonly Stream _stream;
    private readonly int _recordLength;
    private readonly bool _hasLineEndings;
    private readonly byte[] _bytes;
    private int _start;
    private int _end;
    private int _next;
    private long _skipped;
    private bool _first = true;
    private bool _isLast;
    private bool _found;

    internal FixedWidthRecords(Stream stream, FixedWidthLayout layout)
    {
        _stream = stream;
        _recordLength = layout.RecordLength;
        _hasLineEndings = layout.HasLineEndings;
        _bytes = new byte[Math.Max(BlockSize, _recordLength + LineEndingLength)];
    }

    // The length of the current record, which can differ from the one in the layout.
    internal long Length { get; private set; }

    // The bytes of the current record, if it has the right length.
    internal ReadOnlySpan<byte> Bytes => _bytes.AsSpan(_start, _recordLength);

    internal bool Read()
    {
        while (!Advance())
        {
            Add(_stream.Read(Free.Span));
        }

        return _found;
    }

    internal async ValueTask<bool> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        while (!Advance())
        {
            int count = await _stream.ReadAsync(Free, cancellationToken).ConfigureAwait(false);
            // A stream may return data even after cancellation.
            cancellationToken.ThrowIfCancellationRequested();
            Add(count);
        }

        return _found;
    }

    private Memory<byte> Free => _bytes.AsMemory(_end);

    private void Add(int count)
    {
        _end += count;
        _isLast = count == 0;
    }

    // Returns true at a record or at the end of the input, and false if it needs more bytes.
    private bool Advance()
    {
        if (_found)
        {
            _start = _next;
            _found = false;
        }

        if (_first)
        {
            if (_end < 3 && !_isLast)
            {
                return false;
            }

            _first = false;
            _start = _bytes.AsSpan(0, _end).StartsWith("\uFEFF"u8) ? 3 : 0;
        }

        var rest = _bytes.AsSpan(_start, _end - _start);
        if (_hasLineEndings ? FindLine(rest) : FindBlock(rest))
        {
            return true;
        }

        // Make room for the rest of the record.
        rest.CopyTo(_bytes);
        _end -= _start;
        _start = 0;
        return false;
    }

    private bool FindLine(ReadOnlySpan<byte> rest)
    {
        int end = rest.IndexOf((byte)'\n');
        if (end < 0)
        {
            if (!_isLast)
            {
                // Count a record that is too long without keeping it. A last CR can belong to a line ending.
                if (rest.Length >= _recordLength + LineEndingLength)
                {
                    int kept = rest[^1] == '\r' ? 1 : 0;
                    _skipped += rest.Length - kept;
                    _start = _end - kept;
                }

                return false;
            }

            return End(rest.Length);
        }

        int length = end > 0 && rest[end - 1] == '\r' ? end - 1 : end;
        return Found(length, end + 1);
    }

    private bool FindBlock(ReadOnlySpan<byte> rest) =>
        rest.Length >= _recordLength ? Found(_recordLength, _recordLength) : _isLast && End(rest.Length);

    private bool End(int length) => length + _skipped == 0 || Found(length, length);

    private bool Found(int length, int consumed)
    {
        Length = length + _skipped;
        _skipped = 0;
        _next = _start + consumed;
        _found = true;
        return true;
    }
}
