// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

public class LengthTests
{
    [Fact]
    public void Initialize_mm()
    {
        var length = Length.FromMillimeters(100.256);
        Assert.Equal(100.256, length.Amount);
        Assert.Equal(100.256, length.Millimeters);
        Assert.Equal(10.0256, length.Centimeters);
    }

    [Fact]
    public void Initialize_cm()
    {
        var length = Length.FromCentimeters(100.256);
        Assert.Equal(100.256, length.Centimeters);
    }

    [Fact]
    public void Equal()
    {
        var length1 = Length.FromCentimeters(100.256);
        var length2 = Length.FromCentimeters(100.256);
        Assert.True(length1.Equals(length2));
    }

    [Fact]
    public void Equal_2()
    {
        var length1 = Length.FromCentimeters(100.256);
        var length2 = Length.FromMeters(1.00256);
        Assert.True(length1.Equals(length2));
    }

    [Fact]
    public void Equal_obj()
    {
        var length1 = Length.FromCentimeters(100.256);
        object length2 = Length.FromMeters(1.00256);
        Assert.True(length1.Equals(length2));
    }

    [Fact]
    public void ToString_default()
    {
        var length = Length.FromCentimeters(100.256);
        Assert.Equal("1002.56 mm", length.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ToString_invariant()
    {
        var length = Length.FromCentimeters(100.256);
        var output = length.ToStringInvariant();
        Assert.Equal("1002.56 mm", output);
    }

    [Fact]
    public void ToString_convert_m()
    {
        var length = Length.FromCentimeters(100.256);
        var output = length.ToString(UnitOfLength.Meter);
        Assert.Equal($"{1.00256} m", output);
    }

    [Fact]
    public void ToString_convert_km()
    {
        var length = Length.FromCentimeters(100.256);
        var output = length.ToString(UnitOfLength.Kilometer);
        Assert.Equal($"{0.00100256} km", output);
    }

    [Theory]
    [MemberData(nameof(ParseData))]
    public void TryParse(string value, double lengthInCm)
    {
        var expected = Length.FromCentimeters(lengthInCm);
        Assert.True(Length.TryParse(value, CultureInfo.InvariantCulture, out var parsed));
        Assert.Equal(expected, parsed);
    }

    public static TheoryData<string, double> ParseData => new()
    {
        { "48615.256 cm", 48615.256 },
        { "48615.256 m", 4861525.6 },
        { "-10000 mm", -1000.0 },
        { "-1 mm", -0.1 }
    };

    [Fact]
    public void TryParse_rejects_a_null_character_before_the_unit()
    {
        Assert.False(Length.TryParse("12\0 mm", CultureInfo.InvariantCulture, out var length));
        Assert.Equal(default, length);
    }

    [Fact]
    public void ToString_And_TryParse_And_Json_RoundTrip_UnderCommaDecimalCulture()
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var expected = Length.FromMillimeters(1.5);

            var formatted = expected.ToString(CultureInfo.CurrentCulture);
            Assert.Equal("1,5 mm", formatted);
            Assert.True(Length.TryParse(formatted, out var parsed));
            Assert.Equal(expected, parsed);

            var json = System.Text.Json.JsonSerializer.Serialize(expected);
            Assert.Equal("\"1.5 mm\"", json);
            var deserialized = System.Text.Json.JsonSerializer.Deserialize<Length>(json);
            Assert.Equal(expected, deserialized);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    [Fact]
    public void NonFinite_is_rejected_and_NegativeZero_normalizes_hash_and_bits()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>("mm", () => Length.FromMillimeters(double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>("cm", () => Length.FromCentimeters(double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>("m", () => Length.FromMeters(double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Length.FromMillimeters(double.PositiveInfinity));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Length.FromMillimeters(double.NegativeInfinity));
        var overflow = Assert.Throws<ArgumentOutOfRangeException>("m", () => Length.FromMeters(1e308));
        Assert.Equal(1e308, overflow.ActualValue);
        Assert.False(Length.TryParse("NaN mm", CultureInfo.InvariantCulture, out _));
        Assert.False(Length.TryParse("Infinity mm", CultureInfo.InvariantCulture, out _));
        Assert.False(Length.TryParse("-Infinity mm", CultureInfo.InvariantCulture, out _));
        Assert.False(Length.TryParse("1e308 km", CultureInfo.InvariantCulture, out _));
        Assert.True(Length.TryParse("1 500,5 mm", CultureInfo.GetCultureInfo("fr-FR"), out var frLength));
        Assert.Equal(1500.5, frLength.Millimeters);

        var negZero = Length.FromMillimeters(-0.0);
        var posZero = Length.FromMillimeters(0.0);
        Assert.Equal(posZero, negZero);
        Assert.Equal(posZero.GetRepeatableHashCode(), negZero.GetRepeatableHashCode());
        Assert.Equal(0UL, BitConverter.DoubleToUInt64Bits(negZero.Amount));
    }

    // The hash that 0.20.0 gave. It can be stored, so it must not change.
    [Fact]
    public void Repeatable_hash_does_not_change_between_releases()
    {
        Assert.Equal(0x5433d3482a85b9d8UL, Length.FromCentimeters(37.5).GetRepeatableHashCode());
    }
}
