// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Fonts;
using Axiotypic.Typography.Internal.SharpAstro.IO;

namespace Axiotypic.Typography.Internal.SharpAstro.Otl;

// Adapted from https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/Otl/Anchor.cs
// Copyright (c) 2026 Sebastian Godelet / SharpAstro contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>
/// The attachment point for cursive and mark positioning (GPOS types 3 to 6).
/// All three anchor formats give coordinates in font units. Layout uses these coordinates
/// without hinting, device adjustments or font variations.
///
/// <para>Spec: https://learn.microsoft.com/typography/opentype/spec/gpos#anchor-tables</para>
/// </summary>
internal static class Anchor
{
    /// <summary>
    /// Read the anchor at <paramref name="offset"/> within <paramref name="table"/>
    /// (offset relative to the containing MarkArray/BaseArray/etc., per spec). A zero offset
    /// means "no anchor" — the caller treats that as no attachment, exactly as HarfBuzz does.
    /// </summary>
    public static bool TryGet(ReadOnlySpan<byte> table, int offset, out short x, out short y)
    {
        x = 0;
        y = 0;
        if (offset == 0)
        {
            return false;
        }

        var r = new BigEndianReader(BigEndianReader.From(table, offset));
        var format = r.ReadUInt16();
        if (format is < 1 or > 3)
        {
            throw LayoutException.Unsupported($"has an anchor in format {format}");
        }

        x = r.ReadInt16();
        y = r.ReadInt16();
        // Check that the contour point (format 2) or both device offsets (format 3) fit.
        r.Skip((format - 1) * 2);
        return true;
    }
}
