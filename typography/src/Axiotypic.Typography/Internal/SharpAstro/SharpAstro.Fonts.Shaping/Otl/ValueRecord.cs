// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Typography.Internal.Fonts;
using Axiotypic.Typography.Internal.SharpAstro.IO;

namespace Axiotypic.Typography.Internal.SharpAstro.Otl;

// Adapted from https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/Otl/ValueRecord.cs
// Copyright (c) 2026 Sebastian Godelet / SharpAstro contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>GPOS placement and advance adjustments for horizontal layout, in font units.</summary>
internal readonly record struct ValueRecord(short XPlacement, short YPlacement, short XAdvance)
{
    // Each set bit in the low byte adds one 16-bit field. The high byte is reserved.
    // https://learn.microsoft.com/typography/opentype/spec/gpos
    public static int Size(ushort valueFormat)
        => valueFormat <= byte.MaxValue ? BitOperations.PopCount(valueFormat) * 2
            : throw LayoutException.Damaged("sets reserved position flags");

    public static ValueRecord Read(ref BigEndianReader reader, ushort valueFormat)
    {
        short x = (valueFormat & 1) != 0 ? reader.ReadInt16() : (short)0;
        short y = (valueFormat & 2) != 0 ? reader.ReadInt16() : (short)0;
        short advance = (valueFormat & 4) != 0 ? reader.ReadInt16() : (short)0;

        // Skip the vertical advance and device or variation offsets so the next record starts at the right byte.
        reader.Skip(Size((ushort)(valueFormat & ~7)));
        return new ValueRecord(x, y, advance);
    }
}
