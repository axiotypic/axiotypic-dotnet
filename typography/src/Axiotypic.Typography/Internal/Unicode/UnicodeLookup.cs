// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text;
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
    /// Gets whether a character can turn a part of a line from right to left. If none does, UAX #9 keeps the order of a
    /// line that starts at the left. See https://www.unicode.org/reports/tr9/.
    /// </summary>
    public static bool IsRightToLeft(uint scalar)
    {
        return UnicodeProperties.GetBidiClass(checked((int)scalar)) is
            UnicodeBidirectionalCategory.RightToLeft or
            UnicodeBidirectionalCategory.RightToLeftArabic or
            UnicodeBidirectionalCategory.ArabicNumber or
            UnicodeBidirectionalCategory.RightToLeftEmbedding or
            UnicodeBidirectionalCategory.RightToLeftOverride or
            UnicodeBidirectionalCategory.RightToLeftIsolate;
    }

    /// <summary>
    /// Finds out whether none of the given scripts uses a character. That holds for a character of another script, and for
    /// a mark that Unicode shares only between other scripts. A shared accent or sign is for every script.
    /// </summary>
    /// <param name="scalar">The character.</param>
    /// <param name="scripts">The ISO 15924 codes of the scripts.</param>
    /// <param name="other">
    /// The script that uses it instead, or <see langword="null"/> for several. Arabic stands for the ones that share a mark
    /// with it.
    /// </param>
    public static bool IsForOtherScripts(uint scalar, ReadOnlySpan<string> scripts, out string? other)
    {
        other = null;
        var script = UnicodeScripts.GetScript(new Rune(scalar));
        if (script is not (UnicodeScript.Common or UnicodeScript.Inherited))
        {
            other = UnicodeScripts.GetIso15924Code(script);
            return !scripts.Contains(other);
        }

        if (!IsMark(scalar))
        {
            return false;
        }

        Span<UnicodeScript> users = stackalloc UnicodeScript[UnicodeScripts.MaxScriptExtensionCount];
        users = users[..UnicodeScripts.GetScriptExtensions(checked((int)scalar), users)];
        foreach (var user in users)
        {
            if (user is UnicodeScript.Common or UnicodeScript.Inherited || scripts.Contains(UnicodeScripts.GetIso15924Code(user)))
            {
                return false;
            }
        }

        other = UsesArabic(scalar) ? "Arab" : users.Length == 1 ? UnicodeScripts.GetIso15924Code(users[0]) : null;
        return true;
    }

    /// <summary>
    /// Gets whether Arabic uses a character, perhaps with other scripts, such as the Arabic question mark.
    /// </summary>
    public static bool UsesArabic(uint scalar)
    {
        return UnicodeScripts.HasScriptExtension(checked((int)scalar), UnicodeScript.Arabic);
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
    /// Gets whether a character asks for another form of the character before it, such as a colored emoji.
    /// </summary>
    public static bool IsVariationSelector(uint scalar)
    {
        // The property Variation_Selector in PropList.txt of Unicode 18.
        return scalar is (>= 0x180B and <= 0x180D) or 0x180F or (>= 0xFE00 and <= 0xFE0F) or (>= 0xE0100 and <= 0xE01EF);
    }

    /// <summary>
    /// Gets whether a variation selector asks for another form than the ordinary one of the character before it.
    /// </summary>
    /// <remarks>
    /// The glyphs that the library reads are plain outlines, which is what the text selector U+FE0E asks for. The emoji
    /// selector U+FE0F means something only after a character that can be an emoji, as Unicode Technical Standard 51 says.
    /// The others ask for a special form, such as a zero with a stroke. The Unicode Standard, section 23.4, gives none to
    /// a mark or to a character that has parts, such as 'á'.
    /// </remarks>
    public static bool AsksForAnotherForm(uint scalar, uint selector)
    {
        Span<uint> parts = stackalloc uint[MaxParts];
        return selector switch
        {
            0xFE0E => false,
            0xFE0F => UnicodeEmoji.IsEmoji(checked((int)scalar)),
            _ => !IsMark(scalar) && !IsDefaultIgnorable(scalar) && Decompose(scalar, parts) == 1 && parts[0] == scalar,
        };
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
    /// run at the start of the text. A closing bracket has the script of its opening bracket.
    /// </summary>
    public static List<ScriptRun> SplitScripts(ReadOnlySpan<char> text)
    {
        List<ScriptRun> runs = [];
        List<UnicodeScript> found = []; // The script that the package gives each run
        List<(int Closing, int Run)> open = []; // The brackets that are not closed yet
        foreach (var run in Meziantou.Framework.Unicode.EnumerateScriptRuns(text))
        {
            found.Add(run.Script);
            var characters = text.Slice(run.Index, run.Length);
            var partner = MatchBrackets(characters, open, found);

            // Where several scripts share all the characters, the package names the first one: Cherokee for an accent.
            var script = Has(characters, run.Script) ? UnicodeScripts.GetIso15924Code(run.Script)
                : partner >= 0 ? runs[partner].Script
                : UnicodeScripts.GetIso15924Code(IsOnlyScript(characters) ? run.Script : UnicodeScript.Common);
            runs.Add(new(new(run.Index, run.Length), script));
        }

        return runs;
    }

    private static bool Has(ReadOnlySpan<char> text, UnicodeScript script)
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

    // Reads the brackets of the last run. Returns the earlier run that gave this one its script, or -1.
    private static int MatchBrackets(ReadOnlySpan<char> text, List<(int Closing, int Run)> open, List<UnicodeScript> found)
    {
        const int MaxOpen = 64; // Keeps the time linear. The package also forgets the outermost brackets.
        var current = found.Count - 1;
        var partner = -1;
        for (var length = 0; !text.IsEmpty; text = text[length..])
        {
            length = GetGraphemeLength(text);
            _ = Rune.DecodeFromUtf16(text, out var rune, out _);
            var type = UnicodeProperties.GetBidiPairedBracketType(rune.Value);
            if (type == UnicodeBidiPairedBracketType.None || !IsForEveryScript(text[..length]))
            {
                continue;
            }

            if (type == UnicodeBidiPairedBracketType.Close)
            {
                var match = open.FindLastIndex(bracket => bracket.Closing == rune.Value);
                if (match >= 0)
                {
                    var run = open[match].Run;
                    if (partner < 0 && run < current && found[run] == found[current])
                    {
                        partner = run;
                    }

                    open.RemoveRange(match, open.Count - match);
                }
            }
            else if (UnicodeProperties.TryGetBidiPairedBracket(rune.Value, out var closing))
            {
                if (open.Count == MaxOpen)
                {
                    open.RemoveAt(0);
                }

                open.Add((closing, current));
            }
        }

        return partner;
    }

    // The package pairs only brackets that every script uses, and not '「' or a bracket with a Greek mark.
    private static bool IsForEveryScript(ReadOnlySpan<char> text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            var script = UnicodeScripts.GetScript(rune);
            if (script is not (UnicodeScript.Common or UnicodeScript.Inherited) || !UnicodeScripts.HasScriptExtension(rune.Value, script))
            {
                return false;
            }
        }

        return true;
    }

    // Gets whether exactly one script uses all the characters. Characters that every script uses do not count.
    private static bool IsOnlyScript(ReadOnlySpan<char> text)
    {
        Span<UnicodeScript> scripts = stackalloc UnicodeScript[UnicodeScripts.MaxScriptExtensionCount];
        var count = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (count == 0)
            {
                count = UnicodeScripts.GetScriptExtensions(rune.Value, scripts);
                if (scripts[0] is UnicodeScript.Common or UnicodeScript.Inherited)
                {
                    count = 0;
                }

                continue;
            }

            var kept = 0;
            foreach (var script in scripts[..count])
            {
                if (UnicodeScripts.HasScriptExtension(rune.Value, script))
                {
                    scripts[kept++] = script;
                }
            }

            // A mark that has no script in common with its letter does not change the script of the letter.
            count = kept > 0 ? kept : count;
        }

        return count == 1;
    }
}
