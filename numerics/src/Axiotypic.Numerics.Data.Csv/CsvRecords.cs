// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Unicode;

namespace Axiotypic.Numerics.Data.Csv;

// The parser can pause after any byte, including within a UTF-8 character, CRLF or escaped quote.
// Store decoded text once per record. Typed parsers can read slices without allocating a string per cell.
internal sealed class CsvRecords(Stream stream, CsvOptions options)
{
    private enum State { Start, Text, Quoted, AfterQuote }

    // Each UTF-8 byte yields at most one UTF-16 code unit, including a code point split across reads.
    private const int BlockSize = 8192;
    private readonly byte[] _bytes = new byte[BlockSize];
    private readonly char[] _chars = new char[BlockSize];
    private int _buffered;
    private bool _invalidEncoding;
    private char[] _record = new char[BlockSize];
    private int _recordLength;
    private readonly List<(int Offset, int Length)> _fields = [];
    private int _offset;
    private State _state;
    private long _remaining = options.MaxBytes;
    private long _line = 1;
    private int _position;
    private int _length;
    private bool _first = true;
    private bool _afterCr;
    private bool _tooLong;
    private bool _end;
    private bool _ready;
    private int _records;

    internal int FieldCount => _fields.Count;
    internal bool TooLong(int index) => _fields[index].Length < 0;

    internal ReadOnlySpan<char> Field(int index)
    {
        var (offset, length) = _fields[index];
        return _record.AsSpan(offset, length);
    }

    internal long StartLine { get; private set; } = 1;

    internal IReadOnlyList<string> Header()
    {
        if (FieldCount == 0 || _fields.Exists(static f => f.Length < 0))
        {
            throw new InvalidDataException("The CSV header is missing or exceeds the field length limit.");
        }

        var names = new string[FieldCount];
        for (int i = 0; i < names.Length; i++)
        {
            names[i] = Field(i).ToString();
        }

        return names;
    }

    // Only probe for excess input after the caller has consumed all complete records within the limit.
    private Memory<byte> ReadBuffer =>
        _bytes.AsMemory(_buffered, _remaining == 0 ? 1 : (int)Math.Min(_remaining, BlockSize - _buffered));

    internal bool Read()
    {
        while (!Advance())
        {
            Decode(stream.Read(ReadBuffer.Span));
        }

        return _ready;
    }

    internal async ValueTask<bool> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        while (!Advance())
        {
            int count = await stream.ReadAsync(ReadBuffer, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            Decode(count);
        }

        return _ready;
    }

    private void Decode(int count)
    {
        if (count > _remaining)
        {
            throw new InvalidDataException($"The CSV input exceeds {options.MaxBytes} bytes.");
        }

        _remaining -= count;
        _end = count == 0;
        _position = 0;
        var bytes = _bytes.AsSpan(0, _buffered + count);
        var status = Utf8.ToUtf16(bytes, _chars, out int consumed, out _length,
            replaceInvalidSequences: false, isFinalBlock: _end);
        _invalidEncoding = status == OperationStatus.InvalidData;
        _buffered = 0;
        if (status == OperationStatus.NeedMoreData)
        {
            // Keep the incomplete character (at most three bytes) for the next read.
            bytes[consumed..].CopyTo(_bytes);
            _buffered = bytes.Length - consumed;
        }
    }

    // Return true at a record boundary or EOF, false only when another block is needed.
    private bool Advance()
    {
        if (_ready)
        {
            _ready = false;
            _records++;
            _fields.Clear();
            _recordLength = 0;
            _offset = 0;
            StartLine = _line;
        }

        // Each character of the block adds at most one to the record, so Append needs no check of its own.
        long needed = (long)_recordLength + _length - _position;
        if (needed > _record.Length)
        {
            if (needed > Array.MaxLength)
            {
                throw new InvalidDataException($"The record starting on line {StartLine} is too long.");
            }

            Array.Resize(ref _record, (int)Math.Min(Math.Max(needed, 2L * _record.Length), Array.MaxLength));
        }

        while (_position < _length)
        {
            char c = _chars[_position++];
            if (_first)
            {
                _first = false;
                if (c == '\uFEFF')
                {
                    continue;
                }
            }

            bool pairedLf = _afterCr && c == '\n';
            // The first record is the header. Stop before storing a field beyond the row limit.
            if (_records > options.Limits.MaxRows && !pairedLf)
            {
                throw new InvalidOperationException($"The input exceeds the limit of {options.Limits.MaxRows} records.");
            }

            _afterCr = c == '\r';
            if (c is '\r' or '\n')
            {
                if (!pairedLf)
                {
                    _line++;
                }

                if (_state != State.Quoted)
                {
                    if (pairedLf)
                    {
                        continue;
                    }

                    FinishField();
                    _ready = true;
                    return true;
                }
            }

            if (c == '"')
            {
                switch (_state)
                {
                    case State.Start:
                        _state = State.Quoted;
                        break;
                    case State.Quoted:
                        _state = State.AfterQuote;
                        break;
                    case State.AfterQuote:
                        Append(c);
                        _state = State.Quoted;
                        break;
                    default:
                        throw BadQuote();
                }
            }
            else if (_state == State.Quoted)
            {
                Append(c);
            }
            else if (c == options.Delimiter)
            {
                FinishField();
                if (FieldCount >= options.Limits.MaxColumns)
                {
                    throw new InvalidDataException($"The record starting on line {StartLine} exceeds the column limit.");
                }
            }
            else if (_state == State.AfterQuote)
            {
                throw BadQuote();
            }
            else
            {
                _state = State.Text;
                Append(c);
            }
        }

        // A bad byte in a later record must not mask a completed record or spoil a shorter preview.
        if (_invalidEncoding)
        {
            throw new InvalidDataException("The CSV input is not valid UTF-8.");
        }

        if (!_end)
        {
            return false;
        }

        if (_state == State.Quoted)
        {
            throw BadQuote();
        }

        if (FieldCount != 0 || _state != State.Start)
        {
            FinishField();
            _ready = true;
        }

        return true;
    }

    private void Append(char c)
    {
        if (_recordLength - _offset < options.Limits.MaxFieldLength)
        {
            _record[_recordLength++] = c;
        }
        else
        {
            _tooLong = true;
        }
    }

    private void FinishField()
    {
        _fields.Add((_offset, _tooLong ? -1 : _recordLength - _offset));
        _offset = _recordLength;
        _tooLong = false;
        _state = State.Start;
    }

    private InvalidDataException BadQuote() =>
        new($"Invalid CSV quoting in the record starting on line {StartLine}.");
}
