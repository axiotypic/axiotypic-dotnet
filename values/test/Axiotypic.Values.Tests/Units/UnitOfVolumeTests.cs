// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

public class UnitOfVolumeTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void RejectsInvalidScaleFactors(double factor)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new UnitOfVolume(factor, "custom", "cu"));
    }

    // ------------------------------------------------------------------
    //  Static instances
    // ------------------------------------------------------------------

    [Fact]
    public void CubicMeter_has_expected_properties()
    {
        Assert.Equal("cubic meter", UnitOfVolume.CubicMeter.Name);
        Assert.Equal("m³", UnitOfVolume.CubicMeter.Abbreviation);
    }

    [Fact]
    public void CubicCentimeter_has_expected_properties()
    {
        Assert.Equal("cubic centimeter", UnitOfVolume.CubicCentimeter.Name);
        Assert.Equal("cm³", UnitOfVolume.CubicCentimeter.Abbreviation);
    }

    [Fact]
    public void CubicMillimeter_has_expected_properties()
    {
        Assert.Equal("cubic millimeter", UnitOfVolume.CubicMillimeter.Name);
        Assert.Equal("mm³", UnitOfVolume.CubicMillimeter.Abbreviation);
    }

    [Fact]
    public void Liter_has_expected_properties()
    {
        Assert.Equal("liter", UnitOfVolume.Liter.Name);
        Assert.Equal("L", UnitOfVolume.Liter.Abbreviation);
    }

    [Fact]
    public void Milliliter_has_expected_properties()
    {
        Assert.Equal("milliliter", UnitOfVolume.Milliliter.Name);
        Assert.Equal("mL", UnitOfVolume.Milliliter.Abbreviation);
    }

    [Fact]
    public void Microliter_has_expected_properties()
    {
        Assert.Equal("microliter", UnitOfVolume.Microliter.Name);
        Assert.Equal("μL", UnitOfVolume.Microliter.Abbreviation);
    }

    // ------------------------------------------------------------------
    //  BaseUnitOfMeasure
    // ------------------------------------------------------------------

    [Fact]
    public void BaseUnitOfMeasure_is_microliter()
    {
        Assert.Same(UnitOfVolume.Microliter, UnitOfVolume.CubicMeter.BaseUnitOfMeasure);
        Assert.Same(UnitOfVolume.Microliter, UnitOfVolume.Liter.BaseUnitOfMeasure);
    }

    // ------------------------------------------------------------------
    //  Equality
    // ------------------------------------------------------------------

    [Fact]
    public void Same_instance_is_equal()
    {
        Assert.True(UnitOfVolume.Liter.Equals(UnitOfVolume.Liter));
    }

    [Fact]
    public void Different_units_are_not_equal()
    {
        Assert.False(UnitOfVolume.Liter.Equals(UnitOfVolume.Milliliter));
    }

    [Fact]
    public void Milliliter_and_CubicCentimeter_have_same_base_units()
    {
        // Both have base units of 1000.0 but different names/abbreviations
        Assert.Equal(UnitOfVolume.Milliliter.BaseUnits, UnitOfVolume.CubicCentimeter.BaseUnits);
    }

    // ------------------------------------------------------------------
    //  Parse
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("m³")]
    [InlineData("m3")]
    [InlineData("cbm")]
    [InlineData("cubic metre")]
    [InlineData("cubic meter")]
    [InlineData("Cubic Metre")]
    public void Parse_cubic_meter(string input)
    {
        Assert.Same(UnitOfVolume.CubicMeter, UnitOfVolume.Parse(input));
    }

    [Theory]
    [InlineData("cm³")]
    [InlineData("cc")]
    [InlineData("cm3")]
    [InlineData("cbcm")]
    [InlineData("cubic centimetre")]
    [InlineData("cubic centimeter")]
    public void Parse_cubic_centimeter(string input)
    {
        Assert.Same(UnitOfVolume.CubicCentimeter, UnitOfVolume.Parse(input));
    }

    [Theory]
    [InlineData("L")]
    [InlineData("l")]
    [InlineData("litre")]
    [InlineData("liter")]
    public void Parse_liter(string input)
    {
        Assert.Same(UnitOfVolume.Liter, UnitOfVolume.Parse(input));
    }

    [Theory]
    [InlineData("mL")]
    [InlineData("ml")]
    [InlineData("millilitre")]
    [InlineData("milliliter")]
    [InlineData("MILLILITRE")]
    public void Parse_milliliter(string input)
    {
        Assert.Same(UnitOfVolume.Milliliter, UnitOfVolume.Parse(input));
    }

    [Theory]
    [InlineData("mm³")]
    [InlineData("mm3")]
    [InlineData("cbmm")]
    [InlineData("cubic millimetre")]
    [InlineData("cubic millimeter")]
    public void Parse_cubic_millimeter(string input)
    {
        Assert.Same(UnitOfVolume.CubicMillimeter, UnitOfVolume.Parse(input));
    }

    [Theory]
    [InlineData("μL")]
    [InlineData("µL")]
    [InlineData("μl")]
    [InlineData("µl")]
    [InlineData("uL")]
    [InlineData("ul")]
    [InlineData("microlitre")]
    [InlineData("microliter")]
    public void Parse_microliter(string input)
    {
        Assert.Same(UnitOfVolume.Microliter, UnitOfVolume.Parse(input));
    }

    [Fact]
    public void CompareTo_OrdersByBaseUnits()
    {
        Assert.True(UnitOfVolume.Microliter.CompareTo(UnitOfVolume.Milliliter) < 0);
        Assert.True(UnitOfVolume.Milliliter.CompareTo(UnitOfVolume.Liter) < 0);
        Assert.True(UnitOfVolume.Liter.CompareTo(UnitOfVolume.CubicMeter) < 0);
    }

    [Fact]
    public void CompareTo_UnitsThatDifferOnlyByName_IsConsistentWithEquality()
    {
        var litre = new UnitOfVolume(1000000, "litre", "L");
        var liter = new UnitOfVolume(1000000, "liter", "L");

        Assert.NotEqual(litre, liter);
        Assert.True(litre.CompareTo(liter) > 0);
        Assert.True(liter.CompareTo(litre) < 0);
        Assert.Equal(0, liter.CompareTo(UnitOfVolume.Liter));
    }

    [Fact]
    public void CompareTo_keeps_different_quantity_kinds_distinct_in_sorted_collections()
    {
        UnitOfMeasure<double> mass = new UnitOfMass(1, "custom", "cu");
        UnitOfMeasure<double> volume = new UnitOfVolume(1, "custom", "cu");

        Assert.NotEqual(mass, volume);
        Assert.NotEqual(0, mass.CompareTo(volume));
        Assert.Equal(Math.Sign(mass.CompareTo(volume)), -Math.Sign(volume.CompareTo(mass)));
        var units = new SortedSet<UnitOfMeasure<double>> { mass };
        Assert.True(units.Add(volume));
    }

    [Fact]
    public void Parse_null_throws()
    {
        _ = Assert.Throws<ArgumentNullException>(() => UnitOfVolume.Parse(null!));
    }

    [Fact]
    public void Parse_empty_throws()
    {
        _ = Assert.Throws<ArgumentException>(() => UnitOfVolume.Parse(""));
    }

    [Fact]
    public void Parse_unknown_throws()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => UnitOfVolume.Parse("unknown"));
    }

    [Fact]
    public void TryParse_returns_the_unit_that_Parse_returns()
    {
        Assert.True(UnitOfVolume.TryParse(" cm3 ", out var fromString));
        Assert.Same(UnitOfVolume.CubicCentimeter, fromString);
        Assert.True(UnitOfVolume.TryParse("2 Cubic Meter".AsSpan(2), out var fromSpan));
        Assert.Same(UnitOfVolume.CubicMeter, fromSpan);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("ML")]
    [InlineData("litres")]
    public void TryParse_returns_false_for_an_unknown_unit(string? input)
    {
        Assert.False(UnitOfVolume.TryParse(input, out var unit));
        Assert.Null(unit);
    }

    // In a symbol, "M" is mega and "m" is milli or meter.
    [Theory]
    [InlineData("ML")]
    [InlineData("Ml")]
    [InlineData("M3")]
    [InlineData("M³")]
    [InlineData("Mm³")]
    [InlineData("CC")]
    [InlineData("UL")]
    public void Parse_symbol_in_wrong_case_throws(string input)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => UnitOfVolume.Parse(input));
    }

    [Fact]
    public void Parse_trims_whitespace()
    {
        Assert.Same(UnitOfVolume.Liter, UnitOfVolume.Parse("  L  "));
    }

    // ------------------------------------------------------------------
    //  Hashing
    // ------------------------------------------------------------------

    // The hashes that 0.20.0 gave. They can be stored, so they must not change.
    [Theory]
    [InlineData("m³", 0x4ac1fbeec2d909deUL)]
    [InlineData("cm³", 0x9bf76a29c2400e76UL)]
    [InlineData("mm³", 0xb4d1d099a71f13ebUL)]
    [InlineData("L", 0x0c206853d2784fd3UL)]
    [InlineData("mL", 0xa29cf902eeb9786cUL)]
    [InlineData("μL", 0x50de421a9f0e4f7dUL)]
    public void Repeatable_hashes_do_not_change_between_releases(string abbreviation, ulong expected)
    {
        var unit = UnitOfVolume.Parse(abbreviation);

        Assert.Equal(expected, unit.GetRepeatableHashCode());
        Assert.Equal(expected, new UnitOfVolume(unit.BaseUnits, unit.Name, unit.Abbreviation).GetRepeatableHashCode());
    }

    [Fact]
    public void GetRepeatableHashCode_of_a_custom_unit_uses_its_own_name()
    {
        Assert.Equal(0x35050a55a1c60e60UL, new UnitOfVolume(1e8, "hectolitre", "hL").GetRepeatableHashCode());
    }

    [Fact]
    public void GetRepeatableHashCode_same_unit_same_hash()
    {
        Assert.Equal(
            UnitOfVolume.Liter.GetRepeatableHashCode(),
            UnitOfVolume.Liter.GetRepeatableHashCode());
    }

    [Fact]
    public void GetRepeatableHashCode_different_units_differ()
    {
        Assert.NotEqual(
            UnitOfVolume.Liter.GetRepeatableHashCode(),
            UnitOfVolume.Milliliter.GetRepeatableHashCode());
    }

    // ------------------------------------------------------------------
    //  ToString
    // ------------------------------------------------------------------

    [Fact]
    public void ToString_returns_name()
    {
        Assert.Equal("liter", UnitOfVolume.Liter.ToString());
    }
}
