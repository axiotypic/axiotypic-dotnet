// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

public class UnitOfLengthTests
{
    [Fact]
    public void TryParseMillimetre()
    {
        Assert.True(UnitOfLength.TryParse("mm", out var unit));
        Assert.Equal(UnitOfLength.Millimetre, unit);
    }

    [Fact]
    public void TryParseCentimetre()
    {
        Assert.True(UnitOfLength.TryParse("cm", out var unit));
        Assert.Equal(UnitOfLength.Centimetre, unit);
    }

    [Fact]
    public void TryParseMetre()
    {
        Assert.True(UnitOfLength.TryParse("m", out var unit));
        Assert.Equal(UnitOfLength.Metre, unit);
    }

    [Fact]
    public void TryParseKilometre()
    {
        Assert.True(UnitOfLength.TryParse("km", out var unit));
        Assert.Equal(UnitOfLength.Kilometre, unit);
    }

    [Fact]
    public void InterfaceBaseUnitOfMeasure_returns_base_unit()
    {
        IUnitOfMeasure<double> unit = UnitOfLength.Metre;

        Assert.Same(UnitOfLength.Millimetre, unit.BaseUnitOfMeasure);
    }

    [Fact]
    public void Equals_WithNullUnit_ShouldReturnFalse()
    {
        UnitOfMeasure<double>? unit = null;

        Assert.False(UnitOfLength.Metre.Equals(unit));
    }
}
