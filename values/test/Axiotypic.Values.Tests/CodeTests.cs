// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

public sealed class CodeTests
{
    [Theory]
    [InlineData("abc", "abc", true)]
    [InlineData("abc", "xyz", false)]
    [InlineData("abc", "ABC", false)]
    [InlineData(".", ".", true)]
    [InlineData("", "", true)]
    public void EqualsTest(string c1, string c2, bool eq)
    {
        var code1 = new Code(c1);
        var code2 = new Code(c2);
        if (eq)
        {
            Assert.Equal(code1, code2);
        }
        else
        {
            Assert.NotEqual(code1, code2);
        }
    }

    [Theory]
    [InlineData("abc", "abc")]
    [InlineData(".", " . ")]
    [InlineData("", "\t")]
    public void EqualCodesHaveEqualHashCodes(string c1, string c2)
    {
        var code1 = new Code(c1);
        var code2 = new Code(c2);
        Assert.Equal(code1, code2);
        Assert.Equal(code1.GetHashCode(), code2.GetHashCode());
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("ABC")]
    [InlineData("123")]
    [InlineData("x.y:Z")]
    [InlineData("")]
    public void ToStringTest(string code)
    {
        var str = new Code(code).ToString();
        Assert.Equal(code, str);
    }

    [Fact]
    public void EmptyTest()
    {
        Assert.Equal(Code.Empty, new());
    }

    [Fact]
    public void CompareTo_less_than()
    {
        var v1 = new Code("AAAAAA");
        var v2 = new Code("AAAAAB");
        Assert.True(v1.CompareTo(v2, StringComparison.Ordinal) < 0);
    }

    [Fact]
    public void CompareTo_greater_than()
    {
        var v1 = new Code("AAAAAB");
        var v2 = new Code("AAAAAA");
        Assert.True(v1.CompareTo(v2, StringComparison.Ordinal) > 0);
    }

    [Fact]
    public void CompareTo_equal()
    {
        var v1 = new Code("AAAAAB");
        var v2 = new Code("AAAAAB");
        Assert.True(v1.CompareTo(v2, StringComparison.Ordinal) == 0);
    }

    [Theory]
    [InlineData(StringComparison.Ordinal)]
    [InlineData(StringComparison.InvariantCulture)]
    [InlineData(StringComparison.InvariantCultureIgnoreCase)]
    public void CompareTo_and_Equals_compare_empty_text_the_same_way(StringComparison comparison)
    {
        // Linguistic comparisons can ignore the null character.
        var other = new Code("\0");
        var equal = StringComparer.FromComparison(comparison).Compare("", "\0") == 0;

        Assert.Equal(equal, Code.Empty.Equals(other, comparison));
        Assert.Equal(equal, Code.Empty.CompareTo(other, comparison) == 0);
        Assert.Equal(equal, other.CompareTo(Code.Empty, comparison) == 0);
    }

    [Fact]
    public void CompareTo_DefaultOverload_UsesOrdinalComparison()
    {
        var lower = new Code("a");
        var upper = new Code("B");
        Assert.True(Comparer<Code>.Default.Compare(lower, upper) > 0);
        Assert.True(new Code("B") < new Code("a"));
        Assert.True(new Code("B") <= new Code("a"));
        Assert.True(new Code("a") > new Code("B"));
        Assert.True(new Code("a") >= new Code("B"));
    }

    [Fact]
    public void Parse_WithEmptySpan_ShouldReturnDefault()
    {
        var a = Code.Parse([], null);
        Assert.Equal(Code.Empty, a);
    }

    [Fact]
    public void Parse_WithEmptyString_ShouldReturnDefault()
    {
        var a = Code.Parse(string.Empty, null);
        Assert.Equal(Code.Empty, a);
    }

    [Fact]
    public void Parse_WithNullString_ShouldThrowArgumentNull()
    {
        _ = Assert.Throws<ArgumentNullException>(() => Code.Parse(null!, null));
    }

    [Fact]
    public void TryParse_WithEmptySpan_ShouldReturnTrueAndDefaultResult()
    {
        var success = Code.TryParse([], null, out var result);
        Assert.True(success);
        Assert.Equal(Code.Empty, result);
    }

    [Fact]
    public void TryParse_WithNullString_ShouldReturnFalseAndDefaultResult()
    {
        var success = Code.TryParse(null, null, out var result);
        Assert.False(success);
        Assert.Equal(Code.Empty, result);
    }

    [Fact]
    public void TryParse_WithEmptyString_ShouldReturnTrueAndDefaultResult()
    {
        var success = Code.TryParse(string.Empty, null, out var result);
        Assert.True(success);
        Assert.Equal(Code.Empty, result);
    }

    [Fact]
    public void TryFormat_WithEmptyCode_ShouldReturnTrueWithNothingWritten()
    {
        // Arrange
        var code = Code.Empty;
        var buffer = new char[1];

        // Act
        var success = code.TryFormat(buffer, out var charsWritten, default, default);

        // Assert
        Assert.True(success);
        Assert.Equal(0, charsWritten);
    }

    [Fact]
    public void EqualValuesAreEqual()
    {
        var v1 = Code.Parse("AAAAAB", null);
        var v2 = Code.Parse(v1.ToString(), null);
        Assert.Equal(v1, v2);
    }

    [Fact]
    public void EqualValuesAsObjectsAreEqual()
    {
        var v1 = (object)Code.Parse("AAAAAB", null);
        var v2 = (object)Code.Parse(v1.ToString()!, null);
        Assert.Equal(v1, v2);
    }

