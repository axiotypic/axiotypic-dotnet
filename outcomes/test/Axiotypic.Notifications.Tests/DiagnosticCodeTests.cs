// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Notifications.Tests;

public sealed class DiagnosticCodeTests
{
    public static TheoryData<string> ValidCodes { get; } =
    [
        "ABC123456",
        "ABC1234567",
        "ABC12345678",
        "ABCD123456",
        "ABCD1234567",
        "ABCD12345678",
        "ZZZ000000",
        "XYX1111111",
        "WWWW11111111",
    ];

    public static TheoryData<string> InvalidCodes { get; } =
    [
        "AB123456",
        "AB1234567",
        "AB12345678",
        "ABC12345",
        "ABCD12345",
        "ABCD123456789",
        "ABC123456789",
        "zzz000000",
        "xxx1111111",
        "WWWW11111!1",
    ];

    [Theory]
    [MemberData(nameof(ValidCodes))]
    public void InitializeWithValidCode(string code)
    {
        var diagnosticCode = new DiagnosticCode(code);
        Assert.Equal(code, diagnosticCode.ToString());
    }

    [Fact]
    public void New_WithAString_KeepsThatInstance()
    {
        var first = string.Concat("KEEP", "000001".AsSpan());
        var second = string.Concat("KEEP", "000001".AsSpan());

        Assert.Same(first, new DiagnosticCode(first).ToString());
        Assert.Same(second, new DiagnosticCode(second).ToString());
    }

    [Fact]
    public void New_WithEqualSpans_SharesOneString()
    {
        // Another test can replace the shared string between two reads, but not between every pair.
        Assert.Contains(Enumerable.Range(0, 100), static _ => ReferenceEquals(
            new DiagnosticCode("POOL000001".AsSpan()).ToString(),
            DiagnosticCode.ParseInvariant("POOL000001".AsSpan()).ToString()));
    }

    [Fact]
    public void Threads_that_read_many_codes_at_once_get_the_text_they_read()
    {
        // More codes than are kept, so that threads replace each other's text.
        _ = Parallel.For(0, 20_000, static i =>
        {
            var text = string.Create(CultureInfo.InvariantCulture, $"RACE{i % 2_000:D6}");
            Assert.Equal(text, DiagnosticCode.ParseInvariant(text.AsSpan()).ToString());
        });
    }

    [Fact]
    public void New_WithNullString_Throws()
    {
        _ = Assert.Throws<ArgumentNullException>("code", () => new DiagnosticCode((string)null!));
    }

