// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Globalization;

/// <summary>
/// Checks language tags against <see href="https://www.rfc-editor.org/rfc/rfc5646.html#section-2.1">RFC 5646</see>.
/// </summary>
/// <remarks>
/// Not a regular expression: building one takes tens of milliseconds, and repeated subtags would need a second pass.
/// </remarks>
internal static class LanguageTagGrammar
{
    private const int MaxSubtagLength = 8;

    // The grandfathered tags that the grammar does not cover. It accepts the regular ones, such as zh-min-nan.
    private static readonly string[] s_irregularTags =
    [
        "en-GB-oed", "i-ami", "i-bnn", "i-default", "i-enochian", "i-hak", "i-klingon", "i-lux", "i-mingo",
        "i-navajo", "i-pwn", "i-tao", "i-tay", "i-tsu", "sgn-BE-FR", "sgn-BE-NL", "sgn-CH-DE",
    ];

    /// <summary>
    /// Returns a value indicating whether <paramref name="tag"/> is well-formed and repeats no variant or singleton.
    /// </summary>
    public static bool IsValid(ReadOnlySpan<byte> tag)
    {
        return HasValidSubtags(tag) && (FollowsGrammar(tag) || IsIrregular(tag));
    }

    // Every subtag has one to eight letters or digits.
    private static bool HasValidSubtags(ReadOnlySpan<byte> tag)
    {
        var length = 0;
        foreach (var character in tag)
        {
            if (character == '-')
            {
                if (length == 0)
                {
                    return false;
                }

                length = 0;
            }
            else if (!char.IsAsciiLetterOrDigit((char)character) || ++length > MaxSubtagLength)
            {
                return false;
            }
        }

        return length > 0;
    }

    private static bool FollowsGrammar(ReadOnlySpan<byte> tag)
    {
        var reader = new SubtagReader(tag);

        if (!IsPrivateUseSingleton(reader.Current))
        {
            if (reader.Current.Length < 2 || !IsLetters(reader.Current))
            {
                return false;
            }

            // Only a language of two or three letters can have extended language subtags.
            var extensions = reader.Current.Length <= 3 ? 3 : 0;
            reader.Read();
            while (extensions-- > 0 && reader.Current.Length == 3 && IsLetters(reader.Current))
            {
                reader.Read();
            }

            if (IsScript(reader.Current))
            {
                reader.Read();
            }

            if (IsRegion(reader.Current))
            {
                reader.Read();
            }

            // Section 2.2.9 rules out repeated variants and singletons. Variants come first and only singletons have one
            // character, so a search from here finds nothing but a repeat.
            var start = reader.Start;
            while (IsVariant(reader.Current))
            {
                if (Contains(tag[start..reader.Start], reader.Current))
                {
                    return false;
                }

                reader.Read();
            }

            while (reader.Current.Length == 1 && !IsPrivateUseSingleton(reader.Current))
            {
                if (Contains(tag[start..reader.Start], reader.Current))
                {
                    return false;
                }

                reader.Read();
                if (reader.Current.Length < 2)
                {
                    return false;
                }

                while (reader.Current.Length >= 2)
                {
                    reader.Read();
                }
            }

            if (reader.Current.IsEmpty)
            {
                return true;
            }
        }

        // Anything can follow x, but something must.
        var isPrivateUse = IsPrivateUseSingleton(reader.Current);
        reader.Read();
        return isPrivateUse && !reader.Current.IsEmpty;
    }

    private static bool IsPrivateUseSingleton(ReadOnlySpan<byte> subtag)
    {
        return subtag is [(byte)'x' or (byte)'X'];
    }

    private static bool IsScript(ReadOnlySpan<byte> subtag)
    {
        return subtag.Length == 4 && IsLetters(subtag);
    }

    private static bool IsRegion(ReadOnlySpan<byte> subtag)
    {
        return subtag.Length == 2
            ? IsLetters(subtag)
            : subtag.Length == 3 && !subtag.ContainsAnyExceptInRange((byte)'0', (byte)'9');
    }

    private static bool IsVariant(ReadOnlySpan<byte> subtag)
    {
        return subtag.Length >= 5 || (subtag.Length == 4 && char.IsAsciiDigit((char)subtag[0]));
    }

    private static bool IsLetters(ReadOnlySpan<byte> subtag)
    {
        foreach (var character in subtag)
        {
            if (!char.IsAsciiLetter((char)character))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Contains(ReadOnlySpan<byte> subtags, ReadOnlySpan<byte> subtag)
    {
        foreach (var range in subtags.Split((byte)'-'))
        {
            if (Ascii.EqualsIgnoreCase(subtags[range], subtag))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsIrregular(ReadOnlySpan<byte> tag)
    {
        foreach (var irregular in s_irregularTags)
        {
            if (Ascii.EqualsIgnoreCase(tag, irregular))
            {
                return true;
            }
        }

        return false;
    }

    // Reads the subtags in turn. Current is empty after the last one.
    private ref struct SubtagReader
    {
        private readonly ReadOnlySpan<byte> _tag;

        public SubtagReader(ReadOnlySpan<byte> tag)
        {
            _tag = tag;
            Current = GetSubtag();
        }

        public int Start { get; private set; }

        public ReadOnlySpan<byte> Current { get; private set; }

        public void Read()
        {
            Start = Math.Min(Start + Current.Length + 1, _tag.Length);
            Current = GetSubtag();
        }

        private readonly ReadOnlySpan<byte> GetSubtag()
        {
            var rest = _tag[Start..];
            var length = rest.IndexOf((byte)'-');
            return length < 0 ? rest : rest[..length];
        }
    }
}
