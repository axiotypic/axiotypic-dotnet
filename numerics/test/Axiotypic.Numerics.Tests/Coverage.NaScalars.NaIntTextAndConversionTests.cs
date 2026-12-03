// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public class NaScalarsNaIntTextAndConversionTests
{
    private static readonly CultureInfo s_invariant = CultureInfo.InvariantCulture;

    [Theory]
    [InlineData("42", 42)]
    [InlineData("-17", -17)]
    [InlineData(" 8 ", 8)]
    [InlineData("2147483646", 2147483646)]
    public void Parse_Number_ReturnsValueFromEveryOverload(string text, int expected)
    {
        Assert.Equal(expected, (int)NaInt<int>.Parse(text, s_invariant));
        Assert.Equal(expected, (int)NaInt<int>.Parse(text.AsSpan(), s_invariant));
        Assert.Equal(expected, (int)NaInt<int>.Parse(text, NumberStyles.Integer, s_invariant));
        Assert.Equal(expected, (int)NaInt<int>.Parse(text.AsSpan(), NumberStyles.Integer, s_invariant));
    }

    [Theory]
    [InlineData("NA")]
    [InlineData("na")]
    [InlineData("Na")]
    [InlineData("  NA\t")]
    public void ParseAndTryParse_NaLabelIgnoringCaseAndWhitespace_ReturnNaFromEveryOverload(string text)
    {
        Assert.True(NaInt<int>.Parse(text, s_invariant).IsNa);
        Assert.True(NaInt<int>.Parse(text.AsSpan(), s_invariant).IsNa);
        Assert.True(NaInt<int>.Parse(text, NumberStyles.Integer, s_invariant).IsNa);
        Assert.True(NaInt<int>.Parse(text.AsSpan(), NumberStyles.Integer, s_invariant).IsNa);

        Assert.True(NaInt<int>.TryParse(text, s_invariant, out var fromString));
        Assert.True(fromString.IsNa);
        Assert.True(NaInt<int>.TryParse(text.AsSpan(), s_invariant, out var fromSpan));
        Assert.True(fromSpan.IsNa);
        Assert.True(NaInt<int>.TryParse(text, NumberStyles.Integer, s_invariant, out var fromStyledString));
        Assert.True(fromStyledString.IsNa);
        Assert.True(NaInt<int>.TryParse(text.AsSpan(), NumberStyles.Integer, s_invariant, out var fromStyledSpan));
        Assert.True(fromStyledSpan.IsNa);
    }

    [Theory]
    [InlineData("(42)", NumberStyles.AllowParentheses, "", -42)]
    [InlineData("FF", NumberStyles.HexNumber, "", 255)]
    [InlineData("1,234", NumberStyles.AllowThousands, "", 1234)]
    [InlineData("1,234", NumberStyles.AllowThousands, "en-US", 1234)]
    [InlineData("1.234", NumberStyles.AllowThousands, "de-DE", 1234)]
    public void ParseAndTryParse_WithStylesAndCulture_HonourBoth(
        string text,
        NumberStyles style,
        string cultureName,
        int expected)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);

        Assert.Equal(expected, (int)NaInt<int>.Parse(text, style, culture));
        Assert.Equal(expected, (int)NaInt<int>.Parse(text.AsSpan(), style, culture));
        Assert.True(NaInt<int>.TryParse(text, style, culture, out var fromString));
        Assert.Equal(expected, (int)fromString);
        Assert.True(NaInt<int>.TryParse(text.AsSpan(), style, culture, out var fromSpan));
        Assert.Equal(expected, (int)fromSpan);
    }

    [Fact]
    public void Parse_GroupSeparatorOfAnotherCulture_ThrowsFormatException()
    {
        var german = CultureInfo.GetCultureInfo("de-DE");

        _ = Assert.Throws<FormatException>(() => NaInt<int>.Parse("1,234", NumberStyles.AllowThousands, german));
        Assert.False(NaInt<int>.TryParse("1,234", NumberStyles.AllowThousands, german, out _));
    }

    [Fact]
    public void Parse_NullString_ThrowsArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>(() => NaInt<int>.Parse((string)null!, s_invariant));
        _ = Assert.Throws<ArgumentNullException>(
            () => NaInt<int>.Parse((string)null!, NumberStyles.Integer, s_invariant));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("4 2")]
    [InlineData("1.5")]
    public void Parse_InvalidText_ThrowsFormatExceptionFromEveryOverload(string text)
    {
        _ = Assert.Throws<FormatException>(() => NaInt<int>.Parse(text, s_invariant));
        _ = Assert.Throws<FormatException>(() => NaInt<int>.Parse(text.AsSpan(), s_invariant));
        _ = Assert.Throws<FormatException>(() => NaInt<int>.Parse(text, NumberStyles.Integer, s_invariant));
        _ = Assert.Throws<FormatException>(() => NaInt<int>.Parse(text.AsSpan(), NumberStyles.Integer, s_invariant));
    }

    [Fact]
    public void Parse_NumberOutsideTheUnderlyingRange_ThrowsOverflowException()
    {
        _ = Assert.Throws<OverflowException>(() => NaInt<int>.Parse("99999999999", s_invariant));
        _ = Assert.Throws<OverflowException>(
            () => NaInt<int>.Parse("99999999999".AsSpan(), NumberStyles.Integer, s_invariant));
        _ = Assert.Throws<OverflowException>(() => NaInt<byte>.Parse("-1", s_invariant));
    }

    [Fact]
    public void Parse_SentinelText_ThrowsArgumentOutOfRangeExceptionFromEveryOverload()
    {
        const string Sentinel = "2147483647";

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => NaInt<int>.Parse(Sentinel.AsSpan(), s_invariant));
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            () => NaInt<int>.Parse(Sentinel, NumberStyles.Integer, s_invariant));
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            () => NaInt<int>.Parse(Sentinel.AsSpan(), NumberStyles.Integer, s_invariant));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => NaInt<byte>.Parse("255", s_invariant));
    }

    [Theory]
    [InlineData("42", true, 42)]
    [InlineData("-17", true, -17)]
    [InlineData("abc", false, 0)]
    [InlineData("", false, 0)]
    [InlineData("2147483647", false, 0)]
    [InlineData("99999999999", false, 0)]
    public void TryParse_EveryOverload_ReturnsValueOrFalseWithDefault(string text, bool expectedSuccess, int expected)
    {
        Assert.Equal(expectedSuccess, NaInt<int>.TryParse(text, s_invariant, out var fromString));
        Assert.Equal(expected, (int)fromString);

        Assert.Equal(expectedSuccess, NaInt<int>.TryParse(text.AsSpan(), s_invariant, out var fromSpan));
        Assert.Equal(expected, (int)fromSpan);

        Assert.Equal(
            expectedSuccess,
            NaInt<int>.TryParse(text, NumberStyles.Integer, s_invariant, out var fromStyledString));
        Assert.Equal(expected, (int)fromStyledString);

        Assert.Equal(
            expectedSuccess,
            NaInt<int>.TryParse(text.AsSpan(), NumberStyles.Integer, s_invariant, out var fromStyledSpan));
        Assert.Equal(expected, (int)fromStyledSpan);
    }

    [Fact]
    public void TryParse_NullString_ReturnsFalseWithDefault()
    {
        Assert.False(NaInt<int>.TryParse((string?)null, s_invariant, out var fromString));
        Assert.Equal(0, (int)fromString);

        Assert.False(NaInt<int>.TryParse((string?)null, NumberStyles.Integer, s_invariant, out var fromStyledString));
        Assert.Equal(0, (int)fromStyledString);
    }

    [Theory]
    [InlineData(12345, "", "", "12345")]
    [InlineData(-42, "", "", "-42")]
    [InlineData(255, "X4", "", "00FF")]
    [InlineData(42, "D5", "", "00042")]
    [InlineData(12345, "N0", "", "12,345")]
    [InlineData(12345, "N0", "de-DE", "12.345")]
    public void TryFormatAndToString_WithValue_UseTheFormatAndCulture(
        int value,
        string format,
        string cultureName,
        string expected)
    {
        NaInt<int> x = value;
        var culture = CultureInfo.GetCultureInfo(cultureName);
        ArgumentNullException.ThrowIfNull(expected);
        Span<char> exact = stackalloc char[expected.Length];
        Span<char> tooSmall = stackalloc char[expected.Length - 1];

        Assert.Equal(expected, x.ToString(format, culture));

        Assert.True(x.TryFormat(exact, out var written, format, culture));
        Assert.Equal(expected.Length, written);
        Assert.Equal(expected, exact.ToString());

        Assert.False(x.TryFormat(tooSmall, out written, format, culture));
        Assert.Equal(0, written);
    }

    [Theory]
    [InlineData("")]
    [InlineData("X4")]
    [InlineData("N2")]
    public void TryFormatAndToString_WithNa_WriteTheNaLabelWhateverTheFormat(string format)
    {
        var na = NaInt<int>.Na;
        Span<char> exact = stackalloc char[2];
        Span<char> roomy = stackalloc char[8];
        Span<char> tooSmall = stackalloc char[1];

        Assert.Equal("NA", na.ToString(format, CultureInfo.GetCultureInfo("de-DE")));
        Assert.Equal("NA", na.ToString(null, null));

        Assert.True(na.TryFormat(exact, out var written, format, s_invariant));
        Assert.Equal(2, written);
        Assert.Equal("NA", exact.ToString());

        Assert.True(na.TryFormat(roomy, out written, format, s_invariant));
        Assert.Equal(2, written);
        Assert.Equal("NA", roomy[..written].ToString());

        Assert.False(na.TryFormat(tooSmall, out written, format, s_invariant));
        Assert.Equal(0, written);
        Assert.False(na.TryFormat([], out written, format, s_invariant));
        Assert.Equal(0, written);
    }

    [Fact]
    public void InterpolatedString_UsesSpanFormatting()
    {
        NaInt<int> value = 42;
        var na = NaInt<int>.Na;

        Assert.Equal("00042|NA", string.Create(s_invariant, $"{value:D5}|{na:D5}"));
    }

    [Theory]
    [InlineData((byte)42)]
    [InlineData((sbyte)42)]
    [InlineData((short)42)]
    [InlineData((ushort)42)]
    [InlineData(42)]
    [InlineData(42u)]
    [InlineData(42L)]
    [InlineData(42UL)]
    public void TextAndConversions_ForEveryUnderlyingType_RoundTrip<T>(T fortyTwo)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        NaInt<T> value = fortyTwo;

        Assert.Equal("42", value.ToString(null, s_invariant));
        Assert.Equal(value, NaInt<T>.Parse("42", s_invariant));
        Assert.True(NaInt<T>.Parse("NA", s_invariant).IsNa);
        Assert.Equal("NA", NaInt<T>.Na.ToString());
        Assert.False(NaInt<T>.TryParse(T.MaxValue.ToString(null, s_invariant), s_invariant, out _));

        Assert.Equal(value, NaScalarsMath.CreateChecked<NaInt<T>, T>(fortyTwo));
        Assert.Equal(value, NaScalarsMath.CreateSaturating<NaInt<T>, T>(fortyTwo));
        Assert.Equal(value, NaScalarsMath.CreateTruncating<NaInt<T>, T>(fortyTwo));
        Assert.Equal(fortyTwo, NaScalarsMath.CreateChecked<T, NaInt<T>>(value));
        Assert.Equal(42L, NaScalarsMath.CreateChecked<long, NaInt<T>>(value));
        Assert.Equal(42UL, NaScalarsMath.CreateChecked<ulong, NaInt<T>>(value));
        Assert.Equal(42.0, NaScalarsMath.CreateSaturating<double, NaInt<T>>(value));
        Assert.Equal(42m, NaScalarsMath.CreateTruncating<decimal, NaInt<T>>(value));

        Assert.Equal(NaInt<T>.MaxValue, NaScalarsMath.CreateSaturating<NaInt<T>, T>(T.MaxValue));
        Assert.Equal(NaInt<T>.MaxValue, NaScalarsMath.CreateTruncating<NaInt<T>, T>(T.MaxValue));
        _ = Assert.Throws<OverflowException>(() => NaScalarsMath.CreateChecked<NaInt<T>, T>(T.MaxValue));
        Assert.True(NaScalarsMath.CreateChecked<NaInt<T>, double>(double.NaN).IsNa);
        Assert.True(NaScalarsMath.CreateSaturating<NaInt<T>, float>(float.NaN).IsNa);
        Assert.True(NaScalarsMath.CreateTruncating<NaInt<T>, Half>(Half.NaN).IsNa);
    }

    [Theory]
    [InlineData((sbyte)42)]
    [InlineData((short)42)]
    [InlineData(42)]
    [InlineData(42L)]
    public void Create_ForSignedUnderlyingTypes_ConvertsFromWiderSignedAndFloatingPointTypes<T>(T fortyTwo)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        NaInt<T> value = fortyTwo;

        Assert.Equal(value, NaScalarsMath.CreateChecked<NaInt<T>, Int128>(42));
        Assert.Equal(value, NaScalarsMath.CreateSaturating<NaInt<T>, float>(42.9f));
        Assert.Equal(value, NaScalarsMath.CreateTruncating<NaInt<T>, double>(42.9));
        Assert.Equal(value, NaScalarsMath.CreateChecked<NaInt<T>, sbyte>(42));

        Assert.Equal(NaInt<T>.MaxValue, NaScalarsMath.CreateSaturating<NaInt<T>, Int128>(Int128.MaxValue));
        Assert.Equal(NaInt<T>.MinValue, NaScalarsMath.CreateSaturating<NaInt<T>, Int128>(Int128.MinValue));
        Assert.Equal(NaInt<T>.MaxValue, NaScalarsMath.CreateSaturating<NaInt<T>, double>(double.PositiveInfinity));
        Assert.Equal(NaInt<T>.MinValue, NaScalarsMath.CreateSaturating<NaInt<T>, double>(double.NegativeInfinity));
        _ = Assert.Throws<OverflowException>(() => NaScalarsMath.CreateChecked<NaInt<T>, Int128>(Int128.MaxValue));
        _ = Assert.Throws<OverflowException>(() => NaScalarsMath.CreateChecked<NaInt<T>, double>(1e30));
    }

    [Fact]
    public void CreateTruncating_ResultOnTheSentinel_ClampsToMaxValue()
    {
        Assert.Equal(NaInt<int>.MaxValue, NaScalarsMath.CreateTruncating<NaInt<int>, long>(int.MaxValue));
        Assert.Equal(NaInt<int>.MaxValue, NaScalarsMath.CreateTruncating<NaInt<int>, long>(0x1_7FFF_FFFFL));
        Assert.Equal(NaInt<sbyte>.MaxValue, NaScalarsMath.CreateTruncating<NaInt<sbyte>, int>(0x17F));
    }

    [Fact]
    public void CreateTruncating_ValueWiderThanTheUnderlyingType_KeepsTheLowBits()
    {
        Assert.Equal(42, (int)NaScalarsMath.CreateTruncating<NaInt<int>, long>(0x1_0000_002AL));
        Assert.Equal((short)0x1234, (short)NaScalarsMath.CreateTruncating<NaInt<short>, int>(0x1_1234));
    }

    [Fact]
    public void TryConvertFrom_SameUnderlyingType_WrapsTheValue()
    {
        Assert.True(NaInt<int>.TryConvertFromChecked(42, out var fromChecked));
        Assert.Equal(42, (int)fromChecked);
        Assert.True(NaInt<int>.TryConvertFromSaturating(42, out var fromSaturating));
        Assert.Equal(42, (int)fromSaturating);
        Assert.True(NaInt<int>.TryConvertFromTruncating(42, out var fromTruncating));
        Assert.Equal(42, (int)fromTruncating);
    }

    [Fact]
    public void TryConvertFrom_NaNOfAnotherType_ReturnsNa()
    {
        Assert.True(NaInt<int>.TryConvertFromChecked(float.NaN, out var fromChecked));
        Assert.True(fromChecked.IsNa);
        Assert.True(NaInt<int>.TryConvertFromSaturating(Half.NaN, out var fromSaturating));
        Assert.True(fromSaturating.IsNa);
        Assert.True(NaInt<int>.TryConvertFromTruncating(new Complex(double.NaN, 0), out var fromTruncating));
        Assert.True(fromTruncating.IsNa);
    }

    [Fact]
    public void TryConvertFrom_TypeOnlyTheSourceCanConvert_UsesTheSourceConversion()
    {
        // int cannot convert from Complex, but Complex can convert to int.
        var complex = new Complex(42, 0);

        Assert.True(NaInt<int>.TryConvertFromChecked(complex, out var fromChecked));
        Assert.Equal(42, (int)fromChecked);
        Assert.True(NaInt<int>.TryConvertFromSaturating(complex, out var fromSaturating));
        Assert.Equal(42, (int)fromSaturating);
        Assert.True(NaInt<int>.TryConvertFromTruncating(complex, out var fromTruncating));
        Assert.Equal(42, (int)fromTruncating);
    }

    [Fact]
    public void TryConvertTo_SameNaIntType_ReturnsTheValueIncludingNa()
    {
        NaInt<int> value = 42;
        var na = NaInt<int>.Na;

        Assert.True(NaInt<int>.TryConvertToChecked<NaInt<int>>(value, out var fromChecked));
        Assert.Equal(value, fromChecked);
        Assert.True(NaInt<int>.TryConvertToSaturating<NaInt<int>>(value, out var fromSaturating));
        Assert.Equal(value, fromSaturating);
        Assert.True(NaInt<int>.TryConvertToTruncating<NaInt<int>>(value, out var fromTruncating));
        Assert.Equal(value, fromTruncating);

        Assert.True(NaInt<int>.TryConvertToChecked<NaInt<int>>(na, out var naChecked));
        Assert.True(naChecked.IsNa);
        Assert.True(NaInt<int>.TryConvertToSaturating<NaInt<int>>(na, out var naSaturating));
        Assert.True(naSaturating.IsNa);
        Assert.True(NaInt<int>.TryConvertToTruncating<NaInt<int>>(na, out var naTruncating));
        Assert.True(naTruncating.IsNa);
    }

    [Fact]
    public void TryConvertTo_UnderlyingType_ReturnsTheUnderlyingValue()
    {
        NaInt<int> value = 42;

        Assert.True(NaInt<int>.TryConvertToChecked<int>(value, out var fromChecked));
        Assert.Equal(42, fromChecked);
        Assert.True(NaInt<int>.TryConvertToSaturating<int>(value, out var fromSaturating));
        Assert.Equal(42, fromSaturating);
        Assert.True(NaInt<int>.TryConvertToTruncating<int>(value, out var fromTruncating));
        Assert.Equal(42, fromTruncating);
    }

    [Fact]
    public void TryConvertTo_OtherTypes_UseEitherConversionDirection()
    {
        NaInt<int> value = 42;
        NaInt<int> negative = -1;

        // int converts itself to an unsigned type; a wider signed type converts from int.
        Assert.True(NaInt<int>.TryConvertToChecked<uint>(value, out var checkedUInt32));
        Assert.Equal(42u, checkedUInt32);
        Assert.True(NaInt<int>.TryConvertToChecked<long>(value, out var checkedInt64));
        Assert.Equal(42L, checkedInt64);
        Assert.True(NaInt<int>.TryConvertToChecked<NaInt<long>>(value, out var checkedNaInt64));
        Assert.Equal(42L, (long)checkedNaInt64);

        Assert.True(NaInt<int>.TryConvertToSaturating<uint>(negative, out var saturatedUInt32));
        Assert.Equal(0u, saturatedUInt32);
        Assert.True(NaInt<int>.TryConvertToSaturating<long>(negative, out var saturatedInt64));
        Assert.Equal(-1L, saturatedInt64);
        Assert.True(NaInt<int>.TryConvertToSaturating<NaFloat<double>>(value, out var saturatedNaFloat));
        Assert.Equal(42.0, (double)saturatedNaFloat);

        Assert.True(NaInt<int>.TryConvertToTruncating<uint>(negative, out var truncatedUInt32));
        Assert.Equal(uint.MaxValue, truncatedUInt32);
        Assert.True(NaInt<int>.TryConvertToTruncating<long>(negative, out var truncatedInt64));
        Assert.Equal(-1L, truncatedInt64);
        Assert.True(NaInt<int>.TryConvertToTruncating<NaInt<short>>(value, out var truncatedNaInt16));
        Assert.Equal((short)42, (short)truncatedNaInt16);

        _ = Assert.Throws<OverflowException>(() => NaInt<int>.TryConvertToChecked<uint>(negative, out _));
    }

    [Fact]
    public void ConvertNa_ToAnotherNaType_StaysNa()
    {
        var na = NaInt<int>.Na;

        Assert.True(NaScalarsMath.CreateChecked<NaInt<long>, NaInt<int>>(na).IsNa);
        Assert.True(NaScalarsMath.CreateSaturating<NaInt<byte>, NaInt<int>>(na).IsNa);
        Assert.True(NaScalarsMath.CreateTruncating<NaInt<ulong>, NaInt<int>>(na).IsNa);
        Assert.True(NaScalarsMath.CreateChecked<NaFloat<float>, NaInt<int>>(na).IsNa);
        Assert.True(NaScalarsMath.CreateSaturating<NaFloat<Half>, NaInt<int>>(na).IsNa);
        Assert.True(NaScalarsMath.CreateTruncating<NaFloat<double>, NaInt<int>>(na).IsNa);
    }

    [Fact]
    public void ConvertNa_ToFloatingPoint_IsNaN()
    {
        var na = NaInt<long>.Na;

        Assert.True(float.IsNaN(float.CreateChecked(na)));
        Assert.True(float.IsNaN(float.CreateSaturating(na)));
        Assert.True(float.IsNaN(float.CreateTruncating(na)));
        Assert.True(Half.IsNaN(Half.CreateChecked(na)));
        Assert.True(Half.IsNaN(Half.CreateSaturating(na)));
        Assert.True(Half.IsNaN(Half.CreateTruncating(na)));
    }

    [Fact]
    public void ConvertNa_ToATypeWithoutNaN_ThrowsCheckedAndIsZeroOtherwise()
    {
        var na = NaInt<int>.Na;

        _ = Assert.Throws<OverflowException>(() => decimal.CreateChecked(na));
        Assert.Equal(0m, decimal.CreateSaturating(na));
        Assert.Equal(0m, decimal.CreateTruncating(na));
        _ = Assert.Throws<OverflowException>(() => byte.CreateChecked(na));
        Assert.Equal((byte)0, byte.CreateSaturating(na));
        Assert.Equal((byte)0, byte.CreateTruncating(na));
        _ = Assert.Throws<OverflowException>(() => long.CreateChecked(na));
        Assert.Equal(0L, long.CreateSaturating(na));
        Assert.Equal(0L, long.CreateTruncating(na));
    }
}
