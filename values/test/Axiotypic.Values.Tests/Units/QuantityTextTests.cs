// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

public class QuantityTextTests
{
    [Theory]
    [InlineData("", "1,250.5", "1250.5")]
    [InlineData("en-US", "1,250.5", "1250.5")]
    [InlineData("de-DE", "1.250,5", "1250,5")]
    [InlineData("fr-FR", "1\u202F250,5", "1250,5")]
    public void Spans_are_read_and_written_in_the_culture_of_the_provider(string culture, string input, string output)
    {
        var provider = CultureInfo.GetCultureInfo(culture);

        var length = Length.Parse($"  {input} mm ".AsSpan(), provider);
        Assert.Equal(Length.FromMillimeters(1250.5), length);
        AssertText($"{output} mm", length, null, provider);

        var mass = Mass.Parse($"  {input}g ".AsSpan(), provider);
        Assert.Equal(Mass.FromGrams(1250.5), mass);
        AssertText($"{output}g", mass, null, provider);
        Assert.True(Mass.TryParse($"{input} kg".AsSpan(), NumberStyles.Number, provider, out var kilograms));
        Assert.Equal(Mass.FromKilograms(1250.5), kilograms);

        var volume = Volume.Parse($"  {input} L ".AsSpan(), provider);
        Assert.Equal(Volume.FromLiters(1250.5), volume);
        Assert.Same(UnitOfVolume.Liter, volume.Units);
        AssertText($"{output} L", volume, null, provider);
    }

#pragma warning disable CA1305 // This checks the overloads that take no culture.
    [Fact]
    public void Without_a_provider_the_current_culture_is_used()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            AssertCurrentCulture(Length.FromMillimeters(2.5), "2,5 mm", "2,500 mm", Length.Parse("2,5 mm"),
                Length.Parse("2,5 mm".AsSpan()), static value => (value.ToString(), value.ToString("F3")));
            AssertCurrentCulture(Mass.FromGrams(2.5), "2,5g", "2,500g", Mass.Parse("2,5g"),
                Mass.Parse("2,5g".AsSpan()), static value => (value.ToString(), value.ToString("F3")));
            AssertCurrentCulture(Volume.FromLiters(2.5), "2,5 L", "2,500 L", Volume.Parse("2,5 L"),
                Volume.Parse("2,5 L".AsSpan()), static value => (value.ToString(), value.ToString("F3")));

            Assert.True(Length.TryParse("2,5 mm".AsSpan(), out var length));
            Assert.Equal(Length.FromMillimeters(2.5), length);
            Assert.True(Mass.TryParse("2,5g".AsSpan(), out var mass));
            Assert.Equal(Mass.FromGrams(2.5), mass);
            Assert.True(Volume.TryParse("2,5 L".AsSpan(), out var volume));
            Assert.Equal(Volume.FromLiters(2.5), volume);

            Span<char> buffer = stackalloc char[16];
            Assert.True(length.TryFormat(buffer, out var written));
            Assert.Equal("2,5 mm", buffer[..written]);
            Assert.True(mass.TryFormat(buffer, out written));
            Assert.Equal("2,5g", buffer[..written]);
            Assert.True(volume.TryFormat(buffer, out written));
            Assert.Equal("2,5 L", buffer[..written]);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        static void AssertCurrentCulture<T>(
            T expected, string text, string formatted, T fromString, T fromSpan, Func<T, (string Default, string Format)> format)
        {
            Assert.Equal(expected, fromString);
            Assert.Equal(expected, fromSpan);
            Assert.Equal((text, formatted), format(expected));
        }
    }
