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
    public void TryParseUnderlying_ForStrings_AgreesWithTheMethodForSpans(string text)
    {
        var expected = ValueParser.TryParseUnderlying<Label, CharSequence>(text.AsSpan(), null, out var fromSpan);

        Assert.Equal(expected, ValueParser.TryParseUnderlying<Label, CharSequence>(text, null, out var fromString));
        Assert.Equal(fromSpan, fromString);

        expected = ValueParser.TryParseUnderlying<Tag, AsciiString>(text.AsSpan(), null, out var tagFromSpan);

        Assert.Equal(expected, ValueParser.TryParseUnderlying<Tag, AsciiString>(text, null, out var tagFromString));
        Assert.Equal(tagFromSpan, tagFromString);
    }

    [Fact]
    public void TryParseUnderlying_PassesTheProviderToTheUnderlyingType()
    {
        var german = CultureInfo.GetCultureInfo("de-DE");

        Assert.True(ValueParser.TryParseUnderlying<Percentage, float>("12,5", german, out var percentage));
        Assert.Equal(12.5f, (float)percentage);
        Assert.False(ValueParser.TryParseUnderlying<Percentage, float>("100,5", german, out percentage));
        Assert.Equal(default, percentage);
    }

    [Fact]
    public void TryParseUnderlying_WithNull_ReturnsFalse()
    {
        Assert.False(ValueParser.TryParseUnderlying<AnyText<Four>, string>(null, null, out var text));
        Assert.Equal(default, text);
        Assert.False(ValueParser.TryParseUnderlying<Label, CharSequence>(null, null, out var label));
        Assert.Equal(default, label);
    }

    [Fact]
    public void TryParseUnderlying_ForStrings_KeepsTheString()
    {
        var text = new string('a', 4);

        Assert.True(ValueParser.TryParseUnderlying<AnyText<Four>, string>(text, null, out var value));
        Assert.Same(text, value.Text);
        Assert.True(ValueParser.TryParseUnderlying<Label, CharSequence>(text, null, out var label));
        Assert.Same(text, label.ToString());
    }

    // Wrappers built with version 0.27.0 or earlier call these methods from their own parsers. The parsers of AnyText throw,
    // so this fails if the methods call them.
    [Theory]
    [InlineData("abcd", true)]
    [InlineData("abcde", false)]
    public void ObsoleteMethodsNeverCallTheParsersOfTheType(string text, bool expected)
    {
#pragma warning disable CS0618 // The test is about the obsolete methods.
        Assert.Equal(expected, ValueParser.TryParse<AnyText<Four>, string>(text.AsSpan(), out var value));
        Assert.Equal(expected ? text : null, value.Text);
        Assert.Equal(expected, ValueParser.TryParse<AnyText<Four>, string>(text.AsSpan(), null, out value));
        Assert.Equal(expected ? text : null, value.Text);
        Assert.Equal(expected, ValueParser.TryParseString<AnyText<Four>, string>(text, null, out value));
        Assert.Equal(expected ? text : null, value.Text);
#pragma warning restore CS0618
    }

    [Fact]
    public void ObsoleteMethodsForUtf8AgreeWithTryParseUnderlying()
    {
        Assert.True(ValueParser.TryParseUnderlying<Tag, AsciiString>("ab"u8, null, out var expected));
        Assert.False(ValueParser.TryParseUnderlying<Tag, AsciiString>(""u8, null, out _));
#pragma warning disable CS0618 // The test is about the obsolete methods.
        Assert.True(ValueParser.TryParse<Tag, AsciiString>("ab"u8, null, out var tag));
        Assert.Equal(expected, tag);
        Assert.Equal(expected, ValueParser.Parse<Tag, AsciiString>("ab"u8, null));
        Assert.False(ValueParser.TryParse<Tag, AsciiString>(""u8, null, out _));
        Assert.Throws<FormatException>(() => ValueParser.Parse<Tag, AsciiString>(""u8, null));
#pragma warning restore CS0618
    }

    // Percentage has no UTF-8 parser, but float has.
    [Fact]
    public void TryParseUnderlying_ReadsUtf8ForATypeWithoutAUtf8Parser()
    {
        Assert.True(ValueParser.TryParseUnderlying<Percentage, float>("25"u8, null, out var percentage));
        Assert.Equal(25f, (float)percentage);
        Assert.False(ValueParser.TryParseUnderlying<Percentage, float>("101"u8, null, out percentage));
        Assert.Equal(default, percentage);
    }

    // EmailAddress declares its own parser, which trims the text.
    [Fact]
    public void ParseAndTryParseUseTheParserOfTheType()
    {
        const string text = " reader@example.org ";
        var expected = EmailAddress.Parse("reader@example.org", null);

        Assert.True(ValueParser.TryParse<EmailAddress>(text, null, out var fromString));
        Assert.Equal(expected, fromString);
        Assert.Equal(expected, ValueParser.Parse<EmailAddress>(text, null));
        Assert.True(ValueParser.TryParse<EmailAddress>(text.AsSpan(), null, out var fromSpan));
        Assert.Equal(expected, fromSpan);
        Assert.Equal(expected, ValueParser.Parse<EmailAddress>(text.AsSpan(), null));
    }

    // The type accepts text of any length, so only the parser checks the limit.
    [Fact]
    public void ParsingRefusesTextAboveTheMaximumLength()
    {
        Assert.True(ValueParser.TryParseUnderlying<AnyText<Four>, string>("abcd".AsSpan(), null, out var value));
        Assert.Equal("abcd", value.Text);
        Assert.False(ValueParser.TryParseUnderlying<AnyText<Four>, string>("abcde".AsSpan(), null, out value));
        Assert.Equal(default, value);
        Assert.True(ValueParser.TryParseUnderlying<AnyText<Four>, string>("abcd", null, out value));
        Assert.Equal("abcd", value.Text);
        Assert.False(ValueParser.TryParseUnderlying<AnyText<Four>, string>("abcde", null, out value));
        Assert.Equal(default, value);
    }

    [Fact]
    public void AMaximumLengthOfZeroMeansNoLimit()
    {
        var text = new string('a', 1000);

        Assert.True(ValueParser.TryParseUnderlying<AnyText<None>, string>(text.AsSpan(), null, out var value));
        Assert.Equal(text, value.Text);
        Assert.True(ValueParser.TryParseUnderlying<AnyText<None>, string>(text, null, out value));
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
