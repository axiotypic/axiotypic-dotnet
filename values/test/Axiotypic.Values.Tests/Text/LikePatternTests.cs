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
    [InlineData("a[[]]", "a[]")] // The outer brackets mean the inner are treated as literals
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
    [InlineData("a*?b", "ab")] // `?` requires exactly 1 character, this pattern requires 2 'b's
    [InlineData("a*?", "a")] // `?` requires exactly 1 character, this pattern requires 1 more character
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
}