#pragma warning restore CA1305

    // The units of all three types are tried with every amount.
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("two")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("∞")]
    [InlineData("1e309")]
    [InlineData("1,2")]
    [InlineData("1\0")]
    public void Malformed_and_nonfinite_amounts_are_refused(string amount)
    {
        AssertRefused<Length>($"{amount} mm");
        AssertRefused<Mass>($"{amount} g");
        AssertRefused<Mass>($"{amount}g");
        AssertRefused<Volume>($"{amount} L");
    }

    [Fact]
    public void Amounts_that_are_too_large_in_the_stored_unit_are_refused()
    {
        AssertRefused<Length>("1e305 km");
        AssertRefused<Mass>("1e306 kg");
        AssertRefused<Volume>("1e305 L");
    }

    [Fact]
    public void A_format_gives_the_same_text_from_every_member()
    {
        var provider = CultureInfo.GetCultureInfo("de-DE");
        AssertText("1.234,50 mm", Length.FromMillimeters(1234.5), "N2", provider);
        AssertText("1.234,50g", Mass.FromGrams(1234.5), "N2", provider);
        AssertText("1.234,50 mL", Volume.FromMilliliters(1234.5), "N2", provider);
        AssertText("-2,5 mm", Length.FromMillimeters(-2.5), "", provider);

        AssertInvalidFormat(Length.FromMillimeters(1));
        AssertInvalidFormat(Mass.FromGrams(1));
        AssertInvalidFormat(Volume.FromLiters(1));

        static void AssertInvalidFormat<T>(T value) where T : ISpanFormattable
        {
            _ = Assert.Throws<FormatException>(() => value.ToString("Y", CultureInfo.InvariantCulture));
            _ = Assert.Throws<FormatException>(() => value.TryFormat(new char[32], out _, "Y", CultureInfo.InvariantCulture));
        }
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(-1.0 / 3)]
    [InlineData(1e-300)]
    [InlineData(1.2345678901234567e+300)]
    public void Text_reads_back_as_an_equal_value(double amount)
    {
        AssertRoundTrip(Length.FromMillimeters(amount));
        AssertRoundTrip(Mass.FromGrams(amount));
        AssertRoundTrip(Volume.FromMicroliters(amount));

        static void AssertRoundTrip<T>(T value) where T : ISpanFormattable, ISpanParsable<T>
        {
            foreach (var culture in new[] { "", "de-DE", "fr-FR" })
            {
                var provider = CultureInfo.GetCultureInfo(culture);
                var buffer = new char[64];
                Assert.True(value.TryFormat(buffer, out var written, default, provider));
                Assert.Equal(value, T.Parse(buffer.AsSpan(0, written), provider));
            }
        }
    }

    [Fact]
    public void The_default_volume_writes_nothing_and_cannot_be_read_back()
    {
        Assert.True(default(Volume).TryFormat([], out var written, "F2", CultureInfo.InvariantCulture));
        Assert.Equal(0, written);
        Assert.Equal("", default(Volume).ToString("F2", CultureInfo.InvariantCulture));
        Assert.Equal("", default(Volume).ToString(CultureInfo.InvariantCulture));
        AssertRefused<Volume>("");
    }

    [Fact]
    public void A_unit_code_ignores_the_format_and_provider()
    {
        var code = UnitCode.Parse("mg/dL".AsSpan(), CultureInfo.GetCultureInfo("fr-FR"));
        Assert.Equal("mg/dL", code.Text);
        AssertText("mg/dL", code, "anything", CultureInfo.GetCultureInfo("fr-FR"));
        AssertText("", default(UnitCode), null, CultureInfo.InvariantCulture);

        foreach (var text in new[] { "", " m", "m ", "m s", "m\0", "µm" })
        {
            AssertRefused<UnitCode>(text);
        }
    }

    [Fact]
    public void A_unit_of_volume_can_be_parsed_from_a_span()
    {
        Assert.Same(UnitOfVolume.Milliliter, UnitOfVolume.Parse(" mL ".AsSpan()));
        _ = Assert.Throws<FormatException>(() => UnitOfVolume.Parse("ML".AsSpan()));
        _ = Assert.Throws<FormatException>(() => UnitOfVolume.Parse([]));
    }

    private static void AssertText<T>(string expected, T value, string? format, IFormatProvider provider)
        where T : ISpanFormattable
    {
        Assert.Equal(expected, value.ToString(format, provider));
        for (var length = 0; length <= expected.Length + 1; length++)
        {
            var buffer = new char[length];
            var fits = length >= expected.Length;
            Assert.Equal(fits, value.TryFormat(buffer, out var written, format, provider));
            Assert.Equal(fits ? expected : "", new string(buffer, 0, written));
        }
    }

    private static void AssertRefused<T>(string text) where T : struct, ISpanParsable<T>
    {
        var provider = CultureInfo.InvariantCulture;
        Assert.False(TryParseString<T>(text, out var result));
        Assert.Equal(default, result);
        Assert.False(T.TryParse(text.AsSpan(), provider, out result));
        Assert.Equal(default, result);
        _ = Assert.Throws<FormatException>(() => ParseString<T>(text));
        _ = Assert.Throws<FormatException>(() => T.Parse(text.AsSpan(), provider));
    }

    // With ISpanParsable as the constraint, C# would convert the string to a span.
    private static bool TryParseString<T>(string text, out T result) where T : struct, IParsable<T>
    {
        return T.TryParse(text, CultureInfo.InvariantCulture, out result);
    }

    private static T ParseString<T>(string text) where T : IParsable<T>
    {
        return T.Parse(text, CultureInfo.InvariantCulture);
    }
}
