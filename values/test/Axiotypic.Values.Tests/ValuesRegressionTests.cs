// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.TestValues;
using Axiotypic.Values.Text;
using Axiotypic.Values.Units;

namespace Axiotypic.Values;

public class ValuesRegressionTests
{
    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("./secret")]
    [InlineData("public/.")]
    [InlineData("public/./secret")]
    [InlineData("../secret")]
    [InlineData("public/..")]
    [InlineData("public/../secret")]
    public void UriAsciiPath_RejectsDotTraversalSegments(string candidate)
    {
        Assert.False(UriAsciiPath.IsValidValue(candidate));
        Assert.False(UriAsciiPath.IsValidValue(candidate.AsSpan()));
        Assert.False(UriAsciiPath.TryParse(candidate, null, out _));
        Assert.False(UriAsciiPath.TryParse(System.Text.Encoding.UTF8.GetBytes(candidate), null, out _));
    }

    [Theory]
    [InlineData("docs/guide.v1.pdf")]
    [InlineData(".well-known/security.txt")]
    [InlineData("archive/release..candidate")]
    public void UriAsciiPath_AllowsLegitimateDotsInsideSegments(string candidate)
    {
        Assert.True(UriAsciiPath.IsValidValue(candidate));
        var parsed = UriAsciiPath.Parse(candidate, CultureInfo.InvariantCulture);
        Assert.Equal(candidate, parsed.ToString());
    }

    [Fact]
    public void Uri_paths_skip_empty_parts_and_enforce_the_combined_length_including_separators()
    {
        var tail = new UriAsciiPath(new string('x', UriAsciiPath.MaxLength - 2));
        var fullPath = new UriAsciiPath("a").Append(default, tail, default);
        Assert.Equal(UriAsciiPath.MaxLength, fullPath.Length);
        Assert.Equal("/a/" + tail + "/", fullPath.ToAbsolutePath());
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => tail.Append(new UriAsciiPath("ab")));

        var slugTail = new UriSlug(new string('y', UriSlug.MaxLength - 2));
        var fullSlug = UriSlug.Empty.Append(new UriSlug("a"), default, slugTail);
        Assert.Equal(UriSlug.MaxLength, fullSlug.Length);
        Assert.Equal("/a/" + slugTail + "/", fullSlug.ToAbsolutePath());
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => slugTail.Append(default, new UriSlug("ab")));
    }

    [Fact]
    public void UriAsciiPath_Subpath_RejectsExposedDotSegment()
    {
        var path = UriAsciiPath.Parse("a/b..", CultureInfo.InvariantCulture);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => path.Subpath(3));
    }

    [Fact]
    public void UriAsciiPath_And_UriSlug_ConstructorDefensivelyCopiesBackingMemory()
    {
        AsciiChar[] pathChars = [(AsciiChar)'d', (AsciiChar)'o', (AsciiChar)'c', (AsciiChar)'s'];
        var path = new UriAsciiPath(pathChars.AsMemory());
        var slug = new UriSlug(pathChars.AsMemory());

        pathChars[0] = (AsciiChar)'x';

        Assert.Equal("docs", path.ToString());
        Assert.Equal("docs", slug.ToString());
    }

    [Fact]
    public void UriAsciiPath_And_UriSlug_OversizedSpanValidation_ReturnsFalse()
    {
        var oversized = new string('a', UriAsciiPath.MaxLength + 100);
        Assert.False(UriAsciiPath.IsValidValue(oversized.AsSpan()));
        Assert.False(UriSlug.IsValidValue(oversized.AsSpan()));
        Assert.False(Identifier.TryParse(oversized.AsSpan(), CultureInfo.InvariantCulture, out _));
    }

    [Fact]
    public void LikePattern_ConstructorNullThrowsArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>(() => new LikePattern(null!));
    }

    [Fact]
    public void LikePattern_IsMatch_AppliesStringComparisonToLiteralCharacters()
    {
        var pattern = new LikePattern("file_*.txt");
        Assert.True(pattern.IsMatch("FILE_README.TXT", StringComparison.OrdinalIgnoreCase));
        Assert.False(pattern.IsMatch("FILE_README.TXT", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("[a-z0-9]", "b", true)]
    [InlineData("[a-z0-9]", "5", true)]
    [InlineData("[a-z0-9]", "-", false)]
    [InlineData("[a-z0-9]", "_", false)]
    [InlineData("[^a-z0-9]", "_", true)]
    [InlineData("[^a-z0-9]", "b", false)]
    [InlineData("[^a-z0-9]", "5", false)]
    [InlineData("[-a-c]", "-", true)]
    [InlineData("[-a-c]", "b", true)]
    [InlineData("[a-c-]", "-", true)]
    [InlineData("[a-c-]", "b", true)]
    public void LikePattern_MultiRangeCharacterSets_MatchSqlLikeSemantics(string rawPattern, string candidate, bool expected)
    {
        Assert.True(LikePattern.IsValid(rawPattern));
        var pattern = new LikePattern(rawPattern);
        Assert.Equal(expected, pattern.IsMatch(candidate, StringComparison.Ordinal));
    }

    [Fact]
    public void YearDate_Empty_IsDistinctFromYearOne_AndRoundTripsJson()
    {
        var yearOne = new YearDate(1);
        Assert.NotEqual(YearDate.Empty, yearOne);
        Assert.True(YearDate.Empty.IsEmpty);
        Assert.False(YearDate.Empty.HasYearOnly);
        Assert.False(YearDate.Empty.HasDayAndMonth);
        Assert.Equal(string.Empty, YearDate.Empty.ToString());
        Assert.Equal("0001", yearOne.ToString());
        Assert.True(YearDate.Empty < yearOne);

        var emptyJson = JsonSerializer.Serialize(YearDate.Empty);
        Assert.Equal("\"\"", emptyJson);
        Assert.Equal(YearDate.Empty, JsonSerializer.Deserialize<YearDate>(emptyJson));

        var yearOneJson = JsonSerializer.Serialize(yearOne);
        Assert.Equal("\"0001\"", yearOneJson);
        Assert.Equal(yearOne, JsonSerializer.Deserialize<YearDate>(yearOneJson));
    }

    [Fact]
    public void Mass_SmallScientificNotation_RoundTripsJson()
    {
        var small = Mass.FromGrams(1e-5);
        var json = JsonSerializer.Serialize(small);
        var roundTripped = JsonSerializer.Deserialize<Mass>(json);
        Assert.Equal(small, roundTripped);
    }

    [Fact]
    public void EmailAddress_And_Paths_NullStringEqualsReturnsFalse()
    {
        Assert.False(EmailAddress.Empty.Equals((string?)null));
#pragma warning disable CA1307 // Testing the 1-arg overload explicitly
        _ = Assert.Throws<ArgumentNullException>(() => EmailAddress.Empty.Contains((string)null!));
#pragma warning restore CA1307
        Assert.False(UriAsciiPath.Empty.Equals((string?)null));
        Assert.False(UriSlug.Empty.Equals((string?)null));
#pragma warning disable CS0618
        Assert.False(UriPath.Empty.Equals((string?)null));
#pragma warning restore CS0618
    }

    [Theory]
    [InlineData(null, "Ab")]
    [InlineData("", "Ab")]
    [InlineData("L", "ab")]
    [InlineData("u", "AB")]
    public void ToString_OnAsciiValues_UsesTheFormat(string? format, string expected)
    {
        Assert.Equal(expected, AlphaCode.ParseInvariant("Ab").ToString(format, null));
        Assert.Equal(expected, AlphaNumericCode.ParseInvariant("Ab").ToString(format, null));
        Assert.Equal(expected, Tag.ParseInvariant("Ab").ToString(format, null));
        Assert.Equal(expected, UriAsciiPath.ParseInvariant("Ab").ToString(format, null));
        Assert.Equal(format == "u" ? "AB" : "ab", UriSlug.ParseInvariant("ab").ToString(format, null));
    }

    [Fact]
    public void ToString_OnAsciiValues_RejectsAnUnknownFormat()
    {
        _ = Assert.Throws<FormatException>(() => AlphaCode.ParseInvariant("Ab").ToString("X", null));
        _ = Assert.Throws<FormatException>(() => AlphaNumericCode.ParseInvariant("Ab").ToString("X", null));
        _ = Assert.Throws<FormatException>(() => Tag.ParseInvariant("Ab").ToString("X", null));
        _ = Assert.Throws<FormatException>(() => UriAsciiPath.Empty.ToString("X", null));
        _ = Assert.Throws<FormatException>(() => UriSlug.Empty.ToString("X", null));
    }

    [Fact]
    public void AgreementLevel_ValidValues_InitializesWithoutThrowing()
    {
        Assert.Equal(5, AgreementLevel.ValidValues.Count());
        Assert.True(AgreementLevel.IsValidValue(-2));
    }
}
