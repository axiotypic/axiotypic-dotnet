// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Planning;
using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro.IO;

namespace Axiotypic.Typography.Internal.SharpAstro;

// Adapted from https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/Shaper.cs
// Copyright (c) 2026 Sebastian Godelet / SharpAstro contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>
/// The shaping entry point: dispatches a run to the shaper for its script and returns the
/// shaped <see cref="ShapeBuffer"/> (glyph ids, clusters, and position deltas in font units).
///
/// <para><b>H4 status:</b> the full non-variable lookup set is applied — GSUB 1 (single), 2
/// (multiple), 3 (alternate), 4 (ligature), 5/6 (context/chained context), 8 (reverse chaining)
/// and GPOS 1 (single), 2 (pair), 3 (cursive), 4/5/6 (mark attachment), 7/8 (context/chained
/// context). Two shapers select by script: <see cref="ArabicShaper"/> for <c>arab</c> (cursive
/// joining → positional forms) and <see cref="DefaultShaper"/> for everything else (Latin, Greek,
/// Cyrillic, CJK, and RTL Hebrew). RTL runs are bracket-mirrored and reversed into visual
/// order. There is no normalization pass: marks are reordered by canonical combining class, but
/// nothing is composed/decomposed. <see cref="MappedRun"/> does that before shaping.</para>
/// </summary>
internal static class Shaper
{
    private static readonly Tag ArabicScript = new("arab");
    private static readonly DefaultShaper Default = new();
    private static readonly ArabicShaper Arabic = new();

    /// <summary>
    /// Shape one single-script, single-direction run in place. The buffer must have been filled
    /// with <see cref="MappedRun.AddTo"/> or <see cref="ShapeBuffer.AddText"/>; on return it holds
    /// glyph ids (visual order for RTL), clusters, and position deltas in font units.
    /// <paramref name="plan"/> holds the lookups to run, resolved from <paramref name="font"/> for the run's script.
    /// </summary>
    /// <exception cref="TypographyException">A lookup is damaged or unsupported, or the font asks for far more work than
    /// the text needs. The buffer then holds a partial result: clear it before using it again.</exception>
    public static void Shape(ShapingFont font, ShapePlan plan, ShapeBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(buffer);
        if (buffer.Length == 0)
        {
            return;
        }

        buffer.StartLimits();
        SelectShaper(plan.Script).Shape(font, plan, buffer);
    }

    /// <summary>The shaper for <paramref name="script"/>. A <see cref="ShapePlan"/> resolves the
    /// same shaper's feature set.</summary>
    internal static ShaperBase SelectShaper(Tag script)
        => script == ArabicScript ? Arabic : Default;
}
