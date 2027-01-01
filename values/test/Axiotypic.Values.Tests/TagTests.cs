// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;

namespace Axiotypic.Values;

public class TagTests
{
    [Fact]
    public void InvalidTag_IsOmittedFromConstructionAndConversionErrors()
    {
        const string Input = "bad\r\ntag";
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => new Tag(Input));
        Assert.Null(error.ActualValue);
        Assert.DoesNotContain(Input, error.Message, StringComparison.Ordinal);

        var factoryError = Assert.Throws<ArgumentOutOfRangeException>(() => Tag.FromValue((AsciiString)Input));
        Assert.Null(factoryError.ActualValue);
        Assert.DoesNotContain(Input, factoryError.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_WithEmptySpan_ShouldThrowFormatException()
    {
        // Act
        static void Act()
        {
            _ = Tag.ParseInvariant([]);
        }

        // Assert
        _ = Assert.Throws<FormatException>(Act);
    }

    [Fact]
    public void Parse_WithEmptyString_ShouldThrowFormatException()
    {
        // Act
        static void Act()
        {
            _ = Tag.ParseInvariant(string.Empty);
        }

        // Assert
        _ = Assert.Throws<FormatException>(Act);
    }

    [Fact]
    public void Parse_WithNullString_ShouldThrowArgumentNull()
    {
        _ = Assert.Throws<ArgumentNullException>(() => Tag.ParseInvariant(null!));
    }

    [Fact]
    public void Parse_WithInvalidTag_ShouldThrowFormatException()
    {
        // Arrange
        const string tag = "a";

        // Act
        static void Parse()
        {
            _ = Tag.ParseInvariant(tag);
        }

        // Assert
        _ = Assert.Throws<FormatException>(Parse);
    }

    [Fact]
    public void TryParse_WithEmptySpan_ShouldReturnFalseAndDefaultResult()
    {
        // Act
        var success = Tag.TryParse(Span<char>.Empty, null, out var result);

        // Assert
        Assert.False(success);
        Assert.Equal(Tag.Empty, result);
    }

    [Fact]
    public void TryParse_WithNullString_ShouldReturnFalseAndDefaultResult()
    {
        // Act
        var success = Tag.TryParse(null, out var result);

        // Assert
        Assert.False(success);
        Assert.Equal(Tag.Empty, result);
    }

    [Fact]
    public void TryParse_WithEmptyString_ShouldReturnFalseAndDefaultResult()
    {
        // Act
        var success = Tag.TryParse(string.Empty, out var result);

        // Assert
        Assert.False(success);
        Assert.Equal(Tag.Empty, result);
    }

    [Fact]
    public void TryFormat_WithBufferTooSmall_ShouldReturnFalse()
    {
        // Arrange
        var code = Tag.ParseInvariant("tag");
        var buffer = Span<char>.Empty;

        // Act
        var success = code.TryFormat(buffer, out var charsWritten);

        // Assert
        Assert.False(success);
        Assert.Equal(0, charsWritten);
    }

    [Fact]
    public void EqualValuesAreEqual()
    {
        var v1 = Tag.ParseInvariant("tag");
        var v2 = Tag.ParseInvariant(v1.ToString());
        Assert.Equal(v1, v2);
    }

    [Fact]
    public void GetHashCodeReturnsEqualValues()
    {
        var v1 = Tag.ParseInvariant("tag");
        var v2 = Tag.ParseInvariant(v1.ToString());
        Assert.Equal(v1.GetHashCode(), v2.GetHashCode());
    }

    [Fact]
    public void EqualValuesAsObjectsAreEqual()
    {
        var v1 = (object)Tag.ParseInvariant("tag");
        var v2 = (object)Tag.ParseInvariant(v1.ToString()!);
        Assert.Equal(v1, v2);
    }

    [Fact]
    public void New_WithNullString_ShouldThrowArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>(() => new Tag((string)null!));
    }

    [Fact]
    public void New_WithInvalidTag_ShouldThrowArgumentException()
    {
        // Arrange
        const string tag = "a";

        // Act
        static void New()
        {
            _ = new Tag(tag);
        }

        // Assert
        _ = Assert.Throws<ArgumentOutOfRangeException>(New);
    }

    [Fact]
    public void New_WithValidTag_ShouldReturnTag()
    {
        // Arrange
        const string tag = "tag";

        // Act
        var result = new Tag(tag);

        // Assert
        Assert.Equal(tag, result.ToString());
    }

