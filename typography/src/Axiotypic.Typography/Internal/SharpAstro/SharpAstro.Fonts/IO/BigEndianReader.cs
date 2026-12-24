// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using Axiotypic.Typography.Internal.Fonts;

namespace Axiotypic.Typography.Internal.SharpAstro.IO;

// Adapted from https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts/IO/BigEndianReader.cs
// Copyright (c) 2026 Sebastian Godelet / SharpAstro contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>
/// Span-based big-endian reader. All OpenType / SFNT data is big-endian.
/// Cheap to copy by value; use <c>ref</c> at hot paths if you want
/// to mutate position in place. Reading past the end throws a <see cref="LayoutException"/>.
/// </summary>
internal ref struct BigEndianReader
{
    private readonly ReadOnlySpan<byte> _data;
    private int _pos;

    public BigEndianReader(ReadOnlySpan<byte> data, int offset = 0)
    {
        _data = data;
        _pos = offset;
    }

    public int Position
    {
        readonly get => _pos;
        set => _pos = value;
    }

    public readonly int Length => _data.Length;
    public readonly int Remaining => _data.Length - _pos;
    public readonly ReadOnlySpan<byte> Data => _data;

    public void Skip(int count) => _pos += count;

    public byte ReadByte() => ReadBytes(1)[0];

    public sbyte ReadSByte() => (sbyte)ReadByte();

    public ushort ReadUInt16() => BinaryPrimitives.ReadUInt16BigEndian(ReadBytes(2));

    public short ReadInt16() => BinaryPrimitives.ReadInt16BigEndian(ReadBytes(2));

    public uint ReadUInt24()
    {
        var v = ReadBytes(3);
        return ((uint)v[0] << 16) | ((uint)v[1] << 8) | v[2];
    }

    public uint ReadUInt32() => BinaryPrimitives.ReadUInt32BigEndian(ReadBytes(4));

    public int ReadInt32() => BinaryPrimitives.ReadInt32BigEndian(ReadBytes(4));

    public long ReadInt64() => BinaryPrimitives.ReadInt64BigEndian(ReadBytes(8));

    /// <summary>16.16 fixed-point as float.</summary>
    public float ReadFixed1616() => ReadInt32() / 65536f;

    /// <summary>2.14 fixed-point (F2DOT14) as float.</summary>
    public float ReadF2Dot14() => ReadInt16() / 16384f;

    /// <summary>FWORD: 16-bit signed, design units.</summary>
    public short ReadFWord() => ReadInt16();

    /// <summary>UFWORD: 16-bit unsigned, design units.</summary>
    public ushort ReadUFWord() => ReadUInt16();

    /// <summary>4-byte tag (e.g. "cmap").</summary>
    public Tag ReadTag() => new(ReadUInt32());

    public ReadOnlySpan<byte> ReadBytes(int count)
    {
        if (count > Remaining)
        {
            throw LayoutException.TooShort();
        }

        var slice = _data.Slice(_pos, count);
        _pos += count;
        return slice;
    }

    /// <summary>Read a uint16 at a fixed place, for data that is searched and not read in order.</summary>
    public static ushort ReadUInt16At(ReadOnlySpan<byte> data, int offset)
        => offset >= 0 && offset <= data.Length - 2
            ? (ushort)((data[offset] << 8) | data[offset + 1])
            : throw LayoutException.TooShort();

    /// <summary>The part of a table from an offset that the font gives. Zero means that the part is absent, so a caller
    /// that can do without it checks for zero first.</summary>
    public static ReadOnlySpan<byte> From(ReadOnlySpan<byte> data, int offset)
        => offset > 0 && offset <= data.Length ? data[offset..] : throw LayoutException.TooShort();
}
