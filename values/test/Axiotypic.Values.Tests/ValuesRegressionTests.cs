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
        _ = Assert.Throws<ArgumentOutOfRangeException>("path", () => tail.Append(new UriAsciiPath("ab")));
        _ = Assert.Throws<ArgumentOutOfRangeException>("path1", () => tail.Append(new UriAsciiPath("ab"), default));
        _ = Assert.Throws<ArgumentOutOfRangeException>("path3", () => tail.Append(default, default, new UriAsciiPath("ab")));

        var slugTail = new UriSlug(new string('y', UriSlug.MaxLength - 2));
        var fullSlug = UriSlug.Empty.Append(new UriSlug("a"), default, slugTail);
        Assert.Equal(UriSlug.MaxLength, fullSlug.Length);
        Assert.Equal("/a/" + slugTail + "/", fullSlug.ToAbsolutePath());
        _ = Assert.Throws<ArgumentOutOfRangeException>("path2", () => slugTail.Append(default, new UriSlug("ab")));
    }

    [Theory]
    [InlineData(null, typeof(ArgumentNullException), "code")]
    [InlineData("", typeof(ArgumentOutOfRangeException), "code")]
    [InlineData("abcdefghijklmnopqrstuvwxyzabcdefg", typeof(ArgumentOutOfRangeException), "code")]
    [InlineData("a-b", typeof(ArgumentOutOfRangeException), "code")]
    [InlineData("caf\u00e9", typeof(FormatException), null)]
    public void Alphabetic_code_constructors_reject_invalid_text(string? code, Type exceptionType, string? parameterName)
    {
        Exception[] errors =
        [
            Assert.Throws(exceptionType, () => new AlphaCode(code!)),
            Assert.Throws(exceptionType, () => new AlphaNumericCode(code!)),
        ];

        Assert.All(errors, error => Assert.Equal(parameterName, (error as ArgumentException)?.ParamName));
    }

    [Fact]
    public void Text_constructors_name_the_callers_argument()
    {
        var invalid = AsciiString.Parse("a b", CultureInfo.InvariantCulture);
        _ = Assert.Throws<ArgumentOutOfRangeException>("code", () => new AlphaCode(invalid));
        _ = Assert.Throws<ArgumentOutOfRangeException>("code", () => new AlphaNumericCode(invalid));
        _ = Assert.Throws<ArgumentOutOfRangeException>("code", () => new Web.Etag(invalid));
        _ = Assert.Throws<ArgumentOutOfRangeException>("code", () => new Web.Etag("a b"));
        _ = Assert.Throws<ArgumentOutOfRangeException>("label", () => new Label("a "));
        _ = Assert.Throws<ArgumentOutOfRangeException>("label", () => new Label("a ".AsSpan()));
    }

#pragma warning disable CS0618 // UriPath is obsolete, and must work until it is removed.
    [Theory]
    [InlineData("", "", "", "", "")]
    [InlineData("a", "", "", "", "a")]
    [InlineData("", "a", "", "b", "a/b")]
    [InlineData("a", "", "b", "", "a/b")]
    [InlineData("a", "b", "", "c", "a/b/c")]
    [InlineData("a/b", "c", "d/e", "f", "a/b/c/d/e/f")]
    public void UriPath_Append_skips_empty_parts(string path, string path1, string path2, string path3, string expected)
    {
        var start = new UriPath(path);

        Assert.Equal(expected, start.Append(new(path1), new(path2), new(path3)).ToString());
        Assert.Equal(expected, start.Append(new UriPath(path1), new UriPath(path2)).Append(new UriPath(path3)).ToString());
        Assert.Equal(expected, start.Append(new UriPath(path1)).Append(new UriPath(path2), new UriPath(path3)).ToString());
    }

    [Fact]
    public void UriPath_Append_enforces_the_combined_length_including_separators()
    {
        var start = new UriPath(new string('x', UriPath.MaxLength - 7));
        var one = new UriPath("a");
        var two = new UriPath("bb");

        Assert.Equal(UriPath.MaxLength, start.Append(two, one, one).Length);
        Assert.Equal("value", Assert.Throws<ArgumentOutOfRangeException>(() => start.Append(two, two, one)).ParamName);
        Assert.Equal("value", Assert.Throws<ArgumentOutOfRangeException>(() => start.Append(two, start)).ParamName);
    }
