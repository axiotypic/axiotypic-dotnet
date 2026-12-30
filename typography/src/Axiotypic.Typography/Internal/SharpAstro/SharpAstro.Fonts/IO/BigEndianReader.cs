// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using Axiotypic.Typography.Internal.Fonts;

namespace Axiotypic.Typography.Internal.SharpAstro.IO;

// Adapted from https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts/IO/BigEndianReader.cs
// Copyright (c) 2026 Sebastian Godelet / SharpAstro contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>Reads layout data in big-endian order. Even skipped fields must fit in the table.</summary>
internal ref struct BigEndianReader(ReadOnlySpan<byte> data)
{
    private ReadOnlySpan<byte> _remaining = data;

    public readonly int Remaining => _remaining.Length;

    public void Skip(int count) => ReadBytes(count);

    public ushort ReadUInt16() => BinaryPrimitives.ReadUInt16BigEndian(ReadBytes(2));

    public short ReadInt16() => BinaryPrimitives.ReadInt16BigEndian(ReadBytes(2));

    public uint ReadUInt32() => BinaryPrimitives.ReadUInt32BigEndian(ReadBytes(4));

    public Tag ReadTag() => new(ReadUInt32());

    private ReadOnlySpan<byte> ReadBytes(int count)
    {
        if ((uint)count > (uint)Remaining)
        {
            throw LayoutException.TooShort();
        }

        var slice = _remaining[..count];
        _remaining = _remaining[count..];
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
