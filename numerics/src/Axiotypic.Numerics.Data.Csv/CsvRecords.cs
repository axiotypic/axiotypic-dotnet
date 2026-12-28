// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text;

namespace Axiotypic.Numerics.Data.Csv;

// The parser can pause after any byte, including within a UTF-8 character, CRLF or escaped quote.
// Store decoded text once per record. Typed parsers can read slices without allocating a string per cell.
internal sealed class CsvRecords(Stream stream, CsvOptions options)
{
    private enum State { Start, Text, Quoted, AfterQuote }

    private static readonly UTF8Encoding s_utf8 = new(false, true);
    private readonly Decoder _decoder = s_utf8.GetDecoder();
    private readonly byte[] _bytes = new byte[8192];
    private readonly char[] _chars = new char[s_utf8.GetMaxCharCount(8192)];
    private readonly ArrayBufferWriter<char> _record = new();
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
        return _record.WrittenSpan.Slice(offset, length);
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

    // At the byte limit, read one byte to distinguish exact EOF from a truncated file.
    private int Requested => _remaining >= _bytes.Length ? _bytes.Length : (int)_remaining + 1;

    internal bool Read()
    {
        while (!Advance())
        {
            Decode(stream.Read(_bytes.AsSpan(0, Requested)));
        }

        return _ready;
    }

    internal async ValueTask<bool> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        while (!Advance())
        {
            int count = await stream.ReadAsync(_bytes.AsMemory(0, Requested), cancellationToken).ConfigureAwait(false);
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
        try
        {
            _length = _decoder.GetChars(_bytes.AsSpan(0, count), _chars, flush: _end);
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidDataException("The CSV input is not valid UTF-8.");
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
            _record.ResetWrittenCount();
            _offset = 0;
            StartLine = _line;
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
        if (_record.WrittenCount - _offset < options.Limits.MaxFieldLength)
        {
            _record.GetSpan(1)[0] = c;
            _record.Advance(1);
        }
        else
        {
            _tooLong = true;
        }
    }

    private void FinishField()
    {
        _fields.Add((_offset, _tooLong ? -1 : _record.WrittenCount - _offset));
        _offset = _record.WrittenCount;
        _tooLong = false;
        _state = State.Start;
    }

    private InvalidDataException BadQuote() =>
        new($"Invalid CSV quoting in the record starting on line {StartLine}.");
}