    [Theory]
    [MemberData(nameof(ValidTagStrings))]
    public void CreateValidTag(string tagStr)
    {
        var tag = new Tag(tagStr);
        Assert.Equal(tagStr, tag.ToString());
    }

    public static readonly TheoryData<string> ValidTagStrings =
    [
        "tag",
        "TAG",
        "a-a",
        "1-1",
        "1:1",
        "tag(one)1",
        "a-longer-tag/divided-with-slash:and-colon",
        "reading/rr-reading-session-plan",
        "reading/r5-letter-sound-cards",
        "reading/r8-high-frequency-word-cards-first-100",
        "reading/r17-high-frequency-words-record-form-first-100"
    ];

    [Theory]
    [InlineData("-tag")]
    [InlineData("tag-")]
    [InlineData(":tag")]
    [InlineData("tag:")]
    [InlineData("/tag")]
    [InlineData("tag/")]
    [InlineData("(tag")]
    [InlineData("tag)")]
    public void TryParse_WithNonAlphanumericOuterCharacter_ShouldReturnFalse(string value)
    {
        var success = Tag.TryParse(value, CultureInfo.InvariantCulture, out var result);

        Assert.False(success);
        Assert.Equal(Tag.Empty, result);
        Assert.False(Tag.TryParse(Encoding.UTF8.GetBytes(value), null, out result));
        Assert.Equal(Tag.Empty, result);
    }

    [Fact]
    public void Utf8_parsing_checks_the_characters_before_copying_the_bytes()
    {
        var bytes = Encoding.ASCII.GetBytes(new string('a', Tag.MaxLength - 2) + "!a");
        Assert.False(Tag.TryParse(bytes, null, out _));

        var before = AllocationCounter.Start();
        var success = Tag.TryParse(bytes, null, out var result);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.False(success);
        Assert.Equal(Tag.Empty, result);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void Utf8_parsing_rejects_non_ascii_bytes_and_preserves_valid_tags()
    {
        Assert.False(Tag.TryParse("aéb"u8, null, out _));
        Assert.False(Tag.TryParse([(byte)'a', 0xff, (byte)'b'], null, out _));
        Assert.True(Tag.TryParse("a/1:(x)-b"u8, null, out var result));
        Assert.Equal("a/1:(x)-b", result.ToString());
    }

    [Fact]
    public void StartsWith_EndsWith_and_Contains_ShouldSearchAsciiValue()
    {
        var tag = Tag.ParseInvariant("reading/r5-letter-sound-cards");
        var containsBytes = Encoding.ASCII.GetBytes("/r5-");

        Assert.True(tag.StartsWith("reading".AsSpan()));
        Assert.True(tag.EndsWith("cards".AsSpan()));
        Assert.True(tag.Contains(containsBytes));
        Assert.False(tag.StartsWith("writing".AsSpan()));
        Assert.False(tag.EndsWith("card".AsSpan()));
    }

    [Fact]
    public void SerializeDeserializeAsPropertyName()
    {
        var dict = new Dictionary<Tag, int>
        {
            { Tag.ParseInvariant("tag"), 42},
            { Tag.ParseInvariant("tag1"), 421},
            { Tag.ParseInvariant("tag2"), 422},
            { Tag.ParseInvariant("tag3"), 423},
        };

        var json = JsonSerializer.Serialize(dict, TestJsonOptions.RelaxedJsonEscaping);

        Assert.Equal("{\"tag\":42,\"tag1\":421,\"tag2\":422,\"tag3\":423}", json);

        var deserialized = JsonSerializer.Deserialize<Dictionary<Tag, int>>(json, TestJsonOptions.RelaxedJsonEscaping);

        Assert.Equivalent(dict, deserialized);
    }

    [Fact]
    public void Constructor_And_TryParse_RejectOverlongInput()
    {
        var overlong = new string('a', Tag.MaxLength + 1);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Tag(overlong));
        Assert.False(Tag.TryParse(overlong.AsSpan(), out _));
        Assert.False(Tag.TryParse(Encoding.ASCII.GetBytes(overlong), null, out _));
    }

    [Fact]
    public void Empty_IsTheDefaultAndStillFormats()
    {
        // Tag does not set RejectDefault, so its default converts and formats. Only the JSON writer refuses it.
        Assert.Equal(default, Tag.Empty);
        Assert.Equal(string.Empty, Tag.Empty.ToString());
        Assert.Equal(default, (AsciiString)Tag.Empty);
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(Tag.Empty));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Tag>("\"\""));
    }
}
