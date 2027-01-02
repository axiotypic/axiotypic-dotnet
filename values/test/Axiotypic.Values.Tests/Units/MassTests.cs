// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

public class MassTests
{
    [Fact]
    public void Initialize()
    {
        var mass = Mass.FromKilograms(2.548);
        Assert.Equal(2548, mass.Amount);
    }

    [Fact]
    public void Equal()
    {
        var mass1 = Mass.FromKilograms(2.548);
        var mass2 = Mass.FromKilograms(2.548);
        Assert.True(mass1.Equals(mass2));
    }

    [Fact]
    public void Equal_2()
    {
        var mass1 = Mass.FromKilograms(2.548);
        var mass2 = Mass.FromGrams(2548);
        Assert.True(mass1.Equals(mass2));
    }

    [Fact]
    public void Equal_obj()
    {
        var mass1 = Mass.FromKilograms(2.548);
        object mass2 = Mass.FromGrams(2548);
        Assert.True(mass1.Equals(mass2));
    }

    [Theory]
    [MemberData(nameof(ParseData))]
    public void TryParse(string value, double massInGrams)
    {
        var expected = Mass.FromGrams(massInGrams);
        Assert.True(Mass.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed));
        Assert.Equal(expected, parsed);
        Assert.True(Mass.TryParse(expected.ToString(CultureInfo.CurrentCulture), out var fromCurrentCulture));
        Assert.Equal(expected, fromCurrentCulture);
    }

    [Theory]
    [InlineData("16oz", 453.59237)]
    [InlineData("1lb", 453.59237)]
    [InlineData("1000mg", 1)]
    public void TryParse_WithSupportedNonDefaultUnits_ShouldConvertToGrams(string value, double massInGrams)
    {
        Assert.True(Mass.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed));

        Assert.Equal(massInGrams, parsed.Grams, 5);
    }

    [Fact]
    public void TryParse_WithCustomFormatProvider_ShouldRespectDecimalSeparator()
    {
        var culture = CultureInfo.GetCultureInfo("fr-FR");

        Assert.True(Mass.TryParse("1,5 kg", NumberStyles.Number, culture, out var parsed));

        Assert.Equal(1500, parsed.Grams);
    }

    [Theory]
    [InlineData("12\0kg")]
    [InlineData("12\0 kg")]
    public void TryParse_rejects_a_null_character_before_the_unit(string value)
    {
        Assert.False(Mass.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var mass));
        Assert.Equal(default, mass);
    }

    [Fact]
    public void Parse_WithInvalidValue_ShouldThrowFormatException()
    {
        const string input = "not-a-mass\r\ncontinued";
        var error = Assert.Throws<FormatException>(() => Mass.Parse(input, CultureInfo.InvariantCulture));
        Assert.DoesNotContain(input, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ToString_WithTargetUnit_ShouldFormatConvertedValue()
    {
        var mass = Mass.FromGrams(1000);

        Assert.Equal("1kg", mass.ToString(null, CultureInfo.InvariantCulture, UnitOfMass.Kilogram));
    }

    [Fact]
    public void ToString_WithNullUnit_ShouldThrowArgumentNullException()
    {
        var mass = Mass.FromGrams(1000);

        _ = Assert.Throws<ArgumentNullException>(() => mass.ToString(null, CultureInfo.InvariantCulture, null!));
    }

    public static TheoryData<string, double> ParseData => new()
    {
        { "48615.256 g", 48615.256 },
        { "48615.256 kg", 48615256 },
        { "-10000 g", -10000 },
        { "-1 kg", -1000 },
        { "48615.256g", 48615.256 },
        { "48615.256kg", 48615256 },
        { "-10000g", -10000 },
        { "-1kg", -1000 }
    };

    [Fact]
    public void NonFinite_is_rejected_NegativeZero_normalizes_and_TryParse_handles_signs_exponents_and_spaces()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>("g", () => Mass.FromGrams(double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>("kg", () => Mass.FromKilograms(double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Mass.FromGrams(double.PositiveInfinity));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Mass.FromGrams(double.NegativeInfinity));
        var overflow = Assert.Throws<ArgumentOutOfRangeException>("kg", () => Mass.FromKilograms(1e308));
        Assert.Equal(1e308, overflow.ActualValue);
        Assert.False(Mass.TryParse("NaN g", NumberStyles.Float, CultureInfo.InvariantCulture, out _));
        Assert.False(Mass.TryParse("Infinity g", NumberStyles.Float, CultureInfo.InvariantCulture, out _));
        Assert.False(Mass.TryParse("-Infinity g", NumberStyles.Float, CultureInfo.InvariantCulture, out _));
        Assert.False(Mass.TryParse("1e308 kg", NumberStyles.Float, CultureInfo.InvariantCulture, out _));

        Assert.True(Mass.TryParse("+5 g", NumberStyles.Number, CultureInfo.InvariantCulture, out var plusMass));
        Assert.Equal(5, plusMass.Grams);

        Assert.True(Mass.TryParse("1.5e3 g", NumberStyles.Float, CultureInfo.InvariantCulture, out var expMass));
        Assert.Equal(1500, expMass.Grams);

        Assert.True(Mass.TryParse("1 500,5 g", NumberStyles.Number, CultureInfo.GetCultureInfo("fr-FR"), out var frMass));
        Assert.Equal(1500.5, frMass.Grams);

        var negZero = Mass.FromGrams(-0.0);
        var posZero = Mass.FromGrams(0.0);
        Assert.Equal(posZero, negZero);
        Assert.Equal(posZero.GetRepeatableHashCode(), negZero.GetRepeatableHashCode());
        Assert.Equal(0xd5c06cb76d3efa92UL, Mass.FromKilograms(2.5).GetRepeatableHashCode());
        Assert.Equal(0UL, BitConverter.DoubleToUInt64Bits(negZero.Amount));
    }
}
