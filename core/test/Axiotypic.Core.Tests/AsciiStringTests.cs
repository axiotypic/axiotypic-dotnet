// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic;

public class AsciiStringTests
{
    [Theory]
    [InlineData("Upper")]
    [InlineData("ll")]
    [InlineData("GG")]
    public void RejectsMultiCharacterFormats(string format)
    {
        var value = AsciiString.Parse("Ab", CultureInfo.InvariantCulture);
        var error = Assert.Throws<FormatException>(() => value.TryFormat(new char[2], out _, format, null));
        Assert.DoesNotContain(format, error.Message, StringComparison.Ordinal);
        error = Assert.Throws<FormatException>(() => value.TryFormat(new byte[2], out _, format, null));
        Assert.DoesNotContain(format, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ab")]
    public void RejectsUnknownFormatsWhateverTheLength(string text)
    {
        var value = AsciiString.Parse(text, CultureInfo.InvariantCulture);
        _ = Assert.Throws<FormatException>(() => value.ToString("q", null));
        _ = Assert.Throws<FormatException>(() => value.TryFormat(new char[1], out _, "q", null));
        _ = Assert.Throws<FormatException>(() => value.TryFormat(new byte[1], out _, "q", null));
    }

    [Theory]
    [InlineData("G")]
    [InlineData("g")]
    public void GeneralFormatKeepsTheOriginalCase(string format)
    {
        const string Text = "MixedCase";
        var value = (AsciiString)Text;
        Span<char> chars = stackalloc char[Text.Length];
        Span<byte> bytes = stackalloc byte[Text.Length];

        Assert.Equal(Text, value.ToString(format, CultureInfo.InvariantCulture));

        Assert.True(value.TryFormat(chars, out var written, format, CultureInfo.InvariantCulture));
        Assert.Equal(Text.Length, written);
        Assert.Equal(Text, chars.ToString());

        Assert.True(value.TryFormat(bytes, out written, format, CultureInfo.InvariantCulture));
        Assert.Equal(Text.Length, written);
        Assert.True(bytes.SequenceEqual("MixedCase"u8));
    }

    [Theory]
    [InlineData("")]
    [InlineData("G")]
    [InlineData("g")]
    [InlineData("L")]
    [InlineData("l")]
    [InlineData("U")]
    [InlineData("u")]
    public void EmptyValueFormatsIntoEmptyDestination(string format)
    {
        Assert.True(default(AsciiString).TryFormat(Span<char>.Empty, out var chars, format, null));
        Assert.True(default(AsciiString).TryFormat(Span<byte>.Empty, out var bytes, format, null));
        Assert.Equal(0, chars);
        Assert.Equal(0, bytes);
        Assert.Equal(string.Empty, default(AsciiString).ToString(format, null));
    }

    [Theory]
    [MemberData(nameof(AsciiTestData.ValidAsciiCharSequenceStrings), MemberType = typeof(AsciiTestData))]
    public void Cast_from_valid_value(string value)
    {
        var v = (AsciiString)value;
        Assert.Equal(value, v.ToString());
    }

    [Theory]
    [InlineData("£")]
    [InlineData("•")]
    [InlineData("abcdedfgsdjnhgfdlui34987trglih¦")]
    public void TryParse_returns_false_for_non_ascii_input(string value)
    {
        Assert.False(AsciiString.TryParse(value, out _));
    }

    [Theory]
    [InlineData("a", "A", 0)]
    [InlineData("abcdEFG", "ABCdefg", 0)]
    [InlineData("abcdEFGb", "ABCdefg", 1)]
    [InlineData("100000", "100000", 0)]
    [InlineData("100000", "1000000", -1)]
    [InlineData("100000", "10000000", -2)]
    [InlineData("1000000", "100000", 1)]
    [InlineData("A", "a", 0)]
    [InlineData("A", "A", 0)]
    [InlineData("a", "a", 0)]
    [InlineData("a", "B", -1)]
    [InlineData("X", "B", 1)]
    [InlineData(":", ":", 0)]
    [InlineData("\t", "\t", 0)]
    public void Compare_case_insensitive(string a, string b, int expected)
    {
        var c = AsciiString.Parse(a, CultureInfo.InvariantCulture).CompareToIgnoreCase(AsciiString.Parse(b, CultureInfo.InvariantCulture));
        Assert.Equal(expected, c);
    }

    [Theory]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ", "ABCDEFGHIJKLMNOPQRSTUVWXYZ")]
    [InlineData("\"6a004564-0000-1100-0000-68e77d630000\"", "\"6a004564-0000-1100-0000-68e77d630000\"")]
    [InlineData("\\\"6a004564-0000-1100-0000-68e77d630000\\\"", "\\\"6a004564-0000-1100-0000-68e77d630000\\\"")]
    public void ToString_returns_string(string value, string expected)
    {
        var c = AsciiString.Parse(value, CultureInfo.InvariantCulture);
        Assert.Equal(expected, c.ToString());
    }

    [Theory]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ", "abcdefghijklmnopqrstuvwxyz")]
    public void ToStringLower_returns_lower_string(string value, string expected)
    {
        var c = AsciiString.Parse(value, CultureInfo.InvariantCulture);
        Assert.Equal(expected, c.ToStringLower());
    }

    [Theory]
    [InlineData(10)]
    [InlineData(100)]
    [InlineData(541)]
    [InlineData(1000)]
    [InlineData(3456)]
    public void ToStringLower_ShouldReturnCorrectString(int length)
    {
        // Arrange
        var chars = new char[length];
        chars.AsSpan().Fill('A');

        // Act
        var result = AsciiString.Parse(chars, CultureInfo.InvariantCulture).ToStringLower();

        // Assert
        Assert.Equal(length, result.Length);
        Assert.True(result.All(c => c == 'a'));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(541)]
    [InlineData(1000)]
    [InlineData(3456)]
    public void ToStringUpper_ShouldReturnCorrectString(int length)
    {
        // Arrange
        var chars = new char[length];
        chars.AsSpan().Fill('a');

        // Act
        var result = AsciiString.Parse(chars, CultureInfo.InvariantCulture).ToStringUpper();

        // Assert
        Assert.Equal(length, result.Length);
        Assert.True(result.All(c => c == 'A'));
    }

    [Theory]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "ABCDEFGHIJKLMNOPQRSTUVWXYZ")]
    public void ToStringUpper_returns_upper_string(string value, string expected)
    {
        var c = AsciiString.Parse(value, CultureInfo.InvariantCulture);
        Assert.Equal(expected, c.ToStringUpper());
    }

