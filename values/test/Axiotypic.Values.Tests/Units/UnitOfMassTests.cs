// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

public class UnitOfMassTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void RejectsInvalidScaleFactors(double factor)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new UnitOfMass(factor, "custom", "cu"));
    }

    // Hashes can be stored, so they must not change.
    [Theory]
    [InlineData("g", 0x8406021386a0f1c3UL)]
    [InlineData("kg", 0x67d848a89ce384edUL)]
    [InlineData("mg", 0xf609f16b3db684e8UL)]
    [InlineData("oz", 0x2257d37bfdaed7bcUL)]
    [InlineData("lb", 0xa4e8fc2d08e7975dUL)]
    public void Repeatable_hashes_do_not_change_between_releases(string abbreviation, ulong expected)
    {
        Assert.Equal(expected, UnitOfMass.Parse(abbreviation).GetRepeatableHashCode());
    }

    [Fact]
    public void TryParseGram()
    {
        Assert.True(UnitOfMass.TryParse("g", out var unit));
        Assert.Equal(UnitOfMass.Gram, unit);
    }

    [Fact]
    public void TryParseKilogram()
    {
        Assert.True(UnitOfMass.TryParse("kg", out var unit));
        Assert.Equal(UnitOfMass.Kilogram, unit);
    }

    [Fact]
    public void TryParseMilligram()
    {
        Assert.True(UnitOfMass.TryParse("mg", out var unit));
        Assert.Equal(UnitOfMass.Milligram, unit);
    }

    [Theory]
    [InlineData("oz")]
    [InlineData(" oz ")]
    public void TryParseOunce(string value)
    {
        Assert.True(UnitOfMass.TryParse(value, out var unit));
        Assert.Equal(UnitOfMass.Ounce, unit);
    }

    [Theory]
    [InlineData("lb")]
    [InlineData(" lb ")]
    public void TryParsePound(string value)
    {
        Assert.True(UnitOfMass.TryParse(value, out var unit));
        Assert.Equal(UnitOfMass.Pound, unit);
    }

    [Fact]
    public void TryParse_WithNullString_ShouldReturnFalseAndNullUnit()
    {
        Assert.False(UnitOfMass.TryParse(null, out var unit));
        Assert.Null(unit);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("G")]
    [InlineData("KG")]
    [InlineData("gg")]
    [InlineData("kgs")]
    [InlineData("k g")]
    public void TryParse_WithUnknownAbbreviation_ShouldReturnFalseAndNullUnit(string value)
    {
        Assert.False(UnitOfMass.TryParse(value, out var unit));
        Assert.Null(unit);
    }

    [Fact]
    public void Parse_WithUnknownAbbreviation_ShouldThrowArgumentOutOfRangeException()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => UnitOfMass.Parse("stone"));
    }

    [Fact]
    public void Equivalent_unit_instances_are_equal()
    {
        var unit = new UnitOfMass(1, "Gram", "g");

        Assert.Equal(UnitOfMass.Gram, unit);
        Assert.True(UnitOfMass.Gram == unit);
        Assert.False(UnitOfMass.Gram != unit);
        Assert.Equal(UnitOfMass.Gram.GetHashCode(), unit.GetHashCode());
    }

    [Fact]
    public void CompareTo_WithNull_ShouldThrowArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>(() => UnitOfMass.Gram.CompareTo(null));
    }

    [Fact]
    public void Constructor_WithEmptyNameOrAbbreviation_ShouldThrowArgumentException()
    {
        _ = Assert.Throws<ArgumentException>(() => new UnitOfMass(1, "", "g"));
        _ = Assert.Throws<ArgumentException>(() => new UnitOfMass(1, "Gram", ""));
    }
}
