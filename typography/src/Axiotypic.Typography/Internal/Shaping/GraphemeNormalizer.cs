// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography.Internal.Shaping;

/// <summary>
/// Chooses between composed and decomposed characters, according to the glyphs of one face. It changes nothing but the
/// canonical form, so characters such as '²' stay as they are.
/// </summary>
/// <remarks>
/// Graphemes can be normalized one at a time, because no pair of characters composes across two of them. The same holds
/// for the parts of a grapheme before and from an invisible character, such as a joiner. An instance reuses its lists,
/// so it is not safe to share between threads.
/// </remarks>
internal sealed class GraphemeNormalizer(ShapingFont font)
{
    private readonly List<MappedCharacter> _parts = [];
    private readonly List<MappedCharacter> _composed = [];

    // A composite that the face lacks, where one more mark can give a composite that it has: ṩ, for a face without ṣ.
    // The marks in it stay in the output, at these places, until then.
    private readonly List<int> _held = [];
    private MappedCharacter _pending;
    private int _pendingBase;
    private int _pendingClass;

    /// <summary>Whether a part with just this character can keep its original form.</summary>
    public static bool CanKeep(ShapingFont font, uint scalar)
    {
        // ASCII has no canonical decomposition, even when the font lacks the glyph.
        return scalar < 0x80 || HasGlyph(font, scalar);
    }

    /// <summary>
    /// Gets an equivalent form of one grapheme, or of a part of one, with its marks in canonical order. It composes what
    /// the face has composed, and decomposes the rest. The result is valid until the next call. The input can change.
    /// </summary>
    /// <remarks>
    /// It compares this form with the original one, and no others. As in HarfBuzz, a mark can therefore lack a glyph
    /// although another form has them all: 'o' with a circumflex and a dot below, in a face with only 'ọ', 'ô' and the dot.
    /// </remarks>
    public ReadOnlySpan<MappedCharacter> Normalize(List<MappedCharacter> grapheme)
    {
        var original = CollectionsMarshal.AsSpan(grapheme);
        Decompose(original);
        SortMarks(CollectionsMarshal.AsSpan(_parts));
        Compose();

        // The original can be better where the face lacks a part: é with one more mark, in a face without the acute.
        var composed = CollectionsMarshal.AsSpan(_composed);
        var missing = CountMissing(composed);
        if (missing == 0 || (missing, composed.Length).CompareTo((CountMissing(original), original.Length)) <= 0)
        {
            return composed;
        }

        SortMarks(original);
        return original;
    }

    private void Decompose(ReadOnlySpan<MappedCharacter> characters)
    {
        _parts.Clear();
        Span<uint> parts = stackalloc uint[UnicodeLookup.MaxParts];
        foreach (var character in characters)
        {
            foreach (var part in parts[..UnicodeLookup.Decompose(character.Scalar, parts)])
            {
                _parts.Add(character with { Scalar = part });
            }
        }
    }

    private static void SortMarks(Span<MappedCharacter> characters)
    {
        for (var start = 0; start < characters.Length; start++)
        {
            var end = start;
            var sorted = true;
            for (var previous = 0; end < characters.Length; end++)
            {
                var combiningClass = UnicodeLookup.GetCombiningClass(characters[end].Scalar);
                if (combiningClass == 0)
                {
                    break;
                }

                sorted &= previous <= combiningClass;
                previous = combiningClass;
            }

            if (!sorted)
            {
                // The position is in the low bits, so equal classes keep their typed order.
                var marks = characters[start..end];
                var keys = new ulong[marks.Length];
                for (var i = 0; i < keys.Length; i++)
                {
                    keys[i] = ((ulong)UnicodeLookup.GetCombiningClass(marks[i].Scalar) << 32) | (uint)i;
                }

                keys.AsSpan().Sort(marks);
            }

            start = end;
        }
    }

    // The composition of UAX #15, except that a composite must have a glyph.
    private void Compose()
    {
        _composed.Clear();
        _held.Clear();
        var letter = -1; // Where the character is that the next mark can join
        var previousClass = -1; // The class of the last mark after it, or -1 if nothing is between
        foreach (var part in _parts)
        {
            var combiningClass = (int)UnicodeLookup.GetCombiningClass(part.Scalar);
            var extended = default(MappedCharacter);
            if (_held.Count > 0 && TryCompose(_pending, _pendingClass, part, combiningClass, out extended)
                && HasGlyph(font, extended.Scalar))
            {
                // At most two marks wait, because a composite has at most four parts.
                _composed[_pendingBase] = extended;
                for (var i = _held.Count - 1; i >= 0; i--)
                {
                    _composed.RemoveAt(_held[i]);
                }

                _held.Clear();
                letter = _pendingBase;
                previousClass = _pendingClass;
                continue;
            }

            if (letter >= 0 && TryCompose(_composed[letter], previousClass, part, combiningClass, out var composite))
            {
                if (HasGlyph(font, composite.Scalar))
                {
                    _composed[letter] = composite;
                    _held.Clear();
                    continue;
                }

                if (_held.Count == 0)
                {
                    extended = composite;
                    _pendingBase = letter;
                    _pendingClass = previousClass;
                }
            }

            if (extended != default)
            {
                _pending = extended;
                _held.Add(_composed.Count);
            }
            else if (combiningClass == 0)
            {
                _held.Clear();
            }
            else
            {
                _pendingClass = combiningClass;
            }

            if (combiningClass == 0)
            {
                letter = _composed.Count;
                previousClass = -1;
            }
            else
            {
                previousClass = combiningClass;
            }

            _composed.Add(part);
        }
    }

    // A mark cannot reach the letter past another mark of its own class, because their order has a meaning.
    private static bool TryCompose(
        MappedCharacter letter, int previousClass, MappedCharacter mark, int markClass, out MappedCharacter composite)
    {
        composite = default;
        if (previousClass >= markClass || !UnicodeLookup.TryCompose(letter.Scalar, mark.Scalar, out var scalar))
        {
            return false;
        }

        composite = letter with { Scalar = scalar, Source = letter.Source.Union(mark.Source) };
        return true;
    }

    private int CountMissing(ReadOnlySpan<MappedCharacter> characters)
    {
        var missing = 0;
        foreach (var character in characters)
        {
            missing += HasGlyph(font, character.Scalar) ? 0 : 1;
        }

        return missing;
    }

    // A character that draws nothing needs no glyph.
    private static bool HasGlyph(ShapingFont font, uint scalar)
    {
        return font.GetGlyphId(scalar) != 0 || UnicodeLookup.IsDefaultIgnorable(scalar);
    }
}