    [Theory]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "xyz")]
    public void EndsWith(string value, string test)
    {
        var c = AsciiString.Parse(value, CultureInfo.InvariantCulture);
        Assert.True(c.EndsWith(AsciiString.Parse(test, CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void StartsWith_String_WithTooLongValue_ShouldReturnFalse()
    {
        // Arrange
        var value = AsciiString.Parse("a", CultureInfo.InvariantCulture);

        // Act
        var result = value.StartsWith("ab");

        // Assert
        Assert.False(result);
    }

    [Theory]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "abc")]
    public void StartsWith(string value, string test)
    {
        var c = AsciiString.Parse(value, CultureInfo.InvariantCulture);
        Assert.True(c.StartsWith(AsciiString.Parse(test, CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void EndsWith_String_WithTooLongValue_ShouldReturnFalse()
    {
        // Arrange
        var value = AsciiString.Parse("a", CultureInfo.InvariantCulture);

        // Act
        var result = value.EndsWith("ab");

        // Assert
        Assert.False(result);
    }

    [Theory]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "z")]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "vwxyz")]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "bcdefghijklmnopqrstuvwxyz")]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "")]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "abcdefghijklmnopqrstuvwxyz")]
    public void EndsWith_string(string value, string test)
    {
        var c = AsciiString.Parse(value, CultureInfo.InvariantCulture);
        Assert.True(c.EndsWith(test));
    }

    [Theory]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "abc")]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "")]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "abcdefghijklmnopqrstuvwxyz")]
    public void StartsWith_string(string value, string test)
    {
        var c = AsciiString.Parse(value, CultureInfo.InvariantCulture);
        Assert.True(c.StartsWith(test));
    }

    [Theory]
    [InlineData("abcdefghijklmnopqrstuvwxyz")]
    public void Indexer_returns_indexed_asciichar(string value)
    {
        Assert.NotNull(value);
        var c = AsciiString.Parse(value, CultureInfo.InvariantCulture);

        for (var i = 0; i < value.Length; i++)
        {
            Assert.Equal(value[i], c[i]);
        }
    }

    [Theory]
    [InlineData("abcdefghijklmnopqrstuvwxyz")]
    public void GetEnumerator_returns_enumerator_that_enumerates(string value)
    {
        Assert.NotNull(value);
        var c = AsciiString.Parse(value, CultureInfo.InvariantCulture);

        var i = 0;

        foreach (var item in c)
        {
            Assert.Equal(value[i], item);
            i++;
        }

        Assert.Equal(value.Length, i);
    }

    [Fact]
    public void ToCharArray_ShouldReturnCorrectArray()
    {
        // Arrange
        const string value = "abcdefghijklmnopqrstuvwxyz";
        var asciiString = AsciiString.Parse(value, CultureInfo.InvariantCulture);

        // Act
        var result = asciiString.ToCharArray();

        // Assert
        Assert.Equal(value.ToCharArray(), result);
    }

    [Fact]
    public void ToCharSequence_ShouldReturnCorrectSequence()
    {
        // Arrange
        const string value = "abcdefghijklmnopqrstuvwxyz";
        var asciiString = AsciiString.Parse(value, CultureInfo.InvariantCulture);

        // Act
        var result = asciiString.ToCharSequence();

        // Assert
        Assert.Equal(value.ToCharArray(), result.Span.ToArray());
    }

    [Fact]
    public void EqualsReturnsTrueForEqualValues()
    {
        // Arrange
        const string value = "abcdefghijklmnopqrstuvwxyz";
        var asciiString1 = AsciiString.Parse(value, CultureInfo.InvariantCulture);
        var asciiString2 = AsciiString.Parse(value, CultureInfo.InvariantCulture);

        // Assert
        Assert.Equal(asciiString1, asciiString2);
    }

    [Fact]
    public void GetHashCodeReturnsSameValueForEqualValues()
    {
        // Arrange
        const string value = "abcdefghijklmnopqrstuvwxyz";
        var asciiString1 = AsciiString.Parse(value, CultureInfo.InvariantCulture);
        var asciiString2 = AsciiString.Parse(value, CultureInfo.InvariantCulture);

        // Act
        var hashCode1 = asciiString1.GetHashCode();
        var hashCode2 = asciiString2.GetHashCode();

        // Assert
        Assert.Equal(hashCode1, hashCode2);
    }

    [Fact]
    public void TryParse_Utf8_WithValidBytes_ShouldReturnTrue()
    {
        // Arrange
        var bytes = "abcdefghijklmnopqrstuvwxyz"u8;

        // Act
        var result = AsciiString.TryParse(bytes, default, out _);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void TryFormat_Utf8_WithCorrectBuffer_ShouldReturnTrue()
    {
        // Arrange
        var bytes = "abcdefghijklmnopqrstuvwxyz"u8;
        var value = AsciiString.Parse(bytes, null);
        Span<byte> buffer = stackalloc byte[bytes.Length];

        // Act
        var success = value.TryFormat(buffer, out var bytesWritten, default, default);

        // Assert
        Assert.True(success);
        Assert.Equal(bytes.Length, bytesWritten);
        Assert.True(buffer.SequenceEqual(bytes));
    }

    [Fact]
    public void TryFormat_Utf8_WithIncorrectBuffer_ShouldReturnFalse()
    {
        // Arrange
        var bytes = "abcdefghijklmnopqrstuvwxyz"u8;
        var value = AsciiString.Parse(bytes, null);
        Span<byte> buffer = stackalloc byte[bytes.Length - 1];

        // Act
        var success = value.TryFormat(buffer, out var bytesWritten, default, default);

        // Assert
        Assert.False(success);
        Assert.Equal(0, bytesWritten);
    }

    [Fact]
    public void TryParse_WithLongInput_ShouldCorrectlyParse()
    {
        // Arrange
        var chars = new char[1000];
        chars.AsSpan().Fill('a');

        // Act
        var result = AsciiString.TryParse(chars, default, out var value);

        // Assert
        Assert.True(result);
        Assert.Equal(1000, value.Length);
    }

    [Theory]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "abcdefghijklmnopqrstuvwxyz")]
    [InlineData("zyxwvutsrqponmlkjihgfedcba", "a")]
    [InlineData("a", "")]
    public void Contains_True(string h, string n)
    {
        var haystack = AsciiString.Parse(h, CultureInfo.InvariantCulture);
        var needle = AsciiString.Parse(n, CultureInfo.InvariantCulture);
        Assert.True(haystack.Contains(needle));
        Assert.True(haystack.Contains(needle.AsSpan()));
        Assert.True(haystack.Contains(needle.AsBytes()));
    }

    [Theory]
    [InlineData("abcdefghijklmnopqrstuvwxyz", " ")]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "a ")]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "zyxwvutsrqponmlkjihgfedcb")]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "abcdefghijklmnopqrstuvwxyz ")]
    [InlineData("abcdefghijklmnopqrstuvwxyz", " abcdefghijklmnopqrstuvwxyz")]
    [InlineData("z", "abcdefghijklmnopqrstuvwxy")]
    [InlineData("", "a")]
    public void Contains_False(string h, string n)
    {
        // Arrange
        var haystack = AsciiString.Parse(h, CultureInfo.InvariantCulture);
        var needle = AsciiString.Parse(n, CultureInfo.InvariantCulture);

        // Assert
        Assert.False(haystack.Contains(needle));
        Assert.False(haystack.Contains(needle.AsSpan()));
        Assert.False(haystack.Contains(needle.AsBytes()));
        Assert.False(haystack.Contains((ReadOnlySpan<byte>)[0xff]));
    }

    [Fact]
    public void LastIndexOf_ShouldReturnLastIndex()
    {
        // Arrange
        var value = AsciiString.Parse("abcdefghijklmnopqrstuvwxyza", CultureInfo.InvariantCulture);
        var needle = AsciiChar.FromChar('a');

        // Act
        var result = value.LastIndexOf(needle);

        // Assert
        Assert.Equal(value.Length - 1, result);
    }

    [Fact]
    public void IndexOf_ShouldReturnFirstIndex()
    {
        // Arrange
        var value = AsciiString.Parse("abcdefghijklmnopqrstuvwxyza", CultureInfo.InvariantCulture);
        var needle = AsciiChar.FromChar('a');

        // Act
        var result = value.IndexOf(needle);

        // Assert
        Assert.Equal(0, result);
    }

    [Fact]
    public void ComparisonAndSearch_AgreeWithOrdinalStrings()
    {
        const string Characters = "aAbB_\0\u007fz";
        var text = string.Concat(Enumerable.Repeat(Characters, 5));

        // Every prefix, and the whole text with a difference at every position.
        var texts = Enumerable.Range(0, text.Length + 1).Select(i => text[..i])
            .Concat(Enumerable.Range(0, text.Length).Select(i => text[..i] + 'Z' + text[(i + 1)..]))
            .ToArray();

        foreach (var x in texts)
        {
            foreach (var y in texts)
            {
                var a = (AsciiString)x;
                var b = (AsciiString)y;

                Assert.Equal(x == y, a.Equals(b));
                Assert.Equal(Math.Sign(string.CompareOrdinal(x, y)), Math.Sign(a.CompareTo(b)));
                Assert.Equal(
                    Math.Sign(string.CompareOrdinal(x.ToLowerInvariant(), y.ToLowerInvariant())),
                    Math.Sign(a.CompareToIgnoreCase(b)));
            }

            for (var i = 0; i <= x.Length; i++)
            {
                Assert.True(((AsciiString)x).StartsWith((AsciiString)x[..i]));
                Assert.True(((AsciiString)x).EndsWith((AsciiString)x[i..]));
            }

            foreach (var c in Characters)
            {
                Assert.Equal(x.IndexOf(c, StringComparison.Ordinal), ((AsciiString)x).IndexOf((AsciiChar)c));
                Assert.Equal(x.LastIndexOf(c, StringComparison.Ordinal), ((AsciiString)x).LastIndexOf((AsciiChar)c));
                Assert.Equal(x.Contains(c, StringComparison.Ordinal), ((AsciiString)x).Contains((AsciiChar)c));
            }
        }
    }

    [Fact]
    public void GetRepeatableHashCode_ReturnsExpectedValue()
    {
        var value = AsciiString.Parse("abcdefghijklmnopqrstuvwxyza", CultureInfo.InvariantCulture);
        Assert.Equal(10941012414329798000u, value.GetRepeatableHashCode());
    }

    [Theory]
    [InlineData("\"abcdefg123456\"", "abcdefg123456")]
    [InlineData("\"abcde\\\\fg123456\"", "abcde\\fg123456")]
    [InlineData("\"\\\"6a004564-0000-1100-0000-68e77d630000\\\"\"", "\"6a004564-0000-1100-0000-68e77d630000\"")]
    [InlineData("\"\\\\\\\"6a004564-0000-1100-0000-68e77d630000\\\\\\\"\"", "\\\"6a004564-0000-1100-0000-68e77d630000\\\"")]
    public void Deserialize_Json(string json, string expected)
    {
        var deserialized = JsonSerializer.Deserialize<AsciiString>(json);
        Assert.Equal(expected, deserialized.ToString());
    }

    [Fact]
    public void Equals_NullString_ReturnsFalseAndStartsWithEndsWithNullThrows()
    {
        var value = AsciiString.Parse("abc", CultureInfo.InvariantCulture);
        Assert.False(value.Equals((string?)null));
        Assert.False(default(AsciiString).Equals((string?)null));
        Assert.False(value.EqualsIgnoreCase((string?)null));
        Assert.False(default(AsciiString).EqualsIgnoreCase((string?)null));
        _ = Assert.Throws<ArgumentNullException>(() => value.StartsWith((string)null!));
        _ = Assert.Throws<ArgumentNullException>(() => value.EndsWith((string)null!));
    }

    [Fact]
    public void Deserialize_NonStringToken_ThrowsJsonException()
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AsciiString>("123"));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AsciiChar2>("123"));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CharSequence>("123"));
    }

    [Fact]
    public void AsciiString_Constructor_DefensivelyCopiesMemory()
    {
        AsciiChar[] backing = [(AsciiChar)'a', (AsciiChar)'b'];
        var str = new AsciiString(backing.AsMemory());
        backing[0] = (AsciiChar)'z';

        Assert.Equal("ab", str.ToString());
    }

    [Fact]
    public void AsciiString_Constructor_KeepsNoStorageForEmptyMemory()
    {
        // Assert.Equal compares the items. Equals also compares the storage, and an empty array counts as storage.
        Assert.True(new AsciiString(ReadOnlyMemory<AsciiChar>.Empty).AsMemory().Equals(ReadOnlyMemory<AsciiChar>.Empty));
        Assert.True(new AsciiString(new AsciiChar[1].AsMemory(1)).AsMemory().Equals(ReadOnlyMemory<AsciiChar>.Empty));
    }

    [Fact]
    public void AsciiString_Slice_SharesTheMemoryOfTheString()
    {
        var text = AsciiString.Parse("abcdef", CultureInfo.InvariantCulture);

        Assert.True(text.AsSpan().Overlaps(text.Slice(2, 3).AsSpan(), out var offset));
        Assert.Equal(2, offset);
        Assert.True(text.Slice(2, 0).AsMemory().Equals(text.AsMemory().Slice(2, 0)));
    }
}
