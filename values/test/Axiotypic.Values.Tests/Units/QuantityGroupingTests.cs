// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

/// <summary>Checks where <see cref="Length"/>, <see cref="Mass"/> and <see cref="Volume"/> let text group digits.</summary>
public class QuantityGroupingTests
{
    [Theory]
    [InlineData("", "2,5")]
    [InlineData("", "-2,5")]
    [InlineData("", "1,,2,5")]
    [InlineData("", "12,50")]
    [InlineData("", "2,")]
    [InlineData("", "2,5e3")]
    [InlineData("", "1250,000")]
    [InlineData("", "1,250,")]
    [InlineData("", "1,2345.5")]
    [InlineData("", "0,125")] // a grouped number does not start with a zero
    [InlineData("en-US", "2,5")]
    [InlineData("en-US", "1,,2,5")]
    [InlineData("de-DE", "2.5")]
    [InlineData("de-DE", "1..2.5")]
    [InlineData("de-DE", "12.50")]
    [InlineData("de-DE", "1.25,5")]
    [InlineData("fr-FR", "2 5")]
    [InlineData("fr-FR", "12\u00A050")]
    [InlineData("fr-FR", "12\u202F50")]
    [InlineData("hi-IN", "1,234,567")]
    [InlineData("hi-IN", "2,5")]
    public void Separators_in_other_places_are_refused(string culture, string amount)
    {
        var provider = CultureInfo.GetCultureInfo(culture);

        Assert.False(Length.TryParse($"{amount} m", provider, out var length));
        Assert.Equal(default, length);
        Assert.False(Mass.TryParse($"{amount} kg", NumberStyles.Number | NumberStyles.AllowExponent, provider, out var mass));
        Assert.Equal(default, mass);
        Assert.False(Mass.TryParse($"{amount}kg", NumberStyles.Any, provider, out _));
        Assert.False(Volume.TryParse($"{amount} L", provider, out var volume));
        Assert.Equal(default, volume);
        _ = Assert.Throws<FormatException>(() => Volume.Parse($"{amount} L", provider));

        InCulture(culture, () =>
        {
            Assert.False(Length.TryParse($"{amount} m", out _));
            Assert.False(Mass.TryParse($"{amount} kg", out _));
            Assert.False(Volume.TryParse($"{amount} L", out _));
            _ = Assert.Throws<FormatException>(() => Mass.Parse($"{amount} kg", CultureInfo.CurrentCulture));
        });
    }

    [Theory]
    [InlineData("", "1,250.5", 1250.5)]
    [InlineData("", "-1,234,567.5", -1234567.5)]
    [InlineData("", "1,250e3", 1250000)]
    [InlineData("", "2,500", 2500)] // also how someone might write 2.5 to three decimal places
    [InlineData("", "0.125", 0.125)]
    [InlineData("", ".5", 0.5)]
    [InlineData("en-US", "1,250.5", 1250.5)]
    [InlineData("de-DE", "1.250,5", 1250.5)]
    [InlineData("de-DE", "2,5", 2.5)]
    [InlineData("fr-FR", "1 250,5", 1250.5)]
    [InlineData("fr-FR", "1\u00A0250,5", 1250.5)]
    [InlineData("fr-FR", "1\u202F250,5", 1250.5)]
    [InlineData("fr-FR", "2,5", 2.5)]
    [InlineData("hi-IN", "12,34,567.5", 1234567.5)]
    public void Usual_separators_are_read(string culture, string amount, double expected)
    {
        var provider = CultureInfo.GetCultureInfo(culture);

        Assert.True(Length.TryParse($"{amount} m", provider, out var length));
        Assert.Equal(Length.FromMeters(expected), length);
        Assert.True(Mass.TryParse($"{amount} kg", NumberStyles.Number | NumberStyles.AllowExponent, provider, out var mass));
        Assert.Equal(Mass.FromKilograms(expected), mass);
        Assert.True(Mass.TryParse($"{amount}kg", NumberStyles.Any, provider, out mass));
        Assert.Equal(Mass.FromKilograms(expected), mass);
        Assert.Equal(Volume.Liter(expected), Volume.Parse($"{amount} L", provider));

        InCulture(culture, () =>
        {
            Assert.True(Length.TryParse($"{amount} m", out var currentLength));
            Assert.Equal(Length.FromMeters(expected), currentLength);
            Assert.Equal(Mass.FromKilograms(expected), Mass.Parse($"{amount} kg", CultureInfo.CurrentCulture));
            Assert.True(Volume.TryParse($"{amount} L", out var currentVolume));
            Assert.Equal(Volume.Liter(expected), currentVolume);
        });
    }

    [Fact]
    public void Text_in_the_N_format_is_read_in_every_culture()
    {
        double[] amounts = [1234567.25, -1234567.25, 999, -0.5];
        var failures = new List<string>();

        foreach (var culture in CultureInfo.GetCultures(CultureTypes.AllCultures))
        {
            foreach (var amount in amounts)
            {
                // .NET itself cannot read a minus sign after the number with this style, or 1,234,567,25 in a culture
                // that has a comma for both separators.
                var text = amount.ToString("N2", culture);
                const NumberStyles style = NumberStyles.Float | NumberStyles.AllowThousands;

                if (double.TryParse(text, style, culture, out var number) && number == amount
                    && (!Volume.TryParse($"{text} L", culture, out var volume) || volume != Volume.Liter(amount)))
                {
                    failures.Add($"{text} for '{culture.Name}'");
                }
            }
        }

        Assert.Empty(failures);
    }

