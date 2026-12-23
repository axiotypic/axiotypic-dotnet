// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.SharpAstro.IO;

namespace Axiotypic.Typography.Internal.SharpAstro;

// Adapted from https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/Shapers/DefaultShaper.cs
// Copyright (c) 2026 Sebastian Godelet / SharpAstro contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>
/// The default shaper for non-cursive scripts — Latin, Greek, Cyrillic, CJK, and Hebrew. It
/// runs the script-independent feature set and relies on <see cref="ShaperBase"/> for RTL
/// mirroring + reversal, so Hebrew (RTL, non-joining) needs nothing beyond the base. No
/// per-glyph masks: every feature applies to the whole run.
/// </summary>
internal sealed class DefaultShaper : ShaperBase
{
    // rlig is only meaningful once a shaper assigns joining masks but is harmless to enable
    // generally (HarfBuzz enables it by default too).
    internal override Tag[] GsubFeatures { get; } =
        [new("locl"), new("ccmp"), new("liga"), new("clig"), new("calt"), new("rclt"), new("rlig")];

    internal override Tag[] GposFeatures { get; } =
        [new("locl"), new("curs"), new("dist"), new("kern"), new("mark"), new("mkmk"), new("abvm"), new("blwm")];
}
