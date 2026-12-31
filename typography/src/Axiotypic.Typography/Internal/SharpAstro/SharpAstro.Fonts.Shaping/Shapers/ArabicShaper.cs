// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Planning;
using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro.IO;
using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography.Internal.SharpAstro;

// Adapted from https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/Shapers/ArabicShaper.cs
// Copyright (c) 2026 Sebastian Godelet / SharpAstro contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>
/// Selects Arabic positional forms for the internal shaping comparisons. Two letters
/// join when the earlier one joins on its left and the later one on its right.
/// Characters with a transparent <see cref="JoiningType"/> do not interrupt the pair.
/// </summary>
internal sealed class ArabicShaper : ShaperBase
{
    private static readonly Tag Isol = new("isol");
    private static readonly Tag Fina = new("fina");
    private static readonly Tag Medi = new("medi");
    private static readonly Tag Init = new("init");

    // Application order is by lookup index regardless of this list; the order only fixes which
    // features exist and their mask-bit numbering. HarfBuzz runs these by default too.
    internal override Tag[] GsubFeatures { get; } =
        [
            new("locl"), new("ccmp"), Isol, Fina, Medi, Init, new("rlig"), new("calt"), new("rclt"), new("liga"),
            new("clig"), new("mset"),
        ];

    internal override Tag[] GposFeatures { get; } =
        [new("locl"), new("curs"), new("dist"), new("kern"), new("mark"), new("mkmk"), new("abvm"), new("blwm")];

    internal override Tag[] PerGlyphFeatures { get; } = [Isol, Fina, Medi, Init];

    protected override void AssignMasks(ShapingFont font, ShapeBuffer buffer, ShapePlan plan)
    {
        _ = font;
        var isolBit = plan.GsubFeatureMask(Isol);
        var finaBit = plan.GsubFeatureMask(Fina);
        var mediBit = plan.GsubFeatureMask(Medi);
        var initBit = plan.GsubFeatureMask(Init);
        var formMask = (ushort)(isolBit | finaBit | mediBit | initBit);
        if (formMask == 0)
        {
            return; // no positional-form features in the plan — nothing to select
        }

        var cps = buffer.GlyphsMutable; // codepoints (before mapping)
        var masks = buffer.MasksMutable;

        var prevIndex = -1;      // last non-transparent slot
        var prevCanLeft = false; // whether it connects on its left (toward the current slot)
        var prevJoins = false;   // whether it joins the letter before it. Its bit cannot tell, because a missing form has none.

        for (var i = 0; i < cps.Length; i++)
        {
            masks[i] = (ushort)(masks[i] & ~formMask); // clear form bits; transparent slots stay cleared
            var joiningType = UnicodeLookup.GetJoiningType(cps[i]);
            if (joiningType == JoiningType.Transparent)
            {
                continue;
            }

            var canRight = joiningType is JoiningType.RightJoining or JoiningType.DualJoining or JoiningType.JoinCausing;
            var canLeft = joiningType is JoiningType.LeftJoining or JoiningType.DualJoining or JoiningType.JoinCausing;

            var joinsPrev = prevIndex >= 0 && prevCanLeft && canRight;
            var bit = joinsPrev ? finaBit : isolBit;
            masks[i] = (ushort)(masks[i] | bit);

            if (joinsPrev)
            {
                // prev now also connects on its left → isolated becomes initial, final becomes medial.
                var promoted = prevJoins ? mediBit : initBit;
                masks[prevIndex] = (ushort)((masks[prevIndex] & ~formMask) | promoted);
            }

            prevIndex = i;
            prevCanLeft = canLeft;
            prevJoins = joinsPrev;
        }
    }
}
