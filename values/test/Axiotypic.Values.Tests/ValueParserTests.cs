// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.TestValues;

namespace Axiotypic.Values.Tests;

public class ValueParserTests
{
    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("ab")]
    [InlineData(" ab")]
    [InlineData("caf\u00e9 \ud800")]
    public void TryParseString_AgreesWithTheMethodForSpans(string text)
    {
        var expected = ValueParser.TryParse<Label, CharSequence>(text.AsSpan(), null, out var fromSpan);

        Assert.Equal(expected, ValueParser.TryParseString<Label, CharSequence>(text, null, out var fromString));
        Assert.Equal(fromSpan, fromString);

        expected = ValueParser.TryParse<Tag, AsciiString>(text.AsSpan(), null, out var tagFromSpan);

        Assert.Equal(expected, ValueParser.TryParseString<Tag, AsciiString>(text, null, out var tagFromString));
        Assert.Equal(tagFromSpan, tagFromString);
    }

    [Fact]
    public void TryParseString_PassesTheProviderToTheUnderlyingType()
    {
        var german = CultureInfo.GetCultureInfo("de-DE");

        Assert.True(ValueParser.TryParseString<Percentage, float>("12,5", german, out var percentage));
        Assert.Equal(12.5f, (float)percentage);
        Assert.False(ValueParser.TryParseString<Percentage, float>("100,5", german, out percentage));
        Assert.Equal(default, percentage);
    }

    [Fact]
    public void TryParseString_WithNull_ReturnsFalse()
    {
        Assert.False(ValueParser.TryParseString<AnyText<Four>, string>(null, null, out var text));
        Assert.Equal(default, text);
        Assert.False(ValueParser.TryParseString<Label, CharSequence>(null, null, out var label));
        Assert.Equal(default, label);
    }

    [Fact]
    public void TryParseString_KeepsTheString()
    {
        var text = new string('a', 4);

        Assert.True(ValueParser.TryParseString<AnyText<Four>, string>(text, null, out var value));
        Assert.Same(text, value.Text);
        Assert.True(ValueParser.TryParseString<Label, CharSequence>(text, null, out var label));
        Assert.Same(text, label.ToString());
    }

    // The type accepts text of any length, so only the parser checks the limit.
    [Fact]
    public void ParsingRefusesTextAboveTheMaximumLength()
    {
        Assert.True(ValueParser.TryParse<AnyText<Four>, string>("abcd".AsSpan(), null, out var value));
        Assert.Equal("abcd", value.Text);
        Assert.False(ValueParser.TryParse<AnyText<Four>, string>("abcde".AsSpan(), null, out value));
        Assert.Equal(default, value);
        Assert.True(ValueParser.TryParseString<AnyText<Four>, string>("abcd", null, out value));
        Assert.Equal("abcd", value.Text);
        Assert.False(ValueParser.TryParseString<AnyText<Four>, string>("abcde", null, out value));
        Assert.Equal(default, value);
    }

    [Fact]
    public void AMaximumLengthOfZeroMeansNoLimit()
    {
        var text = new string('a', 1000);

        Assert.True(ValueParser.TryParse<AnyText<None>, string>(text.AsSpan(), null, out var value));
        Assert.Equal(text, value.Text);
        Assert.True(ValueParser.TryParseString<AnyText<None>, string>(text, null, out value));
        Assert.Same(text, value.Text);
    }

    private interface ILimit
    {
        static abstract int Length { get; }
    }

    private readonly struct Four : ILimit
    {
        public static int Length => 4;
    }

    private readonly struct None : ILimit
    {
        public static int Length => 0;
    }

    private readonly record struct AnyText<TLimit>(string Text) : IValue<AnyText<TLimit>, string>
        where TLimit : ILimit
    {
        public static int MaxSerializedCharLength => TLimit.Length;
        public static bool IsValidValue(string value) => true;
        public static string ConvertTo(AnyText<TLimit> value) => value.Text;
        public static explicit operator AnyText<TLimit>(string value) => new(value);
        public static bool TryFromValue(string value, out AnyText<TLimit> result)
        {
            result = new(value);
            return true;
        }

        public string ToString(string? format, IFormatProvider? formatProvider) => Text;
        public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
            => throw new NotSupportedException();
        public static AnyText<TLimit> Parse(string s, IFormatProvider? provider) => throw new NotSupportedException();
        public static AnyText<TLimit> Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => throw new NotSupportedException();
        public static bool TryParse(string? s, IFormatProvider? provider, out AnyText<TLimit> result) => throw new NotSupportedException();
        public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out AnyText<TLimit> result)
            => throw new NotSupportedException();
    }
}
