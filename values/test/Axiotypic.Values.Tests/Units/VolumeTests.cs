// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values.Units;

public class VolumeTests
{
    // ------------------------------------------------------------------
    //  Parsing
    // ------------------------------------------------------------------

    public static TheoryData<string, double, UnitOfVolume> ParseData => new()
    {
        { "2.5 L", 2.5, UnitOfVolume.Litre },
        { "  -3  mL  ", -3, UnitOfVolume.Millilitre },
        { "1e3 cc", 1000, UnitOfVolume.CubicCentimetre },
        { "7 m3", 7, UnitOfVolume.CubicMetre },
        { "7 m³", 7, UnitOfVolume.CubicMetre },
        { "+4 mm³", 4, UnitOfVolume.CubicMillimetre },
        { "5 μL", 5, UnitOfVolume.Microlitre },
        { "1,250.5 l", 1250.5, UnitOfVolume.Litre },
    };

    [Theory]
    [MemberData(nameof(ParseData))]
    public void Parse_keeps_the_amount_and_the_unit(string value, double amount, UnitOfVolume units)
    {
        Assert.True(Volume.TryParse(value, CultureInfo.InvariantCulture, out var volume));
        Assert.Equal(amount, volume.Amount);
        Assert.Same(units, volume.Units);
        Assert.Equal(volume, Volume.Parse(value, CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("2.5")]
    [InlineData("L")]
    [InlineData(" L")]
    [InlineData("2.5L")]
    [InlineData("2.5 ML")]
    [InlineData("2.5 kg")]
    [InlineData("two L")]
    [InlineData("NaN L")]
    [InlineData("Infinity L")]
    [InlineData("1e305 m3")]
    public void Parse_refuses_anything_else(string? value)
    {
        Assert.False(Volume.TryParse(value, CultureInfo.InvariantCulture, out var volume));
        Assert.Equal(default, volume);
        _ = Assert.Throws<FormatException>(() => Volume.Parse(value, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Parse_without_a_provider_uses_the_current_culture_and_Json_does_not()
    {
        var culture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var volume = Volume.Litre(2.5);

            Assert.Equal("2,5 L", volume.ToString());
            Assert.Equal(volume, Volume.Parse("2,5 L", null));
            Assert.True(Volume.TryParse("2,5 L", out var parsed));
            Assert.Equal(volume, parsed);
            Assert.Equal("\"2.5 L\"", JsonSerializer.Serialize(volume));
            Assert.Equal(volume, JsonSerializer.Deserialize<Volume>("\"2.5 L\""));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    // ------------------------------------------------------------------
    //  JSON
    // ------------------------------------------------------------------

    [Fact]
    public void Json_keeps_the_amount_and_the_unit()
    {
        Volume[] volumes =
        [
            Volume.Litre(0.1),
            Volume.Millilitre(-1.7976931348623157E+300),
            Volume.CubicCentimetre(5E-324),
            Volume.CubicMetre(1d / 3),
            Volume.Litre(0),
        ];

        var read = JsonSerializer.Deserialize<Volume[]>(JsonSerializer.Serialize(volumes))!;

        // Equality compares volumes in different units, so compare the parts as well.
        Assert.Equal(volumes, read);
        Assert.Equal(volumes.Select(static v => (v.Amount, v.Units)), read.Select(static v => (v.Amount, v.Units)));
    }

    [Fact]
    public void Json_keeps_the_default_value_apart_from_zero()
    {
        Assert.Equal("\"\"", JsonSerializer.Serialize(default(Volume)));
        Assert.Null(JsonSerializer.Deserialize<Volume>("\"\"").Units);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("2")]
    [InlineData("\" \"")]
    [InlineData("\"2\"")]
    [InlineData("\"2 kg\"")]
    [InlineData("{\"Amount\":2}")]
    public void Json_refuses_anything_but_a_volume(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Volume>(json));
    }

    // ------------------------------------------------------------------
    //  Factory methods
    // ------------------------------------------------------------------

    [Fact]
    public void CubicMetre_sets_amount_and_units()
    {
        var v = Volume.CubicMetre(2.5);
        Assert.Equal(2.5, v.Amount);
        Assert.Same(UnitOfVolume.CubicMetre, v.Units);
    }

    [Fact]
    public void CubicCentimetre_sets_amount_and_units()
    {
        var v = Volume.CubicCentimetre(100);
        Assert.Equal(100, v.Amount);
        Assert.Same(UnitOfVolume.CubicCentimetre, v.Units);
    }

    [Fact]
    public void Litre_sets_amount_and_units()
    {
        var v = Volume.Litre(3.0);
        Assert.Equal(3.0, v.Amount);
        Assert.Same(UnitOfVolume.Litre, v.Units);
    }

    [Fact]
    public void Millilitre_sets_amount_and_units()
    {
        var v = Volume.Millilitre(500);
        Assert.Equal(500, v.Amount);
        Assert.Same(UnitOfVolume.Millilitre, v.Units);
    }

    // ------------------------------------------------------------------
    //  Equality
    // ------------------------------------------------------------------

    [Fact]
    public void Equal_same_amount_and_unit()
    {
        var a = Volume.Litre(1.5);
        var b = Volume.Litre(1.5);
        Assert.Equal(a, b);
    }

    [Fact]
    public void Not_equal_different_amount()
    {
        var a = Volume.Litre(1.0);
        var b = Volume.Litre(2.0);
        Assert.NotEqual(a, b);
    }

    // ------------------------------------------------------------------
    //  Comparison — same units
    // ------------------------------------------------------------------

    [Fact]
    public void CompareTo_same_units_less()
    {
        var small = Volume.Litre(1);
        var large = Volume.Litre(5);
        Assert.True(small.CompareTo(large) < 0);
    }

    [Fact]
    public void CompareTo_same_units_equal()
    {
        var a = Volume.Litre(3);
        var b = Volume.Litre(3);
        Assert.Equal(0, a.CompareTo(b));
    }

    // ------------------------------------------------------------------
    //  Comparison — cross-unit
    // ------------------------------------------------------------------

    [Fact]
    public void CompareTo_cross_unit_litre_vs_millilitre()
    {
        var litres = Volume.Litre(1);
        var millilitres = Volume.Millilitre(1000);
        Assert.Equal(0, litres.CompareTo(millilitres));
    }

    [Fact]
    public void CompareTo_cross_unit_cubic_metre_vs_litre()
    {
        var cubicMetre = Volume.CubicMetre(1);
        var litres = Volume.Litre(1000);
        Assert.Equal(0, cubicMetre.CompareTo(litres));
    }

    // ------------------------------------------------------------------
    //  Comparison operators
    // ------------------------------------------------------------------

    [Fact]
    public void Operator_less_than()
    {
        var a = Volume.Litre(1);
        var b = Volume.Litre(2);
        Assert.True(a < b);
        Assert.False(b < a);
    }

    [Fact]
    public void Operator_greater_than()
    {
        var a = Volume.Litre(2);
        var b = Volume.Litre(1);
        Assert.True(a > b);
        Assert.False(b > a);
    }

    [Fact]
    public void Operator_less_than_or_equal()
    {
        var a = Volume.Litre(1);
        var b = Volume.Litre(2);
        var c = Volume.Litre(1);
        Assert.True(a <= b);
        Assert.True(a <= c);
    }

    [Fact]
    public void Operator_greater_than_or_equal()
    {
        var a = Volume.Litre(2);
        var b = Volume.Litre(1);
        var c = Volume.Litre(2);
        Assert.True(a >= b);
        Assert.True(a >= c);
    }

    // ------------------------------------------------------------------
    //  ToString
    // ------------------------------------------------------------------

    [Fact]
    public void ToString_default_uses_own_units()
    {
        var v = Volume.Litre(2.5);
        Assert.Equal("2.5 L", v.ToString());
    }

    [Fact]
    public void ToString_with_unit_conversion()
    {
        var v = Volume.Litre(2.5);
        var result = v.ToString(null, null, UnitOfVolume.Millilitre);
        Assert.Equal("2500 mL", result);
    }

    [Fact]
    public void ConvertValueTo_converts_between_units()
    {
        var v = Volume.CubicMetre(1);

        Assert.Equal(1000, v.ConvertValueTo(UnitOfVolume.Litre));
    }

    [Fact]
    public void ConvertValueTo_default_volume_throws_invalid_operation_exception()
    {
        var v = default(Volume);

        _ = Assert.Throws<InvalidOperationException>(() => v.ConvertValueTo(UnitOfVolume.Litre));
    }

    [Fact]
    public void ToString_default_volume_throws_invalid_operation_exception()
    {
        var v = default(Volume);

        _ = Assert.Throws<InvalidOperationException>(() => v.ToString(null, null, UnitOfVolume.Litre));
    }

    [Fact]
    public void ToString_null_unit_throws()
    {
        var v = Volume.Litre(1);
        _ = Assert.Throws<ArgumentNullException>(() => v.ToString(null, null, null!));
    }

    // ------------------------------------------------------------------
    //  Hashing
    // ------------------------------------------------------------------

    [Fact]
    public void GetRepeatableHashCode_same_value_same_hash()
    {
        var a = Volume.Litre(2.5);
        var b = Volume.Litre(2.5);
        Assert.Equal(a.GetRepeatableHashCode(), b.GetRepeatableHashCode());
    }

    [Fact]
    public void GetRepeatableHashCode_different_values_differ()
    {
        var a = Volume.Litre(1);
        var b = Volume.Litre(2);
        Assert.NotEqual(a.GetRepeatableHashCode(), b.GetRepeatableHashCode());
    }

    [Fact]
    public void Equal_cross_unit_litre_and_millilitre_are_equal_and_hash_identically()
    {
        var litre = Volume.Litre(1);
        var millilitre = Volume.Millilitre(1000);
        var cc = Volume.CubicCentimetre(1000);

        Assert.Equal(litre, millilitre);
        Assert.True(litre == millilitre);
        Assert.Equal(litre, cc);
        Assert.Equal(litre.GetHashCode(), millilitre.GetHashCode());
        Assert.Equal(litre.GetRepeatableHashCode(), millilitre.GetRepeatableHashCode());
    }

    [Fact]
    public void Default_volume_ToString_without_target_unit_returns_empty_string()
    {
        var v = default(Volume);
        Assert.Equal(string.Empty, v.ToString());
        Assert.Equal(string.Empty, v.ToString(null, null));
        Assert.Equal(0, v.CompareTo(default));
        Assert.NotEqual(v, Volume.Litre(0));
    }

    [Fact]
    public void Factory_with_NonFinite_or_BaseUnitOverflow_throws_and_NegativeZero_normalizes()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Volume.Litre(double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Volume.Millilitre(double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Volume.Litre(double.PositiveInfinity));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Volume.Litre(double.NegativeInfinity));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Volume.CubicMetre(1e305));

        var negZero = Volume.Litre(-0.0);
        var posZero = Volume.Litre(0.0);
        Assert.Equal(posZero, negZero);
        Assert.Equal(posZero.GetRepeatableHashCode(), negZero.GetRepeatableHashCode());
        Assert.Equal(0UL, BitConverter.DoubleToUInt64Bits(negZero.Amount));
    }
}
