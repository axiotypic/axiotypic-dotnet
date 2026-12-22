// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Optional probe only. Bind the three shaper helpers to the public Unicode 18 property API.
global using JoiningType = Meziantou.Framework.UnicodeJoiningType;
using Meziantou.Framework;

namespace SharpAstro.Fonts.Shaping.Ucd;

internal static class Joining
{
    public static JoiningType Get(uint scalar) => UnicodeProperties.GetJoiningType(checked((int)scalar));
}

internal static class CanonicalCombiningClass
{
    public static byte Get(uint scalar) => UnicodeProperties.GetCanonicalCombiningClass(checked((int)scalar));
}

internal static class BidiMirroring
{
    public static uint Get(uint scalar) =>
        UnicodeProperties.TryGetBidiMirroringGlyph(checked((int)scalar), out int other) ? (uint)other : scalar;
}