    [Theory]
    [InlineData("WWWW11111111", "WWWW11111111", true)]
    [InlineData("ABC1234567", "ABC1234567", true)]
    [InlineData("ABCD12345678", "ABCD1234567", false)]
    [InlineData("ABCD12345678", "ABCD12345679", false)]
    [InlineData("XBCD12345678", "ABCD12345678", false)]
    public void EqualsTest(string c1, string c2, bool eq)
    {
        var code1 = new DiagnosticCode(c1);
        var code2 = new DiagnosticCode(c2);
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
    [MemberData(nameof(ValidCodes))]
    public void Equal_codes_have_equal_hashes(string text)
    {
        var first = new DiagnosticCode(text);
        var second = DiagnosticCode.ParseInvariant(text.AsSpan());

        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void EmptyTest()
    {
        Assert.Equal(DiagnosticCode.Empty, new());
    }

    [Fact]
    public void EqualsStringOperatorTest()
    {
        Assert.True(DiagnosticCode.Empty == string.Empty);
        Assert.True(new DiagnosticCode("ABCD12345678") == "ABCD12345678");
        Assert.False((DiagnosticCode)"ABCD12345678" == "ABD12345678");
    }

    [Theory]
    [InlineData("", "", true)]
    [InlineData("ABCD12345678", "ABCD12345678", true)]
    [InlineData("ABCD12345678", "", false)]
    [InlineData("ABCD12345678", "not a code", false)]
    [InlineData("ABCD12345678", null, false)]
    [InlineData("", null, true)]
    public void String_equality_is_the_same_in_both_orders(string value, string? text, bool expected)
    {
        var code = string.IsNullOrEmpty(value) ? DiagnosticCode.Empty : new DiagnosticCode(value);

        Assert.Equal(expected, code == text);
        Assert.Equal(expected, text == code);
        Assert.Equal(!expected, code != text);
        Assert.Equal(!expected, text != code);
    }

    [Theory]
    [InlineData("ABCD12345678", "ABCD12345678", true)]
    [InlineData("ABCD12345678", "", false)]
    [InlineData("ABCD12345678", "not a code", false)]
    [InlineData("ABCD12345678", null, false)]
    [InlineData("", "", true)]
    [InlineData("", null, false)]
    [InlineData(null, "ABCD12345678", false)]
    [InlineData(null, "not a code", false)]
    [InlineData(null, "", false)]
    [InlineData(null, null, true)]
    public void Nullable_codes_compare_with_strings(string? value, string? text, bool expected)
    {
        var code = CreateNullable(value);

        Assert.Equal(expected, code == text);
        Assert.Equal(expected, text == code);
        Assert.Equal(!expected, code != text);
        Assert.Equal(!expected, text != code);
    }

    // Each comparison must also compile: conversions in both directions once made several of them ambiguous.
    [Fact]
    public void Codes_compare_with_literals_nullable_codes_null_and_default()
    {
        var code = new DiagnosticCode("ABCD12345678");
        var some = CreateNullable("ABCD12345678");
        var none = CreateNullable(null);
        var notification = Notification.Error(code, "Message");

        Assert.True(notification?.Code == "ABCD12345678");
        Assert.True("ABCD12345678" == some);
        Assert.True(some == code);
        Assert.True(code == some);
        Assert.False(none == code);
        Assert.True(none == null);
        Assert.True(null == none);
        Assert.False(some == null);
        Assert.True(none == default);
        Assert.False(code == default);
        Assert.True(DiagnosticCode.Empty == default);
        Assert.False(CreateNullable("") == null);
    }

    private static DiagnosticCode? CreateNullable(string? value)
    {
        return value switch
        {
            null => (DiagnosticCode?)null,
            "" => DiagnosticCode.Empty,
            _ => new DiagnosticCode(value),
        };
    }

    [Fact]
    public void NotEqualsStringOperatorTest()
    {
        Assert.False(DiagnosticCode.Empty != string.Empty);
        Assert.False(new DiagnosticCode("ABCD12345678") != "ABCD12345678");
        Assert.True(new DiagnosticCode("ABCD12345678") != "ABCD45678");
    }

    [Fact]
    public void New_WithCodeLongerThanMaxLength_ShouldThrowArgumentException()
    {
        // Arrange
        var code = "ABCD123456789";

        // Assert
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new DiagnosticCode(code));
    }

    [Theory]
    [MemberData(nameof(InvalidCodes))]
    public void New_WithInvalidCodes_ShouldThrowArgumentException(string code)
    {
        // Assert
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new DiagnosticCode(code));
    }

    [Fact]
    public void Parse_WithNonAsciiChar_ShouldThrowFormatException()
    {
        // Arrange
        const string code = "ABCD12345\u00A9";

        // Act
        _ = Assert.Throws<FormatException>(() => DiagnosticCode.Parse(code.AsSpan(), null));
    }

    [Theory]
    [MemberData(nameof(ValidCodes))]
    public void TryParse_WithValidCode_ShouldReturnTrue(string code)
    {
        // Act
        var result = DiagnosticCode.TryParse(code.AsSpan(), null, out var alphaNumericCode);

        // Assert
        Assert.True(result);
        Assert.Equal(code, alphaNumericCode.ToString());
    }

    [Fact]
    public void TryParse_WithNonAsciiChar_ShouldReturnFalse()
    {
        // Arrange
        const string code = "ABCD12345\u00A9";

        // Act
        Assert.False(DiagnosticCode.TryParse(code.AsSpan(), null, out _));
    }

