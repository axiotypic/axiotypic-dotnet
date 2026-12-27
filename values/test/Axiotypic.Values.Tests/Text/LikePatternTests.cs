// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values.Text;

public class LikePatternTests
{
    [Fact]
    public void InvalidPattern_IsOmittedFromValidationErrors()
    {
        const string Input = "bad\r\npattern\\";
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => LikePattern.EnsureIsValid(Input));
        Assert.DoesNotContain(Input, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("a", "a")]
    [InlineData("a*", "a")]
    [InlineData("a*", "abcde")]
    [InlineData("abcd*", "abcde")]
    [InlineData("abcde*", "abcde")]
    [InlineData("a[abc]", "aa")]
    [InlineData("a[abc]", "ab")]
    [InlineData("a[abc]", "ac")]
    [InlineData("a[abc][abc]", "aca")]
    [InlineData("a[[]", "a[")]
    [InlineData("[[]a*", "[abcde")]
    [InlineData(@"a\[abc\]", "a[abc]")]
    [InlineData(@"a\[\[\]\]", "a[[]]")]
    [InlineData("a[[]]", "a[]")] // The set matches '[' and the last ']' is literal.
    [InlineData(@"\\a", @"\a")]
    [InlineData(@"\*", "*")]
    [InlineData(@"\?", "?")]
    [InlineData(@"\[]", "[]")]
    [InlineData(@"\[\]", "[]")]
    [InlineData("a*?b", "abb")]
    [InlineData("*Editors", "Editors Editors")]
    [InlineData("[az]", "z")]
    [InlineData("[a-z]", "b")]
    [InlineData("[^a-c]", "d")]
    [InlineData("[a-c]", "b")]
    [InlineData("[0-9]", "1")]
    public void IsMatch_returns_true_for_matches(string pattern, string value)
    {
        Assert.True(new LikePattern(pattern).IsMatch(value, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("", " ")]
    [InlineData("a", "")]
    [InlineData("a*", "b")]
    [InlineData("a*", "ba")]
    [InlineData("abcd*", "abcf")]
    [InlineData("abcde*", "abcd")]
    [InlineData("a[abc]", "ad")]
    [InlineData("a[abc]", "adb")]
    [InlineData("a[abc]", "ca")]
    [InlineData("a[abc][abc]", "acd")]
    [InlineData("a[[]", "abc[")]
    [InlineData("[[]a*", "a[abcde")]
    [InlineData(@"a\[abc\]", "aa")]
    [InlineData("a*?b", "ab")] // '?' needs a character between 'a' and 'b'.
    [InlineData("a*?", "a")]
    [InlineData("a?", "a")]
    [InlineData("[a-z]", "A")]
    [InlineData("[0-9]", "a")]
    [InlineData("[^-a]", "-")]
    [InlineData("[^-a]", "a")]
    public void IsNotMatch_returns_false_for_nonmatches(string pattern, string value)
    {
        Assert.False(new LikePattern(pattern).IsMatch(value, StringComparison.Ordinal));
    }

    [Fact]
    public void IsMatch_NegatedSetStartingWithHyphen_ShouldTreatAsSetNotRange()
    {
        Assert.True(LikePattern.IsValid("[^-a]"));
        var pattern = new LikePattern("[^-a]");
        Assert.True(pattern.IsMatch("b", StringComparison.Ordinal));
        Assert.True(pattern.IsMatch("_", StringComparison.Ordinal));
        Assert.False(pattern.IsMatch("-", StringComparison.Ordinal));
        Assert.False(pattern.IsMatch("a", StringComparison.Ordinal));
    }

    [Fact]
    public void IsMatch_WithIgnoreCaseComparison_ShouldApplyComparisonToSets()
    {
        Assert.True(new LikePattern("file[abc].txt").IsMatch("fileB.txt", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void IsMatch_WithIgnoreCaseComparison_ShouldApplyComparisonToRanges()
    {
        Assert.True(new LikePattern("[a-z]").IsMatch("M", StringComparison.OrdinalIgnoreCase));
        Assert.False(new LikePattern("[^a-z]").IsMatch("M", StringComparison.OrdinalIgnoreCase));
        Assert.True(new LikePattern("[^a-c]").IsMatch("Z", StringComparison.OrdinalIgnoreCase));
    }

    // The Kelvin sign becomes "k" in invariant lower case, but does not equal "k" in an ordinal comparison.
    [Theory]
    [InlineData("[k]")]
    [InlineData("[a-z]")]
    [InlineData("[A-Z]")]
    public void IsMatch_WithIgnoreCaseComparison_ShouldNotMatchNonAsciiToAscii(string pattern)
    {
        Assert.False(new LikePattern(pattern).IsMatch("\u212A", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("[z-a]")]
    [InlineData("[^z-a]")]
    [InlineData("[a-é]")]
    [InlineData("[^a-é]")]
    [InlineData("[abc")]
    [InlineData("a[")]
    [InlineData("[]")]
    [InlineData("[^]")]
    [InlineData(@"abc\")]
    public void InvalidSyntax_IsRejectedByIsValidConstructorAndParse(string pattern)
    {
        Assert.False(LikePattern.IsValid(pattern));
        Assert.False(LikePattern.TryParse(pattern, out _));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new LikePattern(pattern));
        _ = Assert.Throws<FormatException>(() => LikePattern.Parse(pattern, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Parsing_AString_KeepsIt()
    {
        var text = new string('a', LikePattern.MaxLength);

        Assert.True(LikePattern.TryParse(text, out var pattern));
        Assert.Same(text, pattern.ToString());
        Assert.Same(text, LikePattern.Parse(text, null).ToString());
        Assert.Same(text, new LikePattern(text).ToString());
        Assert.Equal(pattern, LikePattern.Parse(text.AsSpan(), null));
        Assert.Equal(pattern, new LikePattern(text.AsSpan()));

        var before = AllocationCounter.Start();
        _ = LikePattern.TryParse(text, null, out pattern);
        _ = LikePattern.Parse(text, null);

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Parsing_AStringAboveTheMaximumLength_Fails()
    {
        var text = new string('a', LikePattern.MaxLength + 1);

        Assert.False(LikePattern.TryParse(text, out var pattern));
        Assert.Equal(LikePattern.Empty, pattern);
        _ = Assert.Throws<FormatException>(() => LikePattern.Parse(text, null));
    }

    [Fact]
    public void ParsingAndConstructing_RefuseANullString()
    {
        Assert.False(LikePattern.TryParse(null, out var pattern));
        Assert.Equal(LikePattern.Empty, pattern);
        _ = Assert.Throws<ArgumentNullException>("s", () => LikePattern.Parse(null!, null));
        _ = Assert.Throws<ArgumentNullException>("pattern", () => new LikePattern(null!));
    }

    [Fact]
    public void Parsing_AnEmptyString_GivesTheEmptyPattern()
    {
        Assert.True(LikePattern.TryParse("", out var pattern));
        Assert.Equal(LikePattern.Empty, pattern);
        Assert.Equal(LikePattern.Empty, LikePattern.Parse("", null));
        Assert.Equal(LikePattern.Empty, LikePattern.Parse([], null));
        Assert.Equal("", pattern.ToString());
    }

    [Fact]
    public void Empty_And_ConstructedEmpty_HaveSameEqualityAndHashCode()
    {
        var empty = LikePattern.Empty;
        var defaultPattern = default(LikePattern);
        var constructedEmpty = new LikePattern("");

        Assert.Equal(empty, defaultPattern);
        Assert.Equal(empty, constructedEmpty);
        Assert.Equal(empty.GetHashCode(), defaultPattern.GetHashCode());
        Assert.Equal(empty.GetHashCode(), constructedEmpty.GetHashCode());
    }

    [Theory]
    [InlineData(StringComparison.Ordinal)]
    [InlineData(StringComparison.InvariantCulture)]
    [InlineData(StringComparison.InvariantCultureIgnoreCase)]
    public void Empty_uses_the_requested_string_comparison(StringComparison comparison)
    {
        Assert.True(LikePattern.Empty.Equals("", comparison));
        Assert.False(LikePattern.Empty.Equals(null, comparison));
        var equal = StringComparer.FromComparison(comparison).Compare("", "\0") == 0;
        Assert.Equal(equal, LikePattern.Empty.Equals("\0", comparison));
    }

    [Fact]
    public void Empty_rejects_an_unknown_string_comparison()
    {
        _ = Assert.Throws<ArgumentException>(() => LikePattern.Empty.Equals("", (StringComparison)(-1)));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("*", "%")]
    [InlineData("?", "_")]
    [InlineData("a", "a")]
    [InlineData("a*", "a%")]
    [InlineData("a?", "a_")]
    [InlineData("abcd*", "abcd%")]
    [InlineData("a[abc]", "a[abc]")]
    [InlineData("a[[][abc]", "a[[][abc]")]
    [InlineData(@"a\[abc\]", "a[[]abc]")]
    [InlineData(@"\*", "*")]
    [InlineData(@"\?", "?")]
    [InlineData(@"\\*", @"\%")]
    [InlineData(@"\\?", @"\_")]
    [InlineData("[a-z]", "[a-z]")]
    [InlineData("[^a-z]", "[^a-z]")]
    [InlineData("100%_complete", "100[%][_]complete")]
    [InlineData(@"\%", "[%]")]
    [InlineData(@"\_", "[_]")]
    [InlineData("[*?%_]", "[*?%_]")]
    [InlineData("file[*?]%_.txt", "file[*?][%][_].txt")]
    public void ToSqlLikePattern_returns_expected_pattern(string pattern, string sqlLikePattern)
    {
        // Arrange
        var likePattern = new LikePattern(pattern);

        // Act
        var result = likePattern.ToSqlLikePattern();

        // Assert
        Assert.Equal(sqlLikePattern, result);
    }

    [Fact]
    public void TryFormat_WithExactBuffer_ShouldWritePattern()
    {
        var pattern = new LikePattern("abc*");
        Span<char> buffer = stackalloc char[4];

        var success = pattern.TryFormat(buffer, out var charsWritten, default, default);

        Assert.True(success);
        Assert.Equal(4, charsWritten);
        Assert.Equal("abc*", buffer.ToString());
    }

    [Fact]
    public void TryFormat_WithShortBuffer_ShouldReturnFalse()
    {
        var pattern = new LikePattern("abc*");
        Span<char> buffer = stackalloc char[3];

        var success = pattern.TryFormat(buffer, out var charsWritten, default, default);

        Assert.False(success);
        Assert.Equal(0, charsWritten);
    }

    [Fact]
    public void Serializes_to_string_value()
    {
        var pattern = new LikePattern("[Pp]attern[s] %");
        var serialized = JsonSerializer.Serialize(pattern);
        Assert.Equal("\"[Pp]attern[s] %\"", serialized);
    }

    [Fact]
    public void Serialized_and_deserialized_values_are_equal()
    {
        var pattern = new LikePattern("[Pp]attern[s] %");
        var serialized = JsonSerializer.Serialize(pattern);
        var deserialized = JsonSerializer.Deserialize<LikePattern>(serialized);
        Assert.Equal(pattern, deserialized);
    }

    [Theory]
    [InlineData("[a-~]", "[", false)]
    [InlineData("[a-~]", "^", false)]
    [InlineData("[a-~]", "A", true)]
    [InlineData("[a-~]", "a", true)]
    [InlineData("[^a-~]", "[", true)]
    [InlineData("[^a-~]", "^", true)]
    [InlineData("[^a-~]", "A", false)]
    [InlineData("[^a-~]", "a", false)]
    public void IsMatch_IgnoreCaseRangeSpanningLettersAndPunctuation_PreservesBounds(
        string rawPattern,
        string candidate,
        bool expected)
    {
        var pattern = new LikePattern(rawPattern);
        Assert.Equal(expected, pattern.IsMatch(candidate, StringComparison.OrdinalIgnoreCase));
    }

    // Each segment between two `*`s matches at its first possible position, even where its literals occur earlier
    // without the rest of the segment, and the last segment must still fit after it.
    [Theory]
    [InlineData("*a?c*", "abdabc", true)]
    [InlineData("*a?c*", "abdabd", false)]
    [InlineData("*?bc*", "xbxbc!", true)]
    [InlineData("*b[cd]e*", "bcxbdbde", true)]
    [InlineData("*b[cd]e*", "bcxbdbdf", false)]
    [InlineData(@"*\*[ab]*", "x*by", true)]
    [InlineData(@"*\*[ab]*", "x*cy", false)]
    [InlineData("*ab*b", "ab", false)]
    [InlineData("*ab*b", "abb", true)]
    [InlineData("a*b*c", "abc", true)]
    [InlineData("a*b*c", "acb", false)]
    [InlineData("ab*ba", "aba", false)]
    [InlineData("ab*ba", "abba", true)]
    [InlineData("*Editors", "Editors Editors", true)]
    [InlineData("**a**", "a", true)]
    [InlineData("*?*?*", "a", false)]
    [InlineData("*?*?*", "ab", true)]
    public void IsMatch_MatchesEachSegmentBetweenStarsAtItsFirstPosition(string pattern, string value, bool expected)
    {
        var likePattern = new LikePattern(pattern);

        Assert.Equal(expected, likePattern.IsMatch(value, StringComparison.Ordinal));
        Assert.Equal(expected, likePattern.IsMatch(value, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(expected, likePattern.IsMatch(value, StringComparison.InvariantCulture));
    }

    // Patterns that made a backtracking matcher try every split of a long run of one character.
    [Theory]
    [InlineData("*a*a*a*a*b", "", false)]
    [InlineData("*a*a*a*a*b", "b", true)]
    [InlineData("*a*a*a*a*a", "", true)]
    [InlineData("*a*a*a*a*", "c", true)]
    [InlineData("*aaaaaaaaaaaaaaaaaaaaaaaaaaaaab", "", false)]
    [InlineData("*aaaaaaaaaaaaaaaaaaaaaaaaaaaaab", "b", true)]
    [InlineData("*aaaaaaaaaaaaaaaaaaaaaaaaaaaaab*", "", false)]
    [InlineData("*aaaaaaaaaaaaaaaaaaaaaaaaaaaaab*", "ba", true)]
    [InlineData("*a?a?a?a?b*", "", false)]
    [InlineData("*a?a?a?a?b*", "b", true)]
    [InlineData("*[ab][ab][ab]c*", "", false)]
    [InlineData("*[ab][ab][ab]c*", "c", true)]
    [InlineData("a*a*a*a*a", "", true)]
    [InlineData("?*?*?*?*?", "", true)]
    public void IsMatch_WithManyStarsOrALongSegmentAgainstARunOfOneCharacter_IsCorrect(
        string pattern,
        string suffix,
        bool expected)
    {
        var likePattern = new LikePattern(pattern);
        var value = new string('a', 100_000) + suffix;

        Assert.Equal(expected, likePattern.IsMatch(value, StringComparison.Ordinal));
        Assert.Equal(expected, likePattern.IsMatch(value, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(expected, likePattern.IsMatch(value.ToUpperInvariant(), StringComparison.OrdinalIgnoreCase));
    }

    // The position of the match moves over the number of positions from which a search replaces a comparison at each.
    [Theory]
    [InlineData("*smith*", "SMith", "SMitt")]
    [InlineData("*s?ith*", "SMith", "SMitt")]
    [InlineData("*?mi[a-t]h*", "SMith", "SMizh")]
    [InlineData("*[k-m]\u00e9*", "L\u00c9", "L\u00c8")]
    public void IsMatch_IgnoringCase_FindsASegmentAtEveryPosition(string pattern, string match, string near)
    {
        var likePattern = new LikePattern(pattern);

        for (var before = 0; before < 24; before++)
        {
            // Each value starts with the first character of the match, so a wrong candidate comes first.
            var padding = match[..1].PadRight(before + 1, '.');

            Assert.True(likePattern.IsMatch(padding + match, StringComparison.OrdinalIgnoreCase));
            Assert.True(likePattern.IsMatch(padding + match + "..", StringComparison.OrdinalIgnoreCase));
            Assert.False(likePattern.IsMatch(padding + near + "..", StringComparison.OrdinalIgnoreCase));
            Assert.False(likePattern.IsMatch(padding + match[..^1], StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void IsMatch_IgnoringCase_FindsTheFirstMatchAfterRepeatedFalseStarts()
    {
        var pattern = new LikePattern("*e?x*y*");
        var prefix = new string('E', 1000);

        Assert.True(pattern.IsMatch(prefix + "XY", StringComparison.OrdinalIgnoreCase));
        Assert.False(pattern.IsMatch(prefix + "YX", StringComparison.OrdinalIgnoreCase));
    }

    // Upper or lower case takes the Kelvin sign, the long s and the dotless i to ASCII in Unicode, but an ordinal
    // comparison does not. The Deseret letters U+10400 and U+10428 differ only by case as whole surrogate pairs.
    [Theory]
    [InlineData("k", "\u212a")]
    [InlineData("\u212a", "k")]
    [InlineData("s", "\u017f")]
    [InlineData("\u017f", "S")]
    [InlineData("i", "\u0131")]
    [InlineData("\u0131", "I")]
    [InlineData("i", "\u0130")]
    [InlineData("\ud801\udc00", "\ud801\udc28")]
    [InlineData("a\ud801\udc28", "A\ud801\udc00")]
    public void IsMatch_IgnoringCase_DoesNotMatchTextThatOnlyUnicodeFolds(string literal, string text)
    {
        var likePattern = new LikePattern($"*{literal}*");

        Assert.False(likePattern.IsMatch(text, StringComparison.OrdinalIgnoreCase));
        Assert.False(likePattern.IsMatch("..........." + text, StringComparison.OrdinalIgnoreCase));
        Assert.True(likePattern.IsMatch("..........." + literal, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(StringComparison.Ordinal)]
    [InlineData(StringComparison.OrdinalIgnoreCase)]
    public void IsMatch_WithRandomPatterns_AgreesWithAMatcherThatTriesEverySplit(StringComparison comparison)
    {
        // Letters with case variants inside and outside ASCII, and the halves of surrogate pairs that differ by case. Few
        // letters for each pattern give many values that match or almost match.
        string[] alphabets = ["kK\u212a.", "sS\u017fx", "iI\u0131\u0130", "aA\u00e9\u00c9", "a\ud801\udc00\udc28"];
        const int Seed = 20;
        var matches = 0;

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.
        var random = new Random(Seed);

        for (var i = 0; i < 20_000; i++)
        {
            var letters = alphabets[random.Next(alphabets.Length)];
            var tokens = new string[random.Next(1, 9)];
            var value = "";

            // Take the value from the pattern.
            for (var t = 0; t < tokens.Length; t++)
            {
                var letter = letters[random.Next(letters.Length)];
                tokens[t] = random.Next(8) switch
                {
                    0 or 1 => "*",
                    2 => "?",
                    3 => $"[{letter}{letters[random.Next(letters.Length)]}]",
                    4 => $"\\{letter}",
                    _ => letter.ToString(),
                };
                value += tokens[t] == "*"
                    ? new string(random.GetItems<char>(letters, random.Next(16)))
                    : random.Next(3) == 0 ? char.ToUpperInvariant(letter) : letter;
            }

            if (random.Next(3) == 0)
            {
                value = value[..random.Next(value.Length + 1)];
            }

            var expected = MatchesBySplits(tokens, value, comparison);
            matches += expected ? 1 : 0;

            Assert.True(
                expected == new LikePattern(string.Concat(tokens)).IsMatch(value, comparison),
                $"Seed {Seed}, pattern {i}: expected {expected} for \"{string.Concat(tokens)}\" and \"{value}\".");
        }

#pragma warning restore CA5394

        Assert.InRange(matches, 4_000, 16_000);
    }

    private static bool MatchesBySplits(ReadOnlySpan<string> tokens, string value, StringComparison comparison)
    {
        if (tokens.IsEmpty)
        {
            return value.Length == 0;
        }

        if (tokens[0] == "*")
        {
            for (var skipped = 0; skipped <= value.Length; skipped++)
            {
                if (MatchesBySplits(tokens[1..], value[skipped..], comparison))
                {
                    return true;
                }
            }

            return false;
        }

        if (value.Length == 0)
        {
            return false;
        }

        var matches = tokens[0] switch
        {
            "?" => true,
            ['[', var first, var second, ']'] => AreEqual(first) || AreEqual(second),
            [.., var letter] => AreEqual(letter),
            _ => false,
        };

        return matches && MatchesBySplits(tokens[1..], value[1..], comparison);

        bool AreEqual(char letter) => string.Equals(letter.ToString(), value[..1], comparison);
    }
}
