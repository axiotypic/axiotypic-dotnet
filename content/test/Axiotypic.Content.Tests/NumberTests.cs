// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.

namespace Axiotypic.Content.Tests;

/// <summary>Floating-point numbers in a table, with a limited number of digits.</summary>
public sealed class NumberTests
{
    [Theory]
    [InlineData(999999.7, "1000000", true)]
    [InlineData(1234567.8, "1234568", true)]
    [InlineData(0.1 + 0.2, "0.3", true)]
    [InlineData(1E+15, "1E+15", false)]
    [InlineData(999999999999999.0, "999999999999999", false)]
    [InlineData(999999999999999.9, "1E+15", true)]
    [InlineData(1.23456789E+15, "1.23457E+15", true)]
    [InlineData(99999.96, "100000", true)]
    [InlineData(123456.4, "123456", true)]
    [InlineData(0.1, "0.1", false)]
    [InlineData(1.0, "1", false)]
    [InlineData(-1234567.8, "-1234568", true)]
    [InlineData(0.0000123456789, "1.23457E-05", true)]
    [InlineData(0.0, "0", false)]
    [InlineData(double.NaN, "NaN", false)]
    [InlineData(double.NegativeInfinity, "-Infinity", false)]
    [InlineData(double.Epsilon, "5E-324", false)]
    [InlineData(double.MaxValue, "1.79769E+308", true)]
    public void ANumberKeepsEachDigitBeforeTheDecimalPoint(double value, string expected, bool lostDigits) =>
        AssertShows(value, 6, expected, lostDigits);

    [Theory]
    [InlineData(9.7, 1, "10", true)]
    [InlineData(0.97, 1, "1", true)]
    [InlineData(double.MaxValue, 4, "1.7976931348623157E+308", false)] // 1.798E+308 would be infinity
    [InlineData(0.1 + 0.2, 16, "0.3", true)]
    [InlineData(0.1 + 0.2, 17, "0.30000000000000004", false)]
    [InlineData(0.1 + 0.2, 100, "0.30000000000000004", false)]
    [InlineData(0.1 + 0.2, null, "0.30000000000000004", false)]
    public void TheCallerChoosesTheDigits(double value, int? digits, string expected, bool lostDigits) =>
        AssertShows(value, digits, expected, lostDigits);

    [Fact]
    public void RoundingASingleCannotTakeItOutsideItsRange()
    {
        AssertShows(float.MaxValue, 4, "3.4028235E+38", false);
        AssertShows(float.MinValue, 4, "-3.4028235E+38", false);
        AssertShows(float.MaxValue, 3, "3.4E+38", true);
    }

    [Fact]
    public void ASmallerTypeShowsItsOwnDigitsAndNotThoseOfADouble()
    {
        AssertShows(0.1f, 6, "0.1", false);
        AssertShows(0.1f, 12, "0.1", false);
        AssertShows(0.12345678f, 6, "0.123457", true);
        AssertShows(100000000f, 6, "100000000", false);
        AssertShows(float.MaxValue, null, "3.4028235E+38", false);
        AssertShows((Half)0.1, 6, "0.1", false);
        AssertShows((Half)0.1234, 2, "0.12", true);
    }

    [Fact]
    public void RandomNumbersAreCloseToTheirTextAndTheNoteIsExact()
    {
        var random = new Random(20261228);
        for (var trial = 0; trial < 100_000; trial++)
        {
            var value = (random.NextDouble() - 0.5) * Math.Pow(10, random.Next(-20, 20));
            var digits = random.Next(1, 12);
            var text = ValueText.Rounded(value, digits, CultureInfo.InvariantCulture, out var lostDigits);
            var shown = double.Parse(text, CultureInfo.InvariantCulture);

            // Half of the last place that may be shown: a significant digit, or the first before the decimal point.
            var place = Math.Floor(Math.Log10(Math.Abs(value))) - digits + 1;
            var tolerance = 0.5 * Math.Pow(10, Math.Abs(value) < 1E15 ? Math.Min(place, 0) : place);
            Assert.True(Math.Abs(shown - value) <= tolerance * (1 + 1E-9), $"{value:R} to {digits} digits gave {text}.");
            Assert.True(lostDigits == (shown != value), $"{value:R} to {digits} digits gave {text}.");
        }
    }

    [Fact]
    public void ANumberInASentenceKeepsItsDigitsBecauseNoNoteCanFollow() =>
        Assert.Equal("0.30000000000000004", ContentOptions.Default.Text($"{0.1 + 0.2}").ToString());

    private static void AssertShows(object value, int? digits, string expected, bool lostDigits)
    {
        var text = InCulture.Run("de-DE", () =>
        {
            var shown = ValueText.Rounded(value, digits, CultureInfo.InvariantCulture, out var lost);
            Assert.Equal(lostDigits, lost);
            return shown;
        });
        Assert.Equal(expected, text);
    }
}
