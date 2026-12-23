// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Meziantou.Framework;

namespace Axiotypic.Typography.Internal.Unicode;

/// <summary>
/// The Unicode properties that the shaper reads. Only this class names the package that supplies them.
/// Each method takes a Unicode scalar value.
/// </summary>
internal static class UnicodeLookup
{
    /// <summary>
    /// Gets how a letter connects to its neighbors in a cursive script.
    /// </summary>
    public static JoiningType GetJoiningType(uint scalar)
    {
        return UnicodeProperties.GetJoiningType(checked((int)scalar)) switch
        {
            UnicodeJoiningType.NonJoining => JoiningType.NonJoining,
            UnicodeJoiningType.Transparent => JoiningType.Transparent,
            UnicodeJoiningType.DualJoining => JoiningType.DualJoining,
            UnicodeJoiningType.RightJoining => JoiningType.RightJoining,
            UnicodeJoiningType.LeftJoining => JoiningType.LeftJoining,
            UnicodeJoiningType.JoinCausing => JoiningType.JoinCausing,
            var other => throw new UnreachableException($"Unexpected joining type {other}."),
        };
    }

    /// <summary>
    /// Gets the canonical combining class, which orders the marks on a letter. It is 0 for anything that never moves.
    /// </summary>
    public static byte GetCombiningClass(uint scalar)
    {
        return UnicodeProperties.GetCanonicalCombiningClass(checked((int)scalar));
    }

    /// <summary>
    /// Gets whether a character is a combining mark, which belongs to the letter before it.
    /// </summary>
    public static bool IsMark(uint scalar)
    {
        return UnicodeProperties.GetGeneralCategory(checked((int)scalar)) is
            UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
    }

    /// <summary>
    /// Gets the character to draw in its place in right-to-left text, such as ')' for '('. A character with no mirror
    /// is returned unchanged.
    /// </summary>
    public static uint GetMirror(uint scalar)
    {
        return UnicodeProperties.TryGetBidiMirroringGlyph(checked((int)scalar), out var mirror) ? (uint)mirror : scalar;
    }
}