#pragma warning restore CS0618

    [Fact]
    public void UriAsciiPath_Subpath_RejectsExposedDotSegment()
    {
        var path = UriAsciiPath.Parse("a/b..", CultureInfo.InvariantCulture);
        _ = Assert.Throws<ArgumentOutOfRangeException>("startIndex", () => path.Subpath(3));
        _ = Assert.Throws<ArgumentOutOfRangeException>("startIndex", () => path.Substring(3));
    }

    [Fact]
    public void FromUriAsciiPath_names_the_path_if_it_is_not_a_slug()
    {
        var path = new UriAsciiPath("A");
        _ = Assert.Throws<ArgumentOutOfRangeException>("uriAsciiPath", () => UriSlug.FromUriAsciiPath(path));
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
    public void Path_constructors_name_the_path_argument_for_invalid_segments_and_lengths()
    {
        foreach (var text in new[] { "a//b", new string('a', UriAsciiPath.MaxLength + 1) })
        {
            var ascii = AsciiString.Parse(text, CultureInfo.InvariantCulture);
            _ = Assert.Throws<ArgumentOutOfRangeException>("path", () => new UriAsciiPath(text));
            _ = Assert.Throws<ArgumentOutOfRangeException>("path", () => new UriAsciiPath(ascii));
            _ = Assert.Throws<ArgumentOutOfRangeException>("path", () => new UriAsciiPath(ascii.AsMemory()));
        }

        foreach (var text in new[] { "a//b", new string('a', UriSlug.MaxLength + 1) })
        {
            var ascii = AsciiString.Parse(text, CultureInfo.InvariantCulture);
            _ = Assert.Throws<ArgumentOutOfRangeException>("path", () => new UriSlug(text));
            _ = Assert.Throws<ArgumentOutOfRangeException>("path", () => new UriSlug(ascii));
            _ = Assert.Throws<ArgumentOutOfRangeException>("path", () => new UriSlug(ascii.AsMemory()));
        }
    }

    [Fact]
    public void Path_constructors_report_non_ascii_text_even_above_the_length_limit()
    {
        var text = new string('a', UriAsciiPath.MaxLength) + "é";
        _ = Assert.Throws<FormatException>(() => new UriAsciiPath(text));
        _ = Assert.Throws<FormatException>(() => new UriSlug(text));
    }

    [Fact]
    public void Path_constructors_reject_oversized_input_before_copying_it()
    {
        const int Length = 1_000_000;
        var text = new string('a', Length);
        var ascii = new AsciiChar[Length];
        var chars = new char[Length];

        var before = AllocationCounter.Start();
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new UriAsciiPath(text));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new UriSlug(text));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new UriAsciiPath(ascii.AsMemory()));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new UriSlug(ascii.AsMemory()));
#pragma warning disable CS0618 // UriPath must enforce the same bound until it is removed.
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new UriPath(chars.AsMemory()));
#pragma warning restore CS0618
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.InRange(allocated, 0, Length - 1);
    }

    [Theory]
    [InlineData("L", "a/b", "a/b")]
    [InlineData("u", "A/B", "A/B")]
    [InlineData("", "A/b", "a/b")]
    public void Paths_honor_the_format_in_utf8(string format, string expectedPath, string expectedSlug)
    {
        Span<byte> buffer = stackalloc byte[3];
        Assert.True(new UriAsciiPath("A/b").TryFormat(buffer, out var written, format, null));
        Assert.Equal(expectedPath, System.Text.Encoding.UTF8.GetString(buffer[..written]));
        Assert.True(new UriSlug("a/b").TryFormat(buffer, out written, format, null));
        Assert.Equal(expectedSlug, System.Text.Encoding.UTF8.GetString(buffer[..written]));
    }

    [Fact]
    public void Paths_reject_unknown_utf8_formats()
    {
        _ = Assert.Throws<FormatException>(() => UriAsciiPath.Empty.TryFormat(Span<byte>.Empty, out _, "X", null));
        _ = Assert.Throws<FormatException>(() => UriSlug.Empty.TryFormat(Span<byte>.Empty, out _, "X", null));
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
