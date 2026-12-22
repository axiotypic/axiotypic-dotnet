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
    public void CubicMetre_has_expected_properties()
    {
        Assert.Equal("cubic metre", UnitOfVolume.CubicMetre.Name);
        Assert.Equal("m³", UnitOfVolume.CubicMetre.Abbreviation);
    }

    [Fact]
    public void CubicCentimetre_has_expected_properties()
    {
        Assert.Equal("cubic centimetre", UnitOfVolume.CubicCentimetre.Name);
        Assert.Equal("cm³", UnitOfVolume.CubicCentimetre.Abbreviation);
    }

    [Fact]
    public void CubicMillimetre_has_expected_properties()
    {
        Assert.Equal("cubic millimetre", UnitOfVolume.CubicMillimetre.Name);
        Assert.Equal("mm³", UnitOfVolume.CubicMillimetre.Abbreviation);
    }

    [Fact]
    public void Litre_has_expected_properties()
    {
        Assert.Equal("litre", UnitOfVolume.Litre.Name);
        Assert.Equal("L", UnitOfVolume.Litre.Abbreviation);
    }

    [Fact]
    public void Millilitre_has_expected_properties()
    {
        Assert.Equal("millilitre", UnitOfVolume.Millilitre.Name);
        Assert.Equal("mL", UnitOfVolume.Millilitre.Abbreviation);
    }

    [Fact]
    public void Microlitre_has_expected_properties()
    {
        Assert.Equal("microlitre", UnitOfVolume.Microlitre.Name);
        Assert.Equal("μL", UnitOfVolume.Microlitre.Abbreviation);
    }

    // ------------------------------------------------------------------
    //  BaseUnitOfMeasure
    // ------------------------------------------------------------------

    [Fact]
    public void BaseUnitOfMeasure_is_microlitre()
    {
        Assert.Same(UnitOfVolume.Microlitre, UnitOfVolume.CubicMetre.BaseUnitOfMeasure);
        Assert.Same(UnitOfVolume.Microlitre, UnitOfVolume.Litre.BaseUnitOfMeasure);
    }

    // ------------------------------------------------------------------
    //  Equality
    // ------------------------------------------------------------------

    [Fact]
    public void Same_instance_is_equal()
    {
        Assert.True(UnitOfVolume.Litre.Equals(UnitOfVolume.Litre));
    }

    [Fact]
    public void Different_units_are_not_equal()
    {
        Assert.False(UnitOfVolume.Litre.Equals(UnitOfVolume.Millilitre));
    }

    [Fact]
    public void Millilitre_and_CubicCentimetre_have_same_base_units()
    {
        // Both have base units of 1000.0 but different names/abbreviations
        Assert.Equal(UnitOfVolume.Millilitre.BaseUnits, UnitOfVolume.CubicCentimetre.BaseUnits);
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
    public void Parse_cubic_metre(string input)
    {
        Assert.Same(UnitOfVolume.CubicMetre, UnitOfVolume.Parse(input));
    }

    [Theory]
    [InlineData("cm³")]
    [InlineData("cc")]
    [InlineData("cm3")]
    [InlineData("cbcm")]
    [InlineData("cubic centimetre")]
    [InlineData("cubic centimeter")]
    public void Parse_cubic_centimetre(string input)
    {
        Assert.Same(UnitOfVolume.CubicCentimetre, UnitOfVolume.Parse(input));
    }

    [Theory]
    [InlineData("L")]
    [InlineData("l")]
    [InlineData("litre")]
    [InlineData("liter")]
    public void Parse_litre(string input)
    {
        Assert.Same(UnitOfVolume.Litre, UnitOfVolume.Parse(input));
    }

    [Theory]
    [InlineData("mL")]
    [InlineData("ml")]
    [InlineData("millilitre")]
    [InlineData("milliliter")]
    [InlineData("MILLILITRE")]
    public void Parse_millilitre(string input)
    {
        Assert.Same(UnitOfVolume.Millilitre, UnitOfVolume.Parse(input));
    }

    [Theory]
    [InlineData("mm³")]
    [InlineData("mm3")]
    [InlineData("cbmm")]
    [InlineData("cubic millimetre")]
    [InlineData("cubic millimeter")]
    public void Parse_cubic_millimetre(string input)
    {
        Assert.Same(UnitOfVolume.CubicMillimetre, UnitOfVolume.Parse(input));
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
    public void Parse_microlitre(string input)
    {
        Assert.Same(UnitOfVolume.Microlitre, UnitOfVolume.Parse(input));
    }

    [Fact]
    public void CompareTo_OrdersByBaseUnits()
    {
        Assert.True(UnitOfVolume.Microlitre.CompareTo(UnitOfVolume.Millilitre) < 0);
        Assert.True(UnitOfVolume.Millilitre.CompareTo(UnitOfVolume.Litre) < 0);
        Assert.True(UnitOfVolume.Litre.CompareTo(UnitOfVolume.CubicMetre) < 0);
    }

    [Fact]
    public void CompareTo_UnitsThatDifferOnlyByName_IsConsistentWithEquality()
    {
        var litre = new UnitOfVolume(1000000, "litre", "L");
        var liter = new UnitOfVolume(1000000, "liter", "L");

        Assert.NotEqual(litre, liter);
        Assert.True(litre.CompareTo(liter) > 0);
        Assert.True(liter.CompareTo(litre) < 0);
        Assert.Equal(0, litre.CompareTo(UnitOfVolume.Litre));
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
        Assert.Same(UnitOfVolume.CubicCentimetre, fromString);
        Assert.True(UnitOfVolume.TryParse("2 Cubic Metre".AsSpan(2), out var fromSpan));
        Assert.Same(UnitOfVolume.CubicMetre, fromSpan);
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

    // In a symbol, "M" is mega and "m" is milli or metre.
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
        Assert.Same(UnitOfVolume.Litre, UnitOfVolume.Parse("  L  "));
    }

    // ------------------------------------------------------------------
    //  Hashing
    // ------------------------------------------------------------------

    [Fact]
    public void GetRepeatableHashCode_same_unit_same_hash()
    {
        Assert.Equal(
            UnitOfVolume.Litre.GetRepeatableHashCode(),
            UnitOfVolume.Litre.GetRepeatableHashCode());
    }

    [Fact]
    public void GetRepeatableHashCode_different_units_differ()
    {
        Assert.NotEqual(
            UnitOfVolume.Litre.GetRepeatableHashCode(),
            UnitOfVolume.Millilitre.GetRepeatableHashCode());
    }

    // ------------------------------------------------------------------
    //  ToString
    // ------------------------------------------------------------------

    [Fact]
    public void ToString_returns_name()
    {
        Assert.Equal("litre", UnitOfVolume.Litre.ToString());
    }
}
