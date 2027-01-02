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
        "",
        "AB123456",
        "AB1234567",
        "AB12345678",
        "ABC12345",
        "ABCD12345",
        "ABCD123456789",
        "ABC123456789",
        "ABCDE123456",
        "zzz000000",
        "xxx1111111",
        "ABCd123456",
        "AbC123456",
        // The characters on either side of the letters and the digits.
        "@BC123456",
        "[BC123456",
        "ABC12345/",
        "ABC12345:",
        "WWWW11111!1",
        "ABC12A456",
        " ABC123456",
        "ABC123456\n",
        "ABCD12345\u00A9",
        // A letter and digits that are not ASCII.
        "\uFF21BC123456",
        "ABC\u0661\u0662\u0663\u0664\u0665\u0666",
    ];

    [Theory]
    [MemberData(nameof(ValidCodes))]
    public void Every_way_to_read_a_valid_code_keeps_its_text(string text)
    {
        Assert.True(DiagnosticCode.IsValid(text));
        Assert.True(DiagnosticCode.TryParse(text, out var fromText));
        Assert.True(DiagnosticCode.TryParse(text.AsSpan(), out var fromSpan));
        DiagnosticCode[] codes =
        [
            fromText,
            fromSpan,
            new(text),
            new(text.AsSpan()),
            text,
            DiagnosticCode.FromString(text),
            DiagnosticCode.Parse(text, null),
            DiagnosticCode.Parse(text.AsSpan(), null),
            DiagnosticCode.ParseInvariant(text),
            DiagnosticCode.ParseInvariant(text.AsSpan()),
        ];

        Assert.All(codes, code =>
        {
            Assert.Equal(text, code.ToString());
            Assert.Equal(text, (string)code);
            Assert.Equal(text, code.AsSpan().ToString());
            Assert.Equal(text.Length, code.Length);
            Assert.Equal((object)fromText, code);
            Assert.Equal(fromText.GetHashCode(), code.GetHashCode());
        });
    }

    [Theory]
    [MemberData(nameof(InvalidCodes))]
    public void Every_way_to_read_an_invalid_code_refuses_it(string text)
    {
        Assert.False(DiagnosticCode.IsValid(text));
        Assert.False(DiagnosticCode.TryParse(text, out _));
        Assert.False(DiagnosticCode.TryParse(text.AsSpan(), out _));
        _ = Assert.Throws<ArgumentOutOfRangeException>("code", () => new DiagnosticCode(text));
        _ = Assert.Throws<ArgumentOutOfRangeException>("code", () => new DiagnosticCode(text.AsSpan()));
        _ = Assert.Throws<ArgumentOutOfRangeException>("code", () => DiagnosticCode.FromString(text));
        _ = Assert.Throws<ArgumentOutOfRangeException>("code", () => ConvertImplicitly(text));
        _ = Assert.Throws<FormatException>(() => DiagnosticCode.Parse(text, null));
        _ = Assert.Throws<FormatException>(() => DiagnosticCode.ParseInvariant(text));
        _ = Assert.Throws<FormatException>(() => DiagnosticCode.ParseInvariant(text.AsSpan()));
    }

    [Fact]
    public void Null_text_is_refused()
    {
        Assert.False(DiagnosticCode.TryParse((string?)null, out _));
        _ = Assert.Throws<ArgumentNullException>("code", () => new DiagnosticCode((string)null!));
        _ = Assert.Throws<ArgumentNullException>("code", () => DiagnosticCode.FromString(null!));
        _ = Assert.Throws<ArgumentNullException>("code", () => ConvertImplicitly(null!));
        _ = Assert.Throws<ArgumentNullException>("s", () => DiagnosticCode.Parse((string)null!, null));
        _ = Assert.Throws<ArgumentNullException>("s", () => DiagnosticCode.ParseInvariant((string)null!));
    }

    [Theory]
    [InlineData("not a code", typeof(ArgumentOutOfRangeException))]
    [InlineData("", typeof(ArgumentOutOfRangeException))]
    [InlineData(null, typeof(ArgumentNullException))]
    public void Equality_accepts_text_that_ordering_refuses(string? text, Type refusal)
    {
        var code = DiagnosticCode.FromString("ABCD12345678");

        Assert.False(code == text);
        Assert.False(code.Equals(text));
        Assert.Throws(refusal, () => code < text!);
        Assert.Throws(refusal, () => text! >= code);
        Assert.Throws(refusal, () => (object)code.CompareTo(text!));
    }

    private static DiagnosticCode ConvertImplicitly(string text)
    {
        return text;
    }

    [Fact]
    public void The_empty_code_is_the_default_and_has_no_text()
    {
        Assert.Equal(default, DiagnosticCode.Empty);
        Assert.Equal("", DiagnosticCode.Empty.ToString());
        Assert.Equal(0, DiagnosticCode.Empty.Length);
        Assert.True(DiagnosticCode.Empty.AsSpan().IsEmpty);
    }

    [Fact]
    public void Reading_a_string_keeps_that_instance()
    {
        var first = string.Concat("KEEP", "000001".AsSpan());
        var second = string.Concat("KEEP", "000001".AsSpan());

        Assert.Same(first, new DiagnosticCode(first).ToString());
        Assert.Same(second, new DiagnosticCode(second).ToString());
        Assert.Same(first, DiagnosticCode.ParseInvariant(first).ToString());
        Assert.True(DiagnosticCode.TryParse(second, out var parsed));
        Assert.Same(second, parsed.ToString());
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

    [Theory]
    [InlineData("WWWW11111111", "WWWW11111111", true)]
    [InlineData("ABC1234567", "ABC1234567", true)]
    [InlineData("ABCD12345678", "ABCD1234567", false)]
    [InlineData("ABCD12345678", "ABCD12345679", false)]
    [InlineData("XBCD12345678", "ABCD12345678", false)]
    public void Codes_are_equal_only_if_their_text_is(string first, string second, bool expected)
    {
        var left = new DiagnosticCode(first);
        var right = new DiagnosticCode(second);

        Assert.Equal(expected, left.Equals(right));
        Assert.Equal(expected, left.Equals((object)right));
        Assert.Equal(expected, left == right);
        Assert.Equal(!expected, left != right);
    }

    [Theory]
    [InlineData("", "", true)]
    [InlineData("ABCD12345678", "ABCD12345678", true)]
    [InlineData("ABCD12345678", "", false)]
    [InlineData("ABCD12345678", "ABCD12345679", false)]
    [InlineData("ABCD12345678", "not a code", false)]
    [InlineData("ABCD12345678", null, false)]
    [InlineData("", null, true)]
    public void String_equality_is_the_same_in_both_orders(string value, string? text, bool expected)
    {
        var code = string.IsNullOrEmpty(value) ? DiagnosticCode.Empty : new DiagnosticCode(value);

        Assert.Equal(expected, code.Equals(text));
        Assert.Equal(expected, code.Equals(text.AsSpan()));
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

    // Each comparison must also compile. Implicit conversions in both directions would make several of them ambiguous.
    [Fact]
    public void Codes_compare_with_literals_nullable_codes_null_and_default()
    {
        var code = new DiagnosticCode("ABCD12345678");
        var some = CreateNullable("ABCD12345678");
        var none = CreateNullable(null);
        Notification[] notifications = [Notification.CreateError(code, "Message")];
        var notification = Array.Find(notifications, item => item.Level == NotificationLevel.Error);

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

    [Theory]
    [InlineData("ABC123456", 12, true)]
    [InlineData("ABC123456", 9, true)]
    [InlineData("ABC123456", 8, false)]
    [InlineData("", 0, true)]
    public void TryFormat_writes_the_whole_code_or_nothing(string text, int size, bool expected)
    {
        var code = string.IsNullOrEmpty(text) ? DiagnosticCode.Empty : new DiagnosticCode(text);
        var buffer = new char[size];

        Assert.Equal(expected, code.TryFormat(buffer, out var charsWritten, default, null));
        Assert.Equal(expected ? text : "", new string(buffer, 0, charsWritten));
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
