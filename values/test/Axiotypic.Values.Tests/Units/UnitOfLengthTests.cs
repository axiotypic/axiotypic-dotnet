// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

public class UnitOfLengthTests
{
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
