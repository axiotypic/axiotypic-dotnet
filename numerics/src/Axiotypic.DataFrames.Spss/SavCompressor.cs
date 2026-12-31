// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;

namespace Axiotypic.DataFrames.Spss;

// Writes the cells of all rows. Each block starts with 8 codes of one byte. The cells that do not fit in a code follow.
internal sealed class SavCompressor(SavWriter target)
{
    private const int CellSize = SavDictionary.CellSize;
    private const int Bias = 100;

    private readonly byte[] _codes = new byte[CellSize];
    private readonly byte[] _others = new byte[CellSize * CellSize];
    private int _count;
    private int _length;

    internal void Add(ReadOnlySpan<byte> cells, bool isText)
    {
        for (; !cells.IsEmpty; cells = cells[CellSize..])
        {
            var cell = cells[..CellSize];
            byte code = isText
                ? cell.ContainsAnyExcept((byte)' ') ? SavRows.NextCell : SavRows.Spaces
                : ToCode(BinaryPrimitives.ReadDoubleLittleEndian(cell));
            if (code == SavRows.NextCell)
            {
                cell.CopyTo(_others.AsSpan(_length));
                _length += CellSize;
            }

            _codes[_count++] = code;
            if (_count == CellSize)
            {
                Flush();
            }
        }
    }

    internal void End()
    {
        _codes[_count++] = SavRows.End;
        _codes.AsSpan(_count).Clear();
        Flush();
    }

    // A whole number from -99 to 151 fits in a code. Minus zero does not, because the code would lose its sign.
    private static byte ToCode(double value) => value == -double.MaxValue ? SavRows.Missing
        : value is > -Bias and < SavRows.End - Bias && value == Math.Floor(value) && !(value == 0 && double.IsNegative(value))
            ? (byte)(value + Bias)
            : SavRows.NextCell;

    private void Flush()
    {
        _ = target.Bytes(_codes).Bytes(_others.AsSpan(0, _length));
        (_count, _length) = (0, 0);
    }
}
