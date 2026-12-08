// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public class NaScalarsNaFloatTextAndConversionTests
{
    private static readonly CultureInfo s_invariant = CultureInfo.InvariantCulture;

    [Theory]
    [InlineData("1.5", "", 1.5)]
    [InlineData("-2.5e3", "", -2500.0)]
    [InlineData(" 42 ", "", 42.0)]
    [InlineData("Infinity", "", double.PositiveInfinity)]
    [InlineData("-Infinity", "", double.NegativeInfinity)]
    [InlineData("1,5", "de-DE", 1.5)]
    [InlineData("1.5", "en-US", 1.5)]
    public void ParseAndTryParse_Number_ReturnValueFromEveryOverload(string text, string cultureName, double expected)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);

        Assert.Equal(expected, (double)NaFloat<double>.Parse(text, culture));
        Assert.Equal(expected, (double)NaFloat<double>.Parse(text.AsSpan(), culture));
        Assert.Equal(expected, (double)NaFloat<double>.Parse(text, NumberStyles.Float, culture));
        Assert.Equal(expected, (double)NaFloat<double>.Parse(text.AsSpan(), NumberStyles.Float, culture));

        Assert.True(NaFloat<double>.TryParse(text, culture, out var fromString));
        Assert.Equal(expected, (double)fromString);
        Assert.True(NaFloat<double>.TryParse(text.AsSpan(), culture, out var fromSpan));
        Assert.Equal(expected, (double)fromSpan);
        Assert.True(NaFloat<double>.TryParse(text, NumberStyles.Float, culture, out var fromStyledString));
        Assert.Equal(expected, (double)fromStyledString);
        Assert.True(NaFloat<double>.TryParse(text.AsSpan(), NumberStyles.Float, culture, out var fromStyledSpan));
        Assert.Equal(expected, (double)fromStyledSpan);
    }

    [Theory]
    [InlineData("NA")]
    [InlineData("na")]
    [InlineData("Na")]
    [InlineData("  NA\t")]
    [InlineData("NaN")]
    public void ParseAndTryParse_NaLabelOrNaN_ReturnNaFromEveryOverload(string text)
    {
        Assert.True(NaFloat<double>.Parse(text, s_invariant).IsNa);
        Assert.True(NaFloat<double>.Parse(text.AsSpan(), s_invariant).IsNa);
        Assert.True(NaFloat<double>.Parse(text, NumberStyles.Float, s_invariant).IsNa);
        Assert.True(NaFloat<double>.Parse(text.AsSpan(), NumberStyles.Float, s_invariant).IsNa);

        Assert.True(NaFloat<double>.TryParse(text, s_invariant, out var fromString));
        Assert.True(fromString.IsNa);
        Assert.True(NaFloat<double>.TryParse(text.AsSpan(), s_invariant, out var fromSpan));
        Assert.True(fromSpan.IsNa);
        Assert.True(NaFloat<double>.TryParse(text, NumberStyles.Float, s_invariant, out var fromStyledString));
        Assert.True(fromStyledString.IsNa);
        Assert.True(NaFloat<double>.TryParse(text.AsSpan(), NumberStyles.Float, s_invariant, out var fromStyledSpan));
        Assert.True(fromStyledSpan.IsNa);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("1.5.2")]
    [InlineData("1,5")]
    public void ParseAndTryParse_InvalidText_ThrowOrReturnFalseWithDefault(string text)
    {
        _ = Assert.Throws<FormatException>(() => NaFloat<double>.Parse(text, NumberStyles.Float, s_invariant));
        _ = Assert.Throws<FormatException>(() => NaFloat<double>.Parse(text.AsSpan(), NumberStyles.Float, s_invariant));

        Assert.False(NaFloat<double>.TryParse(text, NumberStyles.Float, s_invariant, out var fromString));
        Assert.Equal(0.0, (double)fromString);
        Assert.False(NaFloat<double>.TryParse(text.AsSpan(), NumberStyles.Float, s_invariant, out var fromSpan));
        Assert.Equal(0.0, (double)fromSpan);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("1.5.2")]
    public void ParseAndTryParse_InvalidTextWithDefaultStyles_ThrowOrReturnFalseWithDefault(string text)
    {
        _ = Assert.Throws<FormatException>(() => NaFloat<double>.Parse(text, s_invariant));
        _ = Assert.Throws<FormatException>(() => NaFloat<double>.Parse(text.AsSpan(), s_invariant));

        Assert.False(NaFloat<double>.TryParse(text, s_invariant, out var fromString));
        Assert.Equal(0.0, (double)fromString);
        Assert.False(NaFloat<double>.TryParse(text.AsSpan(), s_invariant, out var fromSpan));
        Assert.Equal(0.0, (double)fromSpan);
    }

    [Fact]
    public void Parse_NullString_ThrowsArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>(() => NaFloat<double>.Parse((string)null!, s_invariant));
        _ = Assert.Throws<ArgumentNullException>(
            () => NaFloat<double>.Parse((string)null!, NumberStyles.Float, s_invariant));
    }

    [Fact]
    public void TryParse_NullString_ReturnsFalseWithDefault()
    {
        Assert.False(NaFloat<double>.TryParse((string?)null, s_invariant, out var fromString));
        Assert.Equal(0.0, (double)fromString);
        Assert.False(NaFloat<double>.TryParse((string?)null, NumberStyles.Float, s_invariant, out var fromStyled));
        Assert.Equal(0.0, (double)fromStyled);
    }

    [Theory]
    [InlineData(1.5, "", "", "1.5")]
    [InlineData(1.5, "F2", "", "1.50")]
    [InlineData(1.5, "F2", "de-DE", "1,50")]
    [InlineData(1234.5, "N1", "", "1,234.5")]
    [InlineData(1234.5, "N1", "de-DE", "1.234,5")]
    [InlineData(-0.0, "", "", "-0")]
    [InlineData(double.PositiveInfinity, "", "", "Infinity")]
    [InlineData(0.1, "R", "", "0.1")]
    public void TryFormatAndToString_WithValue_UseTheFormatAndCulture(
        double value,
        string format,
        string cultureName,
        string expected)
    {
        NaFloat<double> x = value;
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
    [InlineData("F2")]
    [InlineData("E3")]
    public void TryFormatAndToString_WithNa_WriteTheNaLabelWhateverTheFormat(string format)
    {
        var na = NaFloat<double>.Na;
        Span<char> exact = stackalloc char[2];
        Span<char> roomy = stackalloc char[8];
        Span<char> tooSmall = stackalloc char[1];

        Assert.Equal("NA", na.ToString(format, CultureInfo.GetCultureInfo("de-DE")));
        Assert.Equal("NA", na.ToString(null, null));
        Assert.Equal("NA", na.ToString());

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
    public void ToString_WithValue_ReturnsTheUnderlyingText()
    {
        Assert.Equal("2", new NaFloat<double>(2.0).ToString());
        Assert.Equal("42", new NaFloat<float>(42f).ToString());
        Assert.Equal("7", new NaFloat<Half>((Half)7f).ToString());
    }

    [Fact]
    public void InterpolatedString_UsesSpanFormatting()
    {
        NaFloat<double> value = 1.5;
        var na = NaFloat<double>.Na;

        Assert.Equal("1.50|NA", string.Create(s_invariant, $"{value:F2}|{na:F2}"));
        Assert.Equal("1,50|NA", string.Create(CultureInfo.GetCultureInfo("de-DE"), $"{value:F2}|{na:F2}"));
    }

    [Fact]
    public void CreateFrom_UnderlyingType_WrapsTheValueIncludingNaNAndInfinity()
    {
        Assert.Equal(1.5, (double)NaScalarsMath.CreateChecked<NaFloat<double>, double>(1.5));
        Assert.Equal(1.5, (double)NaScalarsMath.CreateSaturating<NaFloat<double>, double>(1.5));
        Assert.Equal(1.5, (double)NaScalarsMath.CreateTruncating<NaFloat<double>, double>(1.5));

        Assert.True(NaScalarsMath.CreateChecked<NaFloat<double>, double>(double.NaN).IsNa);
        Assert.True(NaScalarsMath.CreateSaturating<NaFloat<double>, double>(double.NaN).IsNa);
        Assert.True(NaScalarsMath.CreateTruncating<NaFloat<double>, double>(double.NaN).IsNa);

        Assert.Equal(
            double.PositiveInfinity,
            (double)NaScalarsMath.CreateChecked<NaFloat<double>, double>(double.PositiveInfinity));
    }

    [Fact]
    public void CreateFrom_SignedIntegerAndNarrowerFloatingPointTypes_ConvertsTheValue()
    {
        Assert.Equal(42.0, (double)NaScalarsMath.CreateChecked<NaFloat<double>, int>(42));
        Assert.Equal(42.0, (double)NaScalarsMath.CreateSaturating<NaFloat<double>, int>(42));
        Assert.Equal(42.0, (double)NaScalarsMath.CreateTruncating<NaFloat<double>, int>(42));

        Assert.Equal(-42.0, (double)NaScalarsMath.CreateChecked<NaFloat<double>, long>(-42L));
        Assert.Equal(-42.0, (double)NaScalarsMath.CreateSaturating<NaFloat<double>, short>(-42));
        Assert.Equal(-42.0, (double)NaScalarsMath.CreateTruncating<NaFloat<double>, sbyte>(-42));

        Assert.Equal(1.5, (double)NaScalarsMath.CreateChecked<NaFloat<double>, float>(1.5f));
        Assert.Equal(1.5, (double)NaScalarsMath.CreateSaturating<NaFloat<double>, Half>((Half)1.5f));
        Assert.Equal(1.5f, (float)NaScalarsMath.CreateTruncating<NaFloat<float>, double>(1.5));

        Assert.Equal(float.PositiveInfinity, (float)NaScalarsMath.CreateChecked<NaFloat<float>, double>(1e300));
    }

    [Fact]
    public void CreateFrom_NaNOfAnotherType_ReturnsNa()
    {
        Assert.True(NaScalarsMath.CreateChecked<NaFloat<double>, float>(float.NaN).IsNa);
        Assert.True(NaScalarsMath.CreateSaturating<NaFloat<double>, Half>(Half.NaN).IsNa);
        Assert.True(NaScalarsMath.CreateTruncating<NaFloat<double>, float>(float.NaN).IsNa);
        Assert.True(NaScalarsMath.CreateChecked<NaFloat<float>, double>(double.NaN).IsNa);
        Assert.True(NaScalarsMath.CreateSaturating<NaFloat<float>, NaFloat<double>>(NaFloat<double>.Na).IsNa);
        Assert.True(NaScalarsMath.CreateTruncating<NaFloat<Half>, NaInt<long>>(NaInt<long>.Na).IsNa);
    }

    [Fact]
    public void CreateFrom_OtherNaTypes_ConvertsTheValue()
    {
        NaInt<int> fortyTwo = 42;
        NaFloat<float> onePointFive = 1.5f;

        Assert.Equal(42.0, (double)NaScalarsMath.CreateChecked<NaFloat<double>, NaInt<int>>(fortyTwo));
        Assert.Equal(42.0, (double)NaScalarsMath.CreateSaturating<NaFloat<double>, NaInt<int>>(fortyTwo));
        Assert.Equal(42.0, (double)NaScalarsMath.CreateTruncating<NaFloat<double>, NaInt<int>>(fortyTwo));

        Assert.Equal(1.5, (double)NaScalarsMath.CreateChecked<NaFloat<double>, NaFloat<float>>(onePointFive));
        Assert.Equal(1.5, (double)NaScalarsMath.CreateSaturating<NaFloat<double>, NaFloat<float>>(onePointFive));
        Assert.Equal(1.5, (double)NaScalarsMath.CreateTruncating<NaFloat<double>, NaFloat<float>>(onePointFive));
    }

    [Fact]
    public void ConvertTo_UnderlyingType_ReturnsTheUnderlyingValueAndNaNForNa()
    {
        NaFloat<double> value = 1.5;
        var na = NaFloat<double>.Na;

        Assert.Equal(1.5, double.CreateChecked(value));
        Assert.Equal(1.5, double.CreateSaturating(value));
        Assert.Equal(1.5, double.CreateTruncating(value));

        Assert.True(double.IsNaN(double.CreateChecked(na)));
        Assert.True(double.IsNaN(double.CreateSaturating(na)));
        Assert.True(double.IsNaN(double.CreateTruncating(na)));
        Assert.True(float.IsNaN(float.CreateChecked(na)));
        Assert.True(float.IsNaN(float.CreateTruncating(na)));
    }

    [Fact]
    public void ConvertTo_Integer_TruncatesTheFractionAndHandlesOverflowByMode()
    {
        NaFloat<double> value = 42.9;
        NaFloat<double> huge = 1e20;
        NaFloat<double> negative = -5.0;

        Assert.Equal(42, int.CreateChecked(value));
        Assert.Equal(42, int.CreateSaturating(value));
        Assert.Equal(42, int.CreateTruncating(value));
        Assert.Equal(42u, uint.CreateChecked(value));
        Assert.Equal((byte)42, byte.CreateSaturating(value));
        Assert.Equal(42UL, ulong.CreateTruncating(value));
        Assert.Equal(42.5m, decimal.CreateChecked(new NaFloat<double>(42.5)));

        _ = Assert.Throws<OverflowException>(() => int.CreateChecked(huge));
        Assert.Equal(int.MaxValue, int.CreateSaturating(huge));
        _ = Assert.Throws<OverflowException>(() => uint.CreateChecked(negative));
        Assert.Equal(0u, uint.CreateSaturating(negative));
        Assert.Equal(byte.MaxValue, byte.CreateSaturating(huge));
    }

    [Fact]
    public void ConvertNa_ToATypeWithoutNaN_ThrowsCheckedAndIsZeroOtherwise()
    {
        var na = NaFloat<double>.Na;

        _ = Assert.Throws<OverflowException>(() => int.CreateChecked(na));
        Assert.Equal(0, int.CreateSaturating(na));
        Assert.Equal(0, int.CreateTruncating(na));
        _ = Assert.Throws<OverflowException>(() => uint.CreateChecked(na));
        Assert.Equal(0u, uint.CreateSaturating(na));
        Assert.Equal(0u, uint.CreateTruncating(na));
        _ = Assert.Throws<OverflowException>(() => decimal.CreateChecked(na));
        Assert.Equal(0m, decimal.CreateSaturating(na));
    }

    [Fact]
    public void TryConvertFrom_SameNaFloatType_ReturnsTheValueIncludingNa()
    {
        NaFloat<double> value = 1.5;
        var na = NaFloat<double>.Na;

        Assert.True(NaScalarsConvert.FromChecked<NaFloat<double>, NaFloat<double>>(value, out var fromChecked));
        Assert.Equal(1.5, (double)fromChecked);
        Assert.True(NaScalarsConvert.FromSaturating<NaFloat<double>, NaFloat<double>>(value, out var fromSaturating));
        Assert.Equal(1.5, (double)fromSaturating);
        Assert.True(NaScalarsConvert.FromTruncating<NaFloat<double>, NaFloat<double>>(value, out var fromTruncating));
        Assert.Equal(1.5, (double)fromTruncating);

        Assert.True(NaScalarsConvert.FromChecked<NaFloat<double>, NaFloat<double>>(na, out var naChecked));
        Assert.True(naChecked.IsNa);
        Assert.True(NaScalarsConvert.FromSaturating<NaFloat<double>, NaFloat<double>>(na, out var naSaturating));
        Assert.True(naSaturating.IsNa);
        Assert.True(NaScalarsConvert.FromTruncating<NaFloat<double>, NaFloat<double>>(na, out var naTruncating));
        Assert.True(naTruncating.IsNa);
    }

    [Fact]
    public void TryConvertTo_SameNaFloatType_ReturnsTheValueIncludingNa()
    {
        NaFloat<double> value = 1.5;
        var na = NaFloat<double>.Na;

        Assert.True(NaScalarsConvert.ToChecked<NaFloat<double>, NaFloat<double>>(value, out var toChecked));
        Assert.Equal(1.5, (double)toChecked);
        Assert.True(NaScalarsConvert.ToSaturating<NaFloat<double>, NaFloat<double>>(value, out var toSaturating));
        Assert.Equal(1.5, (double)toSaturating);
        Assert.True(NaScalarsConvert.ToTruncating<NaFloat<double>, NaFloat<double>>(value, out var toTruncating));
        Assert.Equal(1.5, (double)toTruncating);

        Assert.True(NaScalarsConvert.ToChecked<NaFloat<double>, NaFloat<double>>(na, out var naChecked));
        Assert.True(naChecked.IsNa);
        Assert.True(NaScalarsConvert.ToSaturating<NaFloat<double>, NaFloat<double>>(na, out var naSaturating));
        Assert.True(naSaturating.IsNa);
        Assert.True(NaScalarsConvert.ToTruncating<NaFloat<double>, NaFloat<double>>(na, out var naTruncating));
        Assert.True(naTruncating.IsNa);
    }

    [Fact]
    public void TryConvertFrom_TypeOnlyTheSourceCanConvert_UsesTheSourceConversion()
    {
        // double cannot convert from Complex, but Complex can convert to double.
        var complex = new Complex(1.5, 0);

        Assert.True(NaScalarsConvert.FromChecked<NaFloat<double>, Complex>(complex, out var fromChecked));
        Assert.Equal(1.5, (double)fromChecked);
        Assert.True(NaScalarsConvert.FromSaturating<NaFloat<double>, Complex>(complex, out var fromSaturating));
        Assert.Equal(1.5, (double)fromSaturating);
        Assert.True(NaScalarsConvert.FromTruncating<NaFloat<double>, Complex>(complex, out var fromTruncating));
        Assert.Equal(1.5, (double)fromTruncating);
    }
}
