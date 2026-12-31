// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;

namespace Axiotypic.DataFrames.Spss;

// The cells of every row, in order. The constructor checks that all of them are there before anything is allocated.
internal sealed class SavRows
{
    private const int CellSize = SavDictionary.CellSize;

    // The codes in a compressed file that do not stand for a small number.
    private const byte Padding = 0;
    internal const byte End = 252;
    internal const byte NextCell = 253;
    internal const byte Spaces = 254;
    internal const byte Missing = 255;

    private readonly ReadOnlyMemory<byte> _data;
    private readonly SavDictionary _dictionary;
    private readonly byte[] _row;
    private readonly byte[] _small;
    private readonly byte[] _missing;
    private readonly bool[] _isText;
    private int _position;
    private int _block;
    private int _code = CellSize;

    internal SavRows(SavBytes input, SavDictionary dictionary, SpssOptions options)
    {
        _data = input.Rest;
        _dictionary = dictionary;
        var (cells, hasEnd) = dictionary.IsCompressed ? CountCompressed(_data.Span) : (_data.Length / CellSize, false);
        if (!dictionary.IsCompressed && _data.Length % CellSize != 0)
        {
            throw SavBytes.EndsEarly();
        }

        int width = dictionary.CellsPerRow;
        if (dictionary.RowCount is { } claimed)
        {
            // A division cannot overflow, and a multiplication could.
            long whole = cells / width;
            if (claimed > whole)
            {
                throw SavBytes.EndsEarly();
            }

            if (claimed < whole || cells % width != 0)
            {
                throw new InvalidDataException($"The file says that it has {claimed} rows, but it has more.");
            }
        }
        else if (cells % width != 0)
        {
            throw SavBytes.EndsEarly();
        }
        else if (!hasEnd && !options.AllowUnknownRowCount)
        {
            throw new InvalidDataException(
                "The file gives neither its number of rows nor an end mark, so it may have been cut short. Set SpssOptions.AllowUnknownRowCount to read it.");
        }

        Count = cells / width;
        if (Count > options.Limits.MaxRows)
        {
            throw new InvalidOperationException($"The file exceeds the limit of {options.Limits.MaxRows} rows.");
        }

        if (!dictionary.IsCompressed)
        {
            (_row, _small, _missing, _isText) = ([], [], [], []);
            return;
        }

        _row = new byte[width * CellSize];
        _isText = dictionary.TextCells();
        _small = new byte[End * CellSize];
        for (int code = 0; code < End; code++)
        {
            Write(_small.AsSpan(code * CellSize, CellSize), code - dictionary.Bias, input.IsBigEndian);
        }

        _missing = new byte[CellSize];
        Write(_missing, dictionary.SystemMissing, input.IsBigEndian);
    }

    internal int Count { get; }

    // The bytes of the next row, which stay valid until the next call.
    internal ReadOnlySpan<byte> Next()
    {
        int length = _dictionary.CellsPerRow * CellSize;
        if (!_dictionary.IsCompressed)
        {
            var row = _data.Span.Slice(_position, length);
            _position += length;
            return row;
        }

        var data = _data.Span;
        for (int cell = 0; cell < _isText.Length; cell++)
        {
            byte code;
            do
            {
                if (_code == CellSize)
                {
                    _block = _position;
                    _position += CellSize;
                    _code = 0;
                }

                code = data[_block + _code++];
            }
            while (code == Padding);

            var target = _row.AsSpan(cell * CellSize, CellSize);
            if (code == NextCell)
            {
                data.Slice(_position, CellSize).CopyTo(target);
                _position += CellSize;
            }
            else if (code == Spaces && _isText[cell])
            {
                target.Fill((byte)' ');
            }
            else if (code == Missing && !_isText[cell])
            {
                _missing.CopyTo(target);
            }
            else if (code < End && (!_isText[cell] || code == _dictionary.Bias))
            {
                // In a text, the number zero stands for eight NUL bytes.
                _small.AsSpan(code * CellSize, CellSize).CopyTo(target);
            }
            else
            {
                throw new InvalidDataException("A cell has a code that does not fit its variable.");
            }
        }

        return _row;
    }

    private static void Write(Span<byte> target, double value, bool isBigEndian)
    {
        if (isBigEndian)
        {
            BinaryPrimitives.WriteDoubleBigEndian(target, value);
        }
        else
        {
            BinaryPrimitives.WriteDoubleLittleEndian(target, value);
        }
    }

    // Walks the codes without keeping a value. Each block of 8 codes is followed by the cells that did not fit in a code.
    private static (int Cells, bool HasEnd) CountCompressed(ReadOnlySpan<byte> data)
    {
        int cells = 0;
        int position = 0;
        while (position < data.Length)
        {
            if (data.Length - position < CellSize)
            {
                throw SavBytes.EndsEarly();
            }

            var codes = data.Slice(position, CellSize);
            position += CellSize;
            for (int i = 0; i < codes.Length; i++)
            {
                if (codes[i] == End)
                {
                    return data.Length == position && !codes[(i + 1)..].ContainsAnyExcept(Padding)
                        ? (cells, true)
                        : throw new InvalidDataException("The file has more after the mark that ends it.");
                }

                if (codes[i] == NextCell)
                {
                    if (data.Length - position < CellSize)
                    {
                        throw SavBytes.EndsEarly();
                    }

                    position += CellSize;
                }

                cells += codes[i] == Padding ? 0 : 1;
            }
        }

        return (cells, false);
    }
}