    [Fact]
    public void New_WithInvalidCode_ShouldThrowFormatException()
    {
        // Arrange
        const string code = "123456789012345678901234567890121";

        // Act
        static void New()
        {
            _ = new Code(code);
        }

        // Assert
        _ = Assert.Throws<FormatException>(New);
    }

    [Fact]
    public void Equal_codes_from_a_span_a_string_and_a_number_share_one_string()
    {
        // Another test can replace the shared string between two reads, but not between every pair.
        Assert.Contains(Enumerable.Range(0, 100), static _ =>
        {
            var text = Code.Parse("73001".AsSpan(), null).ToString();
            return ReferenceEquals(text, new Code(" 73001 ").ToString())
                && ReferenceEquals(text, ((Code)73001).ToString());
        });
    }

    [Fact]
    public void Constructor_checks_the_trimmed_length_before_copying()
    {
        var text = " " + new string('a', 1_000_000);

        var before = AllocationCounter.Start();
        _ = Assert.Throws<FormatException>(() => new Code(text));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.InRange(allocated, 0, text.Length);
    }

    [Fact]
    public void Construction_and_parsing_reuse_strings_that_need_no_trimming()
    {
        // More strings than are kept, so most calls find other text in the slot.
        var texts = Enumerable.Range(0, 2_000).Select(static i => $"KEEP-{i}").ToArray();
        _ = new Code(texts[0]);

        var before = AllocationCounter.Start();
        foreach (var text in texts)
        {
            _ = new Code(text);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        before = AllocationCounter.Start();
        foreach (var text in texts)
        {
            _ = Code.Parse(text, null);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Parsing_trims_before_checking_the_limit_and_caching_the_text()
    {
        var expected = new string('a', Code.MaxLength);
        var text = " " + expected + "\t";

        Assert.True(Code.TryParse(text, null, out var code));
        Assert.Equal(expected, code.ToString());
        Assert.Equal(expected, new Code(text).ToString());
        Assert.Equal(expected, Code.Parse(text, null).ToString());
        Assert.Equal(expected, Code.Parse(text.AsSpan(), null).ToString());
    }

    [Fact]
    public void Threads_that_read_many_codes_at_once_get_the_text_they_read()
    {
        // More codes than are kept, so that threads replace each other's text.
        _ = Parallel.For(0, 20_000, static i =>
        {
            var text = string.Create(CultureInfo.InvariantCulture, $"RACE-{i % 2_000}");
            Assert.Equal(text, Code.Parse(text.AsSpan(), null).ToString());
        });
    }

    [Fact]
    public void FromInt_WithValidCode_ShouldReturnCode()
    {
        // Arrange
        const int code = 1234567890;

        // Act
        var result = (Code)code;

        // Assert
        Assert.Equal(code.ToString(CultureInfo.InvariantCulture), result.ToString(null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ToString_WithEmptyCode_ShouldReturnEmptyString()
    {
        // Arrange
        var code = Code.Empty;

        // Act
        var result = code.ToString();

        // Assert
        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void TryFormat_WithBufferTooSmall_ShouldReturnFalse()
    {
        // Arrange
        var code = Code.Parse("123", null);
        var buffer = Span<char>.Empty;

        // Act
        var success = code.TryFormat(buffer, out var charsWritten, default, default);

        // Assert
        Assert.False(success);
        Assert.Equal(0, charsWritten);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void New_WithEmptyCode_ShouldOrderEquallyWithEmpty(string value)
    {
        var code = new Code(value);

        Assert.Equal(0, Comparer<Code>.Default.Compare(code, Code.Empty));
        Assert.Equal(0, code.CompareOrdinal(Code.Empty));
        Assert.Equal(0, code.CompareOrdinalIgnoreCase(Code.Empty));
        Assert.Equal(Code.Empty.GetHashCode(), code.GetHashCode());
        _ = Assert.Single(new SortedSet<Code> { code, Code.Empty });
    }

    [Theory]
    [InlineData(StringComparison.Ordinal)]
    [InlineData(StringComparison.OrdinalIgnoreCase)]
    [InlineData(StringComparison.InvariantCulture)]
    public void Equals_WithComparison_ShouldTreatEmptyCodesAsEqual(StringComparison comparison)
    {
        Assert.True(Code.Empty.Equals(Code.Empty, comparison));
        Assert.True(Code.Empty.Equals(new Code(""), comparison));
        Assert.True(new Code("").Equals(Code.Empty, comparison));
        Assert.True(Code.Empty.Equals("", comparison));
        Assert.True(new Code("").Equals("", comparison));
        Assert.False(Code.Empty.Equals((string?)null, comparison));
        Assert.False(Code.Empty.Equals(new Code("a"), comparison));
        Assert.False(new Code("a").Equals(Code.Empty, comparison));
    }

    [Fact]
    public void Equals_WithComparison_ShouldUseTheComparison()
    {
        var lower = new Code("abc");
        var upper = new Code("ABC");

        Assert.False(lower.Equals(upper, StringComparison.Ordinal));
        Assert.True(lower.Equals(upper, StringComparison.OrdinalIgnoreCase));
        Assert.False(lower.Equals("ABC", StringComparison.Ordinal));
        Assert.True(lower.Equals("ABC", StringComparison.OrdinalIgnoreCase));
    }
}
