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
        { "2.5 L", 2.5, UnitOfVolume.Liter },
        { "  -3  mL  ", -3, UnitOfVolume.Milliliter },
        { "1e3 cc", 1000, UnitOfVolume.CubicCentimeter },
        { "7 m3", 7, UnitOfVolume.CubicMeter },
        { "7 m³", 7, UnitOfVolume.CubicMeter },
        { "+4 mm³", 4, UnitOfVolume.CubicMillimeter },
        { "5 μL", 5, UnitOfVolume.Microliter },
        { "1,250.5 l", 1250.5, UnitOfVolume.Liter },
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
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("2.5")]
    [InlineData("L")]
    [InlineData(" L")]
    [InlineData("2.5L")]
    [InlineData("2.5\0 L")]
    [InlineData("2.5 ML")]
    [InlineData("2.5 kg")]
    [InlineData("two L")]
    [InlineData("NaN L")]
    [InlineData("Infinity L")]
    [InlineData("1e305 m3")]
    public void Parse_refuses_anything_else(string value)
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
            var volume = Volume.Liter(2.5);

            Assert.Equal("2,5 L", volume.ToString(CultureInfo.CurrentCulture));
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
            Volume.Liter(0.1),
            Volume.Milliliter(-1.7976931348623157E+300),
            Volume.CubicCentimeter(5E-324),
            Volume.CubicMeter(1d / 3),
            Volume.Liter(0),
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
    public void CubicMeter_sets_amount_and_units()
    {
        var v = Volume.CubicMeter(2.5);
        Assert.Equal(2.5, v.Amount);
        Assert.Same(UnitOfVolume.CubicMeter, v.Units);
    }

    [Fact]
    public void CubicCentimeter_sets_amount_and_units()
    {
        var v = Volume.CubicCentimeter(100);
        Assert.Equal(100, v.Amount);
        Assert.Same(UnitOfVolume.CubicCentimeter, v.Units);
    }

    [Fact]
    public void Liter_sets_amount_and_units()
    {
        var v = Volume.Liter(3.0);
        Assert.Equal(3.0, v.Amount);
        Assert.Same(UnitOfVolume.Liter, v.Units);
    }

    [Fact]
    public void Milliliter_sets_amount_and_units()
    {
        var v = Volume.Milliliter(500);
        Assert.Equal(500, v.Amount);
        Assert.Same(UnitOfVolume.Milliliter, v.Units);
    }

    // ------------------------------------------------------------------
    //  Equality
    // ------------------------------------------------------------------

    [Fact]
    public void Equal_same_amount_and_unit()
    {
        var a = Volume.Liter(1.5);
        var b = Volume.Liter(1.5);
        Assert.Equal(a, b);
    }

    [Fact]
    public void Not_equal_different_amount()
    {
        var a = Volume.Liter(1.0);
        var b = Volume.Liter(2.0);
        Assert.NotEqual(a, b);
    }

    // ------------------------------------------------------------------
    //  Comparison — same units
    // ------------------------------------------------------------------

    [Fact]
    public void CompareTo_same_units_less()
    {
        var small = Volume.Liter(1);
        var large = Volume.Liter(5);
        Assert.True(small.CompareTo(large) < 0);
    }

    [Fact]
    public void CompareTo_same_units_equal()
    {
        var a = Volume.Liter(3);
        var b = Volume.Liter(3);
        Assert.Equal(0, a.CompareTo(b));
    }

    // ------------------------------------------------------------------
    //  Comparison — cross-unit
    // ------------------------------------------------------------------

    [Fact]
    public void CompareTo_cross_unit_liter_vs_milliliter()
    {
        var liters = Volume.Liter(1);
        var milliliters = Volume.Milliliter(1000);
        Assert.Equal(0, liters.CompareTo(milliliters));
    }

    [Fact]
    public void CompareTo_cross_unit_cubic_meter_vs_liter()
    {
        var cubicMeter = Volume.CubicMeter(1);
        var liters = Volume.Liter(1000);
        Assert.Equal(0, cubicMeter.CompareTo(liters));
    }

    // ------------------------------------------------------------------
    //  Comparison operators
    // ------------------------------------------------------------------

    [Fact]
    public void Operator_less_than()
    {
        var a = Volume.Liter(1);
        var b = Volume.Liter(2);
        Assert.True(a < b);
        Assert.False(b < a);
    }

    [Fact]
    public void Operator_greater_than()
    {
        var a = Volume.Liter(2);
        var b = Volume.Liter(1);
        Assert.True(a > b);
        Assert.False(b > a);
    }

    [Fact]
    public void Operator_less_than_or_equal()
    {
        var a = Volume.Liter(1);
        var b = Volume.Liter(2);
        var c = Volume.Liter(1);
        Assert.True(a <= b);
        Assert.True(a <= c);
    }

    [Fact]
    public void Operator_greater_than_or_equal()
    {
        var a = Volume.Liter(2);
        var b = Volume.Liter(1);
        var c = Volume.Liter(2);
        Assert.True(a >= b);
        Assert.True(a >= c);
    }

    // ------------------------------------------------------------------
    //  ToString
    // ------------------------------------------------------------------

    [Fact]
    public void ToString_default_uses_own_units()
    {
        var v = Volume.Liter(2.5);
        Assert.Equal("2.5 L", v.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ToString_with_unit_conversion()
    {
        var v = Volume.Liter(2.5);
        var result = v.ToString(null, null, UnitOfVolume.Milliliter);
        Assert.Equal("2500 mL", result);
    }

    [Fact]
    public void ConvertValueTo_converts_between_units()
    {
        var v = Volume.CubicMeter(1);

        Assert.Equal(1000, v.ConvertValueTo(UnitOfVolume.Liter));
    }

    [Fact]
    public void ConvertValueTo_keeps_the_amount_when_only_the_unit_name_changes()
    {
        // Multiplying by 1,000 and then dividing would round this amount up by one bit.
        var volume = Volume.Milliliter(0.0021);
        Assert.Equal(volume.Amount, volume.ConvertValueTo(UnitOfVolume.CubicCentimeter));
        Assert.Equal("0.0021 cm³", volume.ToStringInvariant(UnitOfVolume.CubicCentimeter));
    }

    [Fact]
    public void ConvertValueTo_default_volume_throws_invalid_operation_exception()
    {
        var v = default(Volume);

        _ = Assert.Throws<InvalidOperationException>(() => v.ConvertValueTo(UnitOfVolume.Liter));
    }

    [Fact]
    public void ToString_default_volume_throws_invalid_operation_exception()
    {
        var v = default(Volume);

        _ = Assert.Throws<InvalidOperationException>(() => v.ToString(null, null, UnitOfVolume.Liter));
    }

    [Fact]
    public void ToString_null_unit_throws()
    {
        var v = Volume.Liter(1);
        _ = Assert.Throws<ArgumentNullException>(() => v.ToString(null, null, null!));
    }

    // ------------------------------------------------------------------
    //  Hashing
    // ------------------------------------------------------------------

    // The hash that 0.20.0 gave. It can be stored, so it must not change.
    [Fact]
    public void Repeatable_hash_does_not_change_between_releases()
    {
        Assert.Equal(0x50c3551a29bee711UL, Volume.Parse("0.25 L", CultureInfo.InvariantCulture).GetRepeatableHashCode());
    }

    [Fact]
    public void GetRepeatableHashCode_same_value_same_hash()
    {
        var a = Volume.Liter(2.5);
        var b = Volume.Liter(2.5);
        Assert.Equal(a.GetRepeatableHashCode(), b.GetRepeatableHashCode());
    }

    [Fact]
    public void GetRepeatableHashCode_different_values_differ()
    {
        var a = Volume.Liter(1);
        var b = Volume.Liter(2);
        Assert.NotEqual(a.GetRepeatableHashCode(), b.GetRepeatableHashCode());
    }

    [Fact]
    public void Equal_cross_unit_liter_and_milliliter_are_equal_and_hash_identically()
    {
        var liter = Volume.Liter(1);
        var milliliter = Volume.Milliliter(1000);
        var cc = Volume.CubicCentimeter(1000);

        Assert.Equal(liter, milliliter);
        Assert.True(liter == milliliter);
        Assert.Equal(liter, cc);
        Assert.Equal(liter.GetHashCode(), milliliter.GetHashCode());
        Assert.Equal(liter.GetRepeatableHashCode(), milliliter.GetRepeatableHashCode());
    }

    [Fact]
    public void Default_volume_ToString_without_target_unit_returns_empty_string()
    {
        var v = default(Volume);
        Assert.Equal(string.Empty, v.ToString(CultureInfo.CurrentCulture));
        Assert.Equal(string.Empty, v.ToString(null, null));
        Assert.Equal(string.Empty, v.ToStringInvariant());
        Assert.Equal(0, v.CompareTo(default));
        Assert.NotEqual(v, Volume.Liter(0));
    }

    [Fact]
    public void Every_way_to_get_a_default_volume_gives_one_without_units()
    {
        var zero = Volume.Liter(0);
        Volume[] allocated = new Volume[1];

        foreach (var unset in (Volume[])[default, allocated[0], JsonSerializer.Deserialize<Volume>("\"\"")])
        {
            Assert.Null(unset.Units);
            Assert.Null(((IQuantity<double, UnitOfVolume>)unset).Units);
            Assert.Equal(0d, unset.Amount);
            Assert.False(unset.Units == UnitOfVolume.Liter);
            Assert.True(UnitOfVolume.Liter != unset.Units);
            Assert.True(unset.Units == default(Volume).Units);
            Assert.False(unset.Units != null);

            Assert.True(unset == default);
            Assert.True(unset != zero);
            Assert.False(zero.Equals(unset));
            Assert.True(unset.CompareTo(zero) < 0);
            Assert.True(zero.CompareTo(unset) > 0);
            Assert.Equal(0, unset.GetHashCode());
            Assert.Equal(0UL, unset.GetRepeatableHashCode());

            Assert.Equal("\"\"", JsonSerializer.Serialize(unset));
            Assert.Equal(string.Empty, unset.ToString("F2", CultureInfo.InvariantCulture));
            Assert.Equal(string.Empty, unset.ToStringInvariant());
            _ = Assert.Throws<InvalidOperationException>(() => { _ = unset.ConvertValueTo(UnitOfVolume.Liter); });
        }

        Assert.Same(UnitOfVolume.Liter, zero.Units);
        Assert.Equal("\"0 L\"", JsonSerializer.Serialize(zero));
        Assert.Equal(0d, zero.ConvertValueTo(UnitOfVolume.Milliliter));
    }

    [Fact]
    public void Factory_with_NonFinite_or_BaseUnitOverflow_throws_and_NegativeZero_normalizes()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Volume.Liter(double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Volume.Milliliter(double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Volume.Liter(double.PositiveInfinity));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Volume.Liter(double.NegativeInfinity));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Volume.CubicMeter(1e305));

        var negZero = Volume.Liter(-0.0);
        var posZero = Volume.Liter(0.0);
        Assert.Equal(posZero, negZero);
        Assert.Equal(posZero.GetRepeatableHashCode(), negZero.GetRepeatableHashCode());
        Assert.Equal(0UL, BitConverter.DoubleToUInt64Bits(negZero.Amount));
    }
}
