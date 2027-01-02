// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

public class UnitOfLengthTests
{
    // The hashes that 0.20.0 gave. They can be stored, so they must not change.
    [Theory]
    [InlineData("mm", 0xb0b6adbdf65a61bcUL)]
    [InlineData("cm", 0xaec295a293572626UL)]
    [InlineData("m", 0xfb1c47364afcc264UL)]
    [InlineData("km", 0x381c3dc59c3a3ce6UL)]
    public void Repeatable_hashes_do_not_change_between_releases(string abbreviation, ulong expected)
    {
        Assert.Equal(expected, UnitOfLength.Parse(abbreviation).GetRepeatableHashCode());
    }

    [Fact]
    public void TryParseMillimeter()
    {
        Assert.True(UnitOfLength.TryParse("mm", out var unit));
        Assert.Equal(UnitOfLength.Millimeter, unit);
    }

    [Fact]
    public void TryParseCentimeter()
    {
        Assert.True(UnitOfLength.TryParse("cm", out var unit));
        Assert.Equal(UnitOfLength.Centimeter, unit);
    }

    [Fact]
    public void TryParseMeter()
    {
        Assert.True(UnitOfLength.TryParse("m", out var unit));
        Assert.Equal(UnitOfLength.Meter, unit);
    }

    [Fact]
    public void TryParseKilometer()
    {
        Assert.True(UnitOfLength.TryParse("km", out var unit));
        Assert.Equal(UnitOfLength.Kilometer, unit);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("M")]
    [InlineData("KM")]
    [InlineData("mmm")]
    [InlineData("k m")]
    public void Parse_rejects_null_or_unknown_abbreviations(string? value)
    {
        Assert.False(UnitOfLength.TryParse(value, out var unit));
        Assert.Null(unit);
        _ = Assert.Throws<FormatException>(() => UnitOfLength.Parse(value.AsSpan()));
        if (value is null)
        {
            _ = Assert.Throws<ArgumentNullException>("abbreviation", () => UnitOfLength.Parse(value!));
        }
        else
        {
            _ = Assert.Throws<FormatException>(() => UnitOfLength.Parse(value));
        }
    }

    [Fact]
    public void InterfaceBaseUnitOfMeasure_returns_base_unit()
    {
        IUnitOfMeasure<double> unit = UnitOfLength.Meter;

        Assert.Same(UnitOfLength.Millimeter, unit.BaseUnitOfMeasure);
    }

    [Fact]
    public void Equals_WithNullUnit_ShouldReturnFalse()
    {
        UnitOfMeasure<double>? unit = null;

        Assert.False(UnitOfLength.Meter.Equals(unit));
    }
}
