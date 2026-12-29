// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Globalization;
using System.Text;
using Meziantou.Framework;

namespace Axiotypic.MachineLearning;

/// <summary>Splits a text into words. A word is a run of letters and digits, with the marks that follow them.</summary>
/// <remarks>
/// The rules for characters come from a package with its own Unicode data. .NET takes its rules for case and for equal
/// characters from the operating system, so they can differ between machines. In invariant mode, it does not combine a
/// letter and an accent at all.
/// </remarks>
internal ref struct WordReader(ReadOnlySpan<char> text)
{
    private ReadOnlySpan<char> _rest = text;

    /// <summary>The version of the Unicode data that gives the rules, always with three numbers.</summary>
    public static Version UnicodeVersion { get; } = new(UnicodeProperties.UnicodeVersion.Major,
        UnicodeProperties.UnicodeVersion.Minor, Math.Max(UnicodeProperties.UnicodeVersion.Build, 0));

    private enum Kind
    {
        Separator,
        LetterOrDigit,
        Mark,
    }

    /// <summary>Gets the next word as it stands in the text. <see cref="Fold"/> gives the form to count.</summary>
    public bool TryRead(out ReadOnlySpan<char> word)
    {
        // A mark belongs to a word only after a letter or a digit.
        var start = 0;
        while (start < _rest.Length && KindAt(start, out var skipped) != Kind.LetterOrDigit)
        {
            start += skipped;
        }

        var end = start;
        while (end < _rest.Length && KindAt(end, out var length) != Kind.Separator)
        {
            end += length;
        }

        word = _rest[start..end];
        _rest = _rest[end..];
        return !word.IsEmpty;
    }

    /// <summary>Puts a word in lower case, with each accent combined with its letter where one character exists for
    /// both.</summary>
    /// <remarks>
    /// Texts that Unicode calls canonically equivalent give the same result. Folding it again changes nothing.
    /// </remarks>
    public static string Fold(ReadOnlySpan<char> word)
    {
        if (Ascii.IsValid(word))
        {
            return string.Create(word.Length, word, static (lower, source) => Ascii.ToLower(source, lower, out _));
        }

        // This gives equivalent texts one form at once. Lower case can then need another combination: there is one
        // character for ẖ, but none for its capital.
        var combined = UnicodeNormalization.Normalize(word.ToString(), NormalizationForm.FormC);
        return UnicodeNormalization.Normalize(UnicodeCaseMapping.ToLower(combined, null), NormalizationForm.FormC);
    }

    /// <summary>Gets whether a text is exactly one word, in the form that <see cref="Fold"/> gives.</summary>
    public static bool IsFoldedWord(string text) =>
        new WordReader(text).TryRead(out var word) && word.Length == text.Length && word.SequenceEqual(Fold(word));

    private readonly Kind KindAt(int position, out int length)
    {
        length = 1;
        var first = _rest[position];
        if (char.IsAscii(first))
        {
            return char.IsAsciiLetterOrDigit(first) ? Kind.LetterOrDigit : Kind.Separator;
        }

        // Half of a surrogate pair is not a character.
        if (Rune.DecodeFromUtf16(_rest[position..], out var character, out length) != OperationStatus.Done)
        {
            return Kind.Separator;
        }

        return UnicodeProperties.GetGeneralCategory(character.Value) switch
        {
            UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or
                UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or
                UnicodeCategory.DecimalDigitNumber => Kind.LetterOrDigit,
            UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or
                UnicodeCategory.EnclosingMark => Kind.Mark,
            _ => Kind.Separator,
        };
    }
}