    [Fact]
    public void Mass_does_not_group_digits_with_the_separator_for_currency()
    {
        // .NET reads both pairs of separators if the style allows a currency symbol.
        var format = new NumberFormatInfo
        {
            NumberDecimalSeparator = ",",
            NumberGroupSeparator = " ",
            CurrencyDecimalSeparator = ",",
            CurrencyGroupSeparator = ".",
            CurrencySymbol = "$",
        };

        Assert.True(Mass.TryParse("1 250,5 kg", NumberStyles.Any, format, out var mass));
        Assert.Equal(Mass.FromKilograms(1250.5), mass);
        Assert.True(Mass.TryParse("$2,5 kg", NumberStyles.Any, format, out mass));
        Assert.Equal(Mass.FromKilograms(2.5), mass);

        foreach (var amount in new[] { "2.5", "1.250", "1.250 5", "1 250.5", "2 5" })
        {
            Assert.True(double.TryParse(amount, NumberStyles.Any, format, out _), amount);
            Assert.False(Mass.TryParse($"{amount} kg", NumberStyles.Any, format, out mass), amount);
            Assert.Equal(default, mass);
        }
    }

    [Fact]
    public void Mass_reads_an_exponent_that_could_be_a_separator_for_currency()
    {
        // With a currency symbol in the style, .NET reads 1E2 as the digits 1 and 2.
        var format = new NumberFormatInfo { CurrencyGroupSeparator = "E" };
        Assert.Equal(12, double.Parse("1E2", NumberStyles.Any, format));

        Assert.True(Mass.TryParse("1E2 kg", NumberStyles.Any, format, out var mass));
        Assert.Equal(Mass.FromKilograms(100), mass);
        Assert.True(Mass.TryParse("1,250E2 kg", NumberStyles.Any, format, out mass));
        Assert.Equal(Mass.FromKilograms(125000), mass);

        // These are finite only if the E is a separator.
        Assert.False(Mass.TryParse("1E400 kg", NumberStyles.Any, format, out _));
        Assert.False(Mass.TryParse("1,250E400 kg", NumberStyles.Any, format, out _));
    }

    [Fact]
    public void Mass_checks_a_separator_that_is_also_the_decimal_separator()
    {
        var format = new NumberFormatInfo { NumberDecimalSeparator = ",", NumberGroupSeparator = "," };

        // Without a decimal point in the style, .NET reads the comma as a group separator.
        Assert.True(Mass.TryParse("1,250 kg", NumberStyles.AllowThousands | NumberStyles.AllowTrailingWhite, format, out var mass));
        Assert.Equal(Mass.FromKilograms(1250), mass);
        Assert.False(Mass.TryParse("2,5 kg", NumberStyles.AllowThousands | NumberStyles.AllowTrailingWhite, format, out _));
        Assert.True(Mass.TryParse("2,5 kg", NumberStyles.Number, format, out mass));
        Assert.Equal(Mass.FromKilograms(2.5), mass);
    }

    [Theory]
    [InlineData("")]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    [InlineData("hi-IN")]
    [InlineData("sv-SE")] // .NET reads a hyphen for its minus sign, U+2212
    public void Mass_reads_every_pattern_for_a_negative_number(string culture)
    {
        const NumberStyles style = NumberStyles.Number | NumberStyles.AllowParentheses;
        var format = (NumberFormatInfo)CultureInfo.GetCultureInfo(culture).NumberFormat.Clone();

        for (var pattern = 0; pattern <= 4; pattern++)
        {
            format.NumberNegativePattern = pattern;

            foreach (var amount in new[] { -5d, -1250, -1234567 })
            {
                foreach (var numberFormat in new[] { "N0", "N2" })
                {
                    var text = amount.ToString(numberFormat, format);

                    foreach (var typed in new[] { text, text.Replace(format.NegativeSign, "-", StringComparison.Ordinal) })
                    {
                        Assert.True(Mass.TryParse($"{typed} kg", style, format, out var mass), typed);
                        Assert.Equal(Mass.FromKilograms(amount), mass);
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData("12 50 -")]
    [InlineData("1 250  5 -")]
    [InlineData("1 250 ,5")]
    [InlineData("1 250 e1")]
    [InlineData("1 250\u202F-")] // .NET allows only an ordinary space before a sign
    public void Mass_refuses_a_space_in_other_places_before_the_end(string amount)
    {
        const NumberStyles style = NumberStyles.Number | NumberStyles.AllowExponent;
        var format = CultureInfo.GetCultureInfo("fr-FR");

        Assert.True(double.TryParse(amount, style, format, out _));
        Assert.False(Mass.TryParse($"{amount} kg", style, format, out _));
    }

    [Fact]
    public void Mass_reads_a_sign_only_where_the_style_allows_one()
    {
        // Without a leading sign in the style, .NET reads the 1 as a digit.
        var format = new NumberFormatInfo { PositiveSign = "1", NegativeSign = "2" };

        foreach (var digit in new[] { 1, 2 })
        {
            Assert.True(Mass.TryParse($"{digit} kg", NumberStyles.AllowThousands, format, out var mass));
            Assert.Equal(Mass.FromKilograms(digit), mass);
            Assert.True(Mass.TryParse($"{digit},250 kg", NumberStyles.AllowThousands, format, out mass));
            Assert.Equal(Mass.FromKilograms((digit * 1000) + 250), mass);
            Assert.False(Mass.TryParse($"{digit},2 kg", NumberStyles.AllowThousands, format, out _));
        }
    }

    private static void InCulture(string name, Action check)
    {
        var previous = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
            check();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
