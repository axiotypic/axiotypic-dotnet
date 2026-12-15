// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Units;

namespace Axiotypic.Values.Tests.Units;

public class QuantityExtensionsTests
{
    [Fact]
    public void ToString_WithUnits_DelegatesWithNullFormatAndCurrentCulture()
    {
        var quantity = new TestQuantity(1.5, TestUnit.Metre);

        var result = quantity.ToString(TestUnit.Metre);

        Assert.Equal($"1.5 m (format=null,culture={CultureInfo.CurrentCulture.Name})", result);
    }

    [Fact]
    public void ToString_WithFormatAndUnits_PassesCurrentCulture()
    {
        var quantity = new TestQuantity(1.5, TestUnit.Metre);

        var result = quantity.ToString("F2", TestUnit.Metre);

        Assert.Equal($"1.5 m (format=F2,culture={CultureInfo.CurrentCulture.Name})", result);
    }

    [Fact]
    public void ToStringInvariant_NoUnits_UsesQuantityOwnUnits()
    {
        var quantity = new TestQuantity(2.5, TestUnit.Centimetre);

        var result = quantity.ToStringInvariant();

        Assert.Equal("2.5 cm (format=null,culture=)", result);
    }

    [Fact]
    public void ToStringInvariant_WithUnits_UsesInvariantCulture()
    {
        var quantity = new TestQuantity(2.5, TestUnit.Centimetre);

        var result = quantity.ToStringInvariant(TestUnit.Metre);

        Assert.Equal("2.5 m (format=null,culture=)", result);
    }

    [Fact]
    public void ToString_NullQuantity_Throws()
    {
        IQuantity<double, TestUnit> quantity = null!;
        _ = Assert.Throws<ArgumentNullException>(() => quantity.ToString(TestUnit.Metre));
    }

    [Fact]
    public void ToString_FormatNullQuantity_Throws()
    {
        IQuantity<double, TestUnit> quantity = null!;
        _ = Assert.Throws<ArgumentNullException>(() => quantity.ToString("F2", TestUnit.Metre));
    }

    [Fact]
    public void ToStringInvariant_NullQuantity_Throws()
    {
        IQuantity<double, TestUnit> quantity = null!;
        _ = Assert.Throws<ArgumentNullException>(() => quantity.ToStringInvariant());
    }

    [Fact]
    public void ToStringInvariant_WithUnits_NullQuantity_Throws()
    {
        IQuantity<double, TestUnit> quantity = null!;
        _ = Assert.Throws<ArgumentNullException>(() => quantity.ToStringInvariant(TestUnit.Metre));
    }

    private sealed record TestUnit(double BaseUnits, string Name, string Abbreviation) : IUnitOfMeasure<double>
    {
        public static readonly TestUnit Metre = new(1.0, "Metre", "m");
        public static readonly TestUnit Centimetre = new(0.01, "Centimetre", "cm");

        public IUnitOfMeasure<double> BaseUnitOfMeasure => Metre;
    }

    private sealed record TestQuantity(double Amount, TestUnit Units) : IQuantity<double, TestUnit>
    {
        public string ToString(string? format, IFormatProvider? formatProvider)
        {
            return ToString(format, formatProvider, Units);
        }

        public string ToString(string? format, IFormatProvider? formatProvider, TestUnit unitOfMass)
        {
            var cultureName = formatProvider is CultureInfo c ? c.Name : "";
            return $"{Amount} {unitOfMass.Abbreviation} (format={format ?? "null"},culture={cultureName})";
        }
    }
}
