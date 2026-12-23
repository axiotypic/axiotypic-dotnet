// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Meziantou.Framework;

namespace Axiotypic.Typography.Internal.Unicode;

/// <summary>
/// The Unicode properties and algorithms that shaping needs. Only this class names the package that supplies them.
/// Each character is a Unicode scalar value.
/// </summary>
/// <remarks>
/// <see cref="string.Normalize()"/> is not a substitute. It follows the Unicode version of the platform, and in
/// invariant mode it changes nothing.
/// </remarks>
internal static class UnicodeLookup
{
    /// <summary>
    /// Gets the most characters that <see cref="Decompose"/> writes.
    /// </summary>
    public static int MaxParts => UnicodeNormalization.MaxCanonicalDecompositionLength;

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

    /// <summary>
    /// Gets whether a character normally draws nothing, such as a joiner or a variation selector. A face often has no
    /// glyph for one.
    /// </summary>
    public static bool IsDefaultIgnorable(uint scalar)
    {
        return UnicodeProperties.IsDefaultIgnorable(checked((int)scalar));
    }

    /// <summary>
    /// Writes the characters that a composed character stands for, such as a letter and its accent, and returns their
    /// number. Any other character is written unchanged, also one that only looks similar to another, such as '²'.
    /// </summary>
    /// <param name="scalar">The character.</param>
    /// <param name="parts">Receives the parts. It holds at least <see cref="MaxParts"/>.</param>
    public static int Decompose(uint scalar, Span<uint> parts)
    {
        Span<int> codePoints = stackalloc int[MaxParts];
        var count = UnicodeNormalization.GetCanonicalDecomposition(checked((int)scalar), codePoints);
        for (var i = 0; i < count; i++)
        {
            parts[i] = (uint)codePoints[i];
        }

        return count;
    }

    /// <summary>
    /// Gets the character that stands for a letter and the mark after it, if normalization form C uses one.
    /// </summary>
    public static bool TryCompose(uint first, uint second, out uint composite)
    {
        var found = UnicodeNormalization.TryComposeCanonical(checked((int)first), checked((int)second), out var result);
        composite = (uint)result;
        return found;
    }

    /// <summary>
    /// Gets the length, in UTF-16 units, of the first grapheme of a text.
    /// </summary>
    public static int GetGraphemeLength(ReadOnlySpan<char> text)
    {
        return Meziantou.Framework.Unicode.GetGraphemeClusterLength(text);
    }

    /// <summary>
    /// Splits a text where the script changes. Shared characters, such as spaces, join the run before them, or the first
    /// run at the start of the text.
    /// </summary>
    public static List<ScriptRun> SplitScripts(ReadOnlySpan<char> text)
    {
        List<ScriptRun> runs = [];
        foreach (var run in Meziantou.Framework.Unicode.EnumerateScriptRuns(text))
        {
            // For shared characters alone, the package names the first script that uses them: Cherokee for an accent.
            var script = Has(text.Slice(run.Index, run.Length), run.Script) ? run.Script : UnicodeScript.Common;
            runs.Add(new(new(run.Index, run.Length), UnicodeScripts.GetIso15924Code(script)));
        }

        return runs;

        static bool Has(ReadOnlySpan<char> text, UnicodeScript script)
        {
            foreach (var rune in text.EnumerateRunes())
            {
                if (UnicodeScripts.GetScript(rune) == script)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
