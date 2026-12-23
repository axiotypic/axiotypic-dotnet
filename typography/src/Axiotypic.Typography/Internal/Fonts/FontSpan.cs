// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;

namespace Axiotypic.Typography.Internal.Fonts;

/// <summary>
/// Part of a font, read as big-endian numbers. Reading past the end throws a <see cref="TypographyException"/> that names
/// the table or the glyph.
/// </summary>
/// <param name="bytes">The part of the font.</param>
/// <param name="table">The tag of the table, or null for the list of tables at the start of the file.</param>
/// <param name="glyph">The glyph, if the part is one.</param>
internal readonly ref struct FontSpan(ReadOnlySpan<byte> bytes, string? table, int? glyph = null)
{
    private readonly ReadOnlySpan<byte> _bytes = bytes;

    public int Length => _bytes.Length;

    public byte Byte(int at)
    {
        return Slice(at, 1)[0];
    }

    public ushort UInt16(int at)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(Slice(at, 2));
    }

    public short Int16(int at)
    {
        return BinaryPrimitives.ReadInt16BigEndian(Slice(at, 2));
    }

    public uint UInt32(int at)
    {
        return BinaryPrimitives.ReadUInt32BigEndian(Slice(at, 4));
    }

    /// <summary>Reads a number from -2 to just under 2, with 14 bits after the point.</summary>
    public double Fraction(int at)
    {
        return Int16(at) / 16_384.0;
    }

    /// <summary>Gets the part from a position to the end.</summary>
    public FontSpan From(uint at)
    {
        return at <= _bytes.Length ? new(_bytes[(int)at..], table, glyph) : throw TooShort(at);
    }

    /// <summary>Gets the first part, of a length that the font gives.</summary>
    public FontSpan Take(uint length)
    {
        Require(length);
        return new(_bytes[..(int)length], table, glyph);
    }

    /// <summary>Checks that at least this many bytes are present.</summary>
    public void Require(long length)
    {
        if (length > _bytes.Length)
        {
            throw Damaged($"has {_bytes.Length} bytes and needs {length}");
        }
    }

    /// <summary>Makes the exception for a problem found here. The problem is the rest of a sentence.</summary>
    public TypographyException Damaged(string problem)
    {
        var place = glyph is not null ? $"Glyph {glyph}" : table is not null ? $"Table '{table}'" : "The list of tables";
        return FontError.Damaged($"{place} {problem}.");
    }

    private ReadOnlySpan<byte> Slice(int at, int length)
    {
        return at >= 0 && at <= _bytes.Length - length ? _bytes.Slice(at, length) : throw TooShort(at);
    }

    private TypographyException TooShort(long at)
    {
        return Damaged($"has {_bytes.Length} bytes, too few to read position {at}");
    }
}
