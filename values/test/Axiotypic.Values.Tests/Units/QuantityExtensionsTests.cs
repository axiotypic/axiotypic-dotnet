// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Units;

namespace Axiotypic.Values.Tests.Units;

public class QuantityExtensionsTests
{
    [Fact]
    public void Formatting_rejects_missing_units_before_calling_the_quantity()
    {
        var quantity = new TestQuantity(1.5, TestUnit.Meter);
        Assert.Throws<ArgumentNullException>("units", () => quantity.ToString((TestUnit)null!));
        Assert.Throws<ArgumentNullException>("units", () => quantity.ToString("F2", (TestUnit)null!));
        Assert.Throws<ArgumentNullException>("units", () => quantity.ToStringInvariant(null!));
    }

    [Fact]
    public void Custom_units_require_a_scale_for_comparison()
    {
        Assert.Throws<ArgumentNullException>("units", () => new CustomUnit(null!));
    }

    private sealed class CustomUnit(string scale) : UnitOfMeasure<string>(scale, "custom", "cu")
    {
        public override UnitOfMeasure<string> BaseUnitOfMeasure => this;
    }

    [Fact]
    public void ToString_WithUnits_DelegatesWithNullFormatAndCurrentCulture()
    {
        var quantity = new TestQuantity(1.5, TestUnit.Meter);

        var result = quantity.ToString(TestUnit.Meter);

        Assert.Equal($"{1.5} m (format=null,culture={CultureInfo.CurrentCulture.Name})", result);
    }

    [Fact]
    public void ToString_WithFormatAndUnits_PassesCurrentCulture()
    {
        var quantity = new TestQuantity(1.5, TestUnit.Meter);

        var result = quantity.ToString("F2", TestUnit.Meter);

        Assert.Equal($"{1.5:F2} m (format=F2,culture={CultureInfo.CurrentCulture.Name})", result);
    }

    [Fact]
    public void ToStringInvariant_NoUnits_UsesQuantityOwnUnits()
    {
        var quantity = new TestQuantity(2.5, TestUnit.Centimeter);

        var result = quantity.ToStringInvariant();

        Assert.Equal("2.5 cm (format=null,culture=)", result);
    }

    [Fact]
    public void ToStringInvariant_WithUnits_UsesInvariantCulture()
    {
        var quantity = new TestQuantity(2.5, TestUnit.Centimeter);

        var result = quantity.ToStringInvariant(TestUnit.Meter);

        Assert.Equal("2.5 m (format=null,culture=)", result);
    }

    [Fact]
    public void ToString_NullQuantity_Throws()
    {
        IQuantity<double, TestUnit> quantity = null!;
        _ = Assert.Throws<ArgumentNullException>(() => quantity.ToString(TestUnit.Meter));
    }

    [Fact]
    public void ToString_FormatNullQuantity_Throws()
    {
        IQuantity<double, TestUnit> quantity = null!;
        _ = Assert.Throws<ArgumentNullException>(() => quantity.ToString("F2", TestUnit.Meter));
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
        _ = Assert.Throws<ArgumentNullException>(() => quantity.ToStringInvariant(TestUnit.Meter));
    }

    private sealed record TestUnit(double BaseUnits, string Name, string Abbreviation) : IUnitOfMeasure<double>
    {
        public static readonly TestUnit Meter = new(1.0, "Meter", "m");
        public static readonly TestUnit Centimeter = new(0.01, "Centimeter", "cm");

        public IUnitOfMeasure<double> BaseUnitOfMeasure => Meter;
    }

    private sealed record TestQuantity(double Amount, TestUnit Units) : IQuantity<double, TestUnit>
    {
        public string ToString(string? format, IFormatProvider? formatProvider)
        {
            return ToString(format, formatProvider, Units);
        }

        public string ToString(string? format, IFormatProvider? formatProvider, TestUnit units)
        {
            var cultureName = formatProvider is CultureInfo c ? c.Name : "";
            var amount = Amount.ToString(format, formatProvider);
            return $"{amount} {units.Abbreviation} (format={format ?? "null"},culture={cultureName})";
        }
    }
}
