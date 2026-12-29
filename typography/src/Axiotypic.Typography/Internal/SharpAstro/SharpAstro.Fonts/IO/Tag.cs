// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Typography.Internal.SharpAstro.IO;

// Adapted from https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts/IO/Tag.cs
// Copyright (c) 2026 Sebastian Godelet / SharpAstro contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>
/// 4-byte ASCII tag (e.g. "cmap", "head") stored as a big-endian uint.
/// </summary>
internal readonly record struct Tag(uint Value)
{
    public Tag(ReadOnlySpan<char> ascii) : this(FromAscii(ascii)) { }

    public static Tag Parse(string ascii) => new((ReadOnlySpan<char>)ascii);

    // A font controls both the tags and the size of the script and language dictionaries.
    public override int GetHashCode() => HashCode.Combine(Value);

    private static uint FromAscii(ReadOnlySpan<char> ascii)
    {
        if (ascii.Length != 4)
        {
            throw new ArgumentException("Tag must be exactly 4 ASCII characters.", nameof(ascii));
        }

        return ((uint)(byte)ascii[0] << 24)
             | ((uint)(byte)ascii[1] << 16)
             | ((uint)(byte)ascii[2] << 8)
             | (byte)ascii[3];
    }

    public override string ToString()
    {
        Span<byte> bytes = stackalloc byte[4];
        bytes[0] = (byte)((Value >> 24) & 0xFF);
        bytes[1] = (byte)((Value >> 16) & 0xFF);
        bytes[2] = (byte)((Value >> 8) & 0xFF);
        bytes[3] = (byte)(Value & 0xFF);
        return Encoding.ASCII.GetString(bytes);
    }
}
