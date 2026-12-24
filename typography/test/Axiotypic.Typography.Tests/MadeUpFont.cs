// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro.Otl;

namespace Axiotypic.Typography.Tests;

/// <summary>
/// A face with a few glyphs and hand-written layout tables, for tests that need no font file.
/// </summary>
internal sealed class MadeUpFont(
    IReadOnlyDictionary<uint, ushort> glyphs,
    ushort[] advanceWidths,
    byte[]? substitutions = null,
    byte[]? positions = null)
    : ShapingFont(
        substitutions is null ? null : LayoutTable.Parse(substitutions, extensionLookupType: 7, maxLookupType: 8),
        positions is null ? null : LayoutTable.Parse(positions, extensionLookupType: 9, maxLookupType: 9),
        GdefTable.Empty)
{
    public override int GlyphCount => 65_536;

    public override HorizontalMetrics? Metrics { get; } = new(advanceWidths);

    public override uint GetGlyphId(uint scalar)
    {
        return glyphs.GetValueOrDefault(scalar);
    }

    /// <summary>
    /// Writes a GSUB or GPOS table. Each lookup has one subtable, and no script or feature lists it: a test names the
    /// lookups to run in its plan.
    /// </summary>
    public static byte[] LayoutTableOf(params (ushort Type, ushort[] Subtable)[] lookups)
    {
        // The header is version 1.0, then the offsets of the script, feature and lookup lists. The first two are empty.
        List<ushort> words = [1, 0, 10, 12, 14, 0, 0, (ushort)lookups.Length];
        var offset = 2 + (2 * lookups.Length);
        foreach (var (_, subtable) in lookups)
        {
            words.Add((ushort)offset);
            offset += 8 + (2 * subtable.Length);
        }

        foreach (var (type, subtable) in lookups)
        {
            // No flags, and one subtable that starts right after this 8-byte header.
            words.AddRange([type, 0, 1, 8, .. subtable]);
        }

        var bytes = new byte[2 * words.Count];
        for (var i = 0; i < words.Count; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2 * i), words[i]);
        }

        return bytes;
    }
}
