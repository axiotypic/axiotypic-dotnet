// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.Units;

namespace Axiotypic.Values.Text.Json;

/// <summary>Checks the number rules that the JSON forms of <see cref="Length"/>, <see cref="Mass"/> and
/// <see cref="Volume"/> share.</summary>
public class QuantityJsonTests
{
    [Theory]
    [InlineData("2,5")]
    [InlineData("-2,5")]
    [InlineData("2,,5")]
    [InlineData(",5")]
    [InlineData("2,")]
    [InlineData("2,5e3")]
    [InlineData("1,250")]
    [InlineData("1,250.5")]
    [InlineData("1,234,567")]
    [InlineData("1.250,5")]
    [InlineData("1 250.5")]
    [InlineData("1\u00a0250.5")]
    [InlineData("1\u202f250.5")]
    [InlineData("1'250.5")]
    [InlineData("2..5")]
    [InlineData("2.5.0")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("∞")]
    [InlineData("1e400")]
    [InlineData("-1e400")]
    public void Json_refuses_group_separators_and_nonfinite_numbers(string amount)
    {
        AssertRefused<Length>($"\"{amount} m\"");
        AssertRefused<Mass>($"\"{amount} kg\"");
        AssertRefused<Mass>($"\"{amount}kg\"");
        AssertRefused<Volume>($"\"{amount} L\"");

        // The same text with every character escaped, such as \u002C for a comma.
        AssertRefused<Length>(Escape($"{amount} m"));
        AssertRefused<Mass>(Escape($"{amount} kg"));
        AssertRefused<Mass>(Escape($"{amount}kg"));
        AssertRefused<Volume>(Escape($"{amount} L"));

        static void AssertRefused<T>(string json)
        {
            _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<T>(json));
        }
    }

    [Theory]
    [InlineData("2.5", 2.5)]
    [InlineData("-2.5", -2.5)]
    [InlineData("+2.5", 2.5)]
    [InlineData(".5", 0.5)]
    [InlineData("1250.5", 1250.5)]
    [InlineData("2.5e3", 2500)]
    [InlineData("2.5E+3", 2500)]
    [InlineData("25E-1", 2.5)]
    public void Json_reads_signs_decimal_points_and_exponents(string amount, double expected)
    {
        Assert.Equal(Length.FromMeters(expected), JsonSerializer.Deserialize<Length>($"\"{amount} m\""));
        Assert.Equal(Mass.FromKilograms(expected), JsonSerializer.Deserialize<Mass>($"\"{amount} kg\""));
        Assert.Equal(Mass.FromKilograms(expected), JsonSerializer.Deserialize<Mass>($"\"{amount}kg\""));
        Assert.Equal(Volume.Liter(expected), JsonSerializer.Deserialize<Volume>($"\"{amount} L\""));

        Assert.Equal(Length.FromMeters(expected), JsonSerializer.Deserialize<Length>(Escape($"{amount} m")));
        Assert.Equal(Mass.FromKilograms(expected), JsonSerializer.Deserialize<Mass>(Escape($"{amount} kg")));
        Assert.Equal(Volume.Liter(expected), JsonSerializer.Deserialize<Volume>(Escape($"{amount} L")));
    }

    // The amounts are fixed text, because the writers have used this format since 0.19.0 and must keep it readable.
    [Theory]
    [InlineData("en-US", "0", 0)]
    [InlineData("en-US", "2.5", 2.5)]
    [InlineData("en-US", "-1234567.25", -1234567.25)]
    [InlineData("en-US", "1E-05", 1e-5)]
    [InlineData("en-US", "-1.5E-07", -1.5e-7)]
    [InlineData("en-US", "5E-324", 5e-324)]
    [InlineData("en-US", "1.5E+300", 1.5e300)]
    [InlineData("fr-FR", "0", 0)]
    [InlineData("fr-FR", "2.5", 2.5)]
    [InlineData("fr-FR", "-1234567.25", -1234567.25)]
    [InlineData("fr-FR", "1E-05", 1e-5)]
    [InlineData("fr-FR", "-1.5E-07", -1.5e-7)]
    [InlineData("fr-FR", "5E-324", 5e-324)]
    [InlineData("fr-FR", "1.5E+300", 1.5e300)]
    public void Json_reads_and_writes_the_text_of_earlier_releases(string culture, string amount, double expected)
    {
        RunInCulture(culture, () =>
        {
            AssertRoundTrip($"{amount} mm", Length.FromMillimeters(expected), static length => length.Amount);
            AssertRoundTrip($"{amount}g", Mass.FromGrams(expected), static mass => mass.Amount);
            AssertRoundTrip($"{amount} L", Volume.Liter(expected), static volume => volume.Amount);
        });

        void AssertRoundTrip<T>(string text, T value, Func<T, double> getAmount)
        {
            // The default encoder writes the plus sign of an exponent as \u002B.
            var json = JsonSerializer.Serialize(text);

            Assert.Equal(json, JsonSerializer.Serialize(value));
            Assert.Equal(expected, getAmount(JsonSerializer.Deserialize<T>(json)!));
        }
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("fr-FR")]
    public void Json_reads_and_writes_the_default_volume(string culture)
    {
        RunInCulture(culture, static () =>
        {
            Assert.Equal("\"\"", JsonSerializer.Serialize(default(Volume)));
            Assert.Null(JsonSerializer.Deserialize<Volume>("\"\"").Units);
        });
    }

    [Fact]
    public void Text_in_a_culture_with_a_decimal_comma_is_still_read()
    {
        var french = CultureInfo.GetCultureInfo("fr-FR");

        Assert.True(Length.TryParse("2,5 m", french, out var length));
        Assert.Equal(2.5, length.Meters);
        Assert.True(Mass.TryParse("2,5 kg", NumberStyles.Float, french, out var mass));
        Assert.Equal(2.5, mass.Kilograms);
        Assert.True(Volume.TryParse("2,5 L", french, out var volume));
        Assert.Equal(Volume.Liter(2.5), volume);

        RunInCulture("fr-FR", static () =>
        {
            Assert.True(Length.TryParse("2,5 m", out var length));
            Assert.Equal(2.5, length.Meters);
            Assert.Equal(2.5, Mass.Parse("2,5 kg", CultureInfo.CurrentCulture).Kilograms);
            Assert.True(Volume.TryParse("2,5 L", out var volume));
            Assert.Equal(Volume.Liter(2.5), volume);
        });
    }

    [Fact]
    public void Text_outside_Json_can_still_group_digits()
    {
        RunInCulture("en-US", static () =>
        {
            Assert.True(Length.TryParse("1,250.5 m", out var length));
            Assert.Equal(1250.5, length.Meters);
            Assert.Equal(1250.5, Mass.Parse("1,250.5 kg", CultureInfo.CurrentCulture).Kilograms);
            Assert.True(Volume.TryParse("1,250.5 L", out var volume));
            Assert.Equal(Volume.Liter(1250.5), volume);
        });
    }

    private static string Escape(string text)
    {
        return $"\"{string.Concat(text.Select(static c => $"\\u{(int)c:X4}"))}\"";
    }

    private static void RunInCulture(string name, Action action)
    {
        var culture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }
}