    [Theory]
    [MemberData(nameof(ValidCodes))]
    public void TryFormat_WithValidCode_ShouldReturnTrue(string codeStr)
    {
        ArgumentNullException.ThrowIfNull(codeStr);

        // Arrange
        var code = new DiagnosticCode(codeStr);
        Span<char> buffer = stackalloc char[DiagnosticCode.MaxLength];

        // Act
        var result = code.TryFormat(buffer, out var charsWritten, null, null);

        // Assert
        Assert.True(result);
        Assert.Equal(codeStr.Length, charsWritten);
        Assert.Equal(codeStr, buffer[..charsWritten].ToString());
    }

    [Fact]
    public void TryFormat_WithInsufficientBuffer_ShouldReturnFalse()
    {
        // Arrange
        var code = new DiagnosticCode("ABC123456");
        Span<char> buffer = stackalloc char[8];

        // Act
        var result = code.TryFormat(buffer, out var charsWritten, null, null);

        // Assert
        Assert.False(result);
        Assert.Equal(0, charsWritten);
    }

    [Theory]
    [MemberData(nameof(ValidCodes))]
    public void Span_ShouldReturnSpan(string codeStr)
    {
        // Arrange
        var code = new DiagnosticCode(codeStr);

        // Act
        var span = code.AsSpan();

        // Assert
        Assert.Equal(codeStr, span.ToString());
    }

    [Fact]
    public void TryFormat_WithEmptyCode_ShouldReturnTrueWithNothingWritten()
    {
        // Arrange
        var code = DiagnosticCode.Empty;
        var buffer = new char[1];

        // Act
        var success = code.TryFormat(buffer, out var charsWritten, default, default);

        // Assert
        Assert.True(success);
        Assert.Equal(0, charsWritten);
    }

    [Theory]
    [MemberData(nameof(ValidCodes))]
    public void EqualValuesAreEqual(string code)
    {
        var v1 = DiagnosticCode.Parse(code, null);
        var v2 = new DiagnosticCode(v1.ToString());
        Assert.Equal(v1, v2);
    }

    [Theory]
    [MemberData(nameof(ValidCodes))]
    public void EqualValuesAsObjectsAreEqual(string code)
    {
        var v1 = (object)DiagnosticCode.Parse(code, null);
        var v2 = (object)new DiagnosticCode(v1.ToString()!);
        Assert.Equal(v1, v2);
    }

    // Ordinal order: digits before letters, and a code before a longer one that starts with it.
    [Theory]
    [InlineData("ABC123456", "ABC123456", 0)]
    [InlineData("ABC123456", "ABC123457", -1)]
    [InlineData("ABC999999", "ABD000000", -1)]
    [InlineData("ABC123456", "ABC1234560", -1)]
    [InlineData("ABC999999", "ABCA000000", -1)]
    [InlineData(null, "AAA000000", -1)]
    [InlineData(null, null, 0)]
    public void Codes_have_ordinal_order(string? lower, string? upper, int expected)
    {
        var left = lower is null ? DiagnosticCode.Empty : new DiagnosticCode(lower);
        var right = upper is null ? DiagnosticCode.Empty : new DiagnosticCode(upper);

        Assert.Equal(expected, Math.Sign(left.CompareTo(right)));
        Assert.Equal(-expected, Math.Sign(right.CompareTo(left)));
        Assert.Equal(expected < 0, left < right);
        Assert.Equal(expected <= 0, left <= right);
        Assert.Equal(expected > 0, left > right);
        Assert.Equal(expected >= 0, left >= right);
        Assert.Equal(expected < 0, right > left);
        Assert.Equal(expected <= 0, right >= left);
    }

    [Fact]
    public void Errors_leave_out_the_rejected_value()
    {
        const string code = "secret value";

        Assert.DoesNotContain(code, Assert.Throws<ArgumentOutOfRangeException>(() => new DiagnosticCode(code)).Message,
            StringComparison.Ordinal);
        Assert.DoesNotContain(code, Assert.Throws<FormatException>(() => DiagnosticCode.ParseInvariant(code)).Message,
            StringComparison.Ordinal);
    }
}
