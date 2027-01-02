// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

public class UnitCatalogTests
{
    [Theory]
    [InlineData("")]
    [InlineData(" s")]
    [InlineData("m ")]
    [InlineData("m s")]
    [InlineData("a\tb")]
    [InlineData("g\n")]
    [InlineData("\0")]
    [InlineData("\u007f")]
    [InlineData("°C")]
    public void MalformedCodeFailsBeforeLookup(string text)
    {
        Assert.False(UnitCode.TryParse(text, out var code));
        Assert.Equal(default, code);
        Assert.Throws<FormatException>(() => UnitCode.Parse(text, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void NullAndUninitializedCodesAreInvalid()
    {
        Assert.False(UnitCode.TryParse(null, out var code));
        Assert.Throws<ArgumentNullException>(() => UnitCode.Parse(null!, CultureInfo.InvariantCulture));
        Assert.Equal(string.Empty, code.Text);
        Assert.Throws<ArgumentException>(() => UnitCatalog.Default.TryResolve(QuantityKind.Count, code, out _, out _));
        Assert.Throws<ArgumentException>(() => UnitCatalog.Default.Resolve(QuantityKind.Mass, default));
    }

    [Theory]
    [InlineData(QuantityKind.Unspecified)]
    [InlineData((QuantityKind)99)]
    public void InvalidKindsAreArgumentErrors(QuantityKind kind)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            UnitCatalog.Default.TryResolve(kind, KnownUnits.Second.Code, out _, out _));
    }

    [Fact]
    public void EveryNamedUnitResolvesToTheSameDefinition()
    {
        Check(QuantityKind.Duration, "s", KnownUnits.Second);
        Check(QuantityKind.Duration, "min", KnownUnits.Minute);
        Check(QuantityKind.Duration, "h", KnownUnits.Hour);
        Check(QuantityKind.Length, "mm", KnownUnits.Millimeter);
        Check(QuantityKind.Length, "cm", KnownUnits.Centimeter);
        Check(QuantityKind.Length, "m", KnownUnits.Meter);
        Check(QuantityKind.Length, "km", KnownUnits.Kilometer);
        Check(QuantityKind.Mass, "g", KnownUnits.Gram);
        Check(QuantityKind.Mass, "kg", KnownUnits.Kilogram);
        Check(QuantityKind.Count, "1", KnownUnits.One, ConversionKind.IdentityOnly);
        Check(QuantityKind.Fraction, "1", KnownUnits.Fraction);
        Check(QuantityKind.Fraction, "%", KnownUnits.Percent);
        Check(QuantityKind.Temperature, "Cel", KnownUnits.Celsius, ConversionKind.IdentityOnly);
        Assert.Equal("°C", KnownUnits.Celsius.Symbol);
        Assert.NotEqual(KnownUnits.One, KnownUnits.Fraction);

        static void Check(QuantityKind kind, string text, UnitDefinition expected, ConversionKind conversion = ConversionKind.Linear)
        {
            var code = UnitCode.Parse(text, CultureInfo.InvariantCulture);
            Assert.Equal(text, code.Text);
            Assert.Equal(expected.Code, code);
            Assert.Equal(kind, expected.Kind);
            Assert.Equal(conversion, expected.ConversionKind);
            Assert.Same(expected, UnitCatalog.Default.Resolve(kind, code));
            Assert.True(UnitCatalog.Default.TryResolve(kind, code, out var actual, out var error));
            Assert.Same(expected, actual);
            Assert.Equal(UnitResolutionError.None, error);
        }
    }

    [Fact]
    public void CaseAndSymbolsAreIndependentOfCulture()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            Assert.NotEqual(UnitCode.Parse("MIN", CultureInfo.InvariantCulture), KnownUnits.Minute.Code);
            Assert.Equal("min", KnownUnits.Minute.Code.ToString());
            Assert.Same(KnownUnits.Minute, UnitCatalog.Default.Resolve(QuantityKind.Duration, UnitCode.Parse("min", CultureInfo.InvariantCulture)));
            Assert.Equal("lb", UnitOfMass.Pound.Abbreviation);
            Assert.Throws<NotSupportedException>(() =>
                UnitCatalog.Default.Resolve(QuantityKind.Mass, UnitCode.Parse(UnitOfMass.Pound.Abbreviation, CultureInfo.InvariantCulture)));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData("KG")]
    [InlineData("!~")]
    [InlineData("[lb_av]")]
    [InlineData("kg//")]
    [InlineData("{word}")]
    public void VisibleTextMayBeUnsupported(string text)
    {
        Assert.True(UnitCode.TryParse(text, out var code));
        Assert.False(UnitCatalog.Default.TryResolve(QuantityKind.Mass, code, out var unit, out var error));
        Assert.Null(unit);
        Assert.Equal(UnitResolutionError.UnsupportedCode, error);
        Assert.Throws<NotSupportedException>(() => UnitCatalog.Default.Resolve(QuantityKind.Mass, code));
    }

    [Fact]
    public void UnsupportedCodesAreNotCopiedIntoErrorMessages()
    {
        var code = UnitCode.Parse("unexpected-input", CultureInfo.InvariantCulture);
        var error = Assert.Throws<NotSupportedException>(() => UnitCatalog.Default.Resolve(QuantityKind.Length, code));
        Assert.DoesNotContain(code.Text, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("kg")]
    public void KnownCodeCannotBeUsedForAnotherKind(string text)
    {
        var code = UnitCode.Parse(text, CultureInfo.InvariantCulture);
        Assert.False(UnitCatalog.Default.TryResolve(QuantityKind.Duration, code, out var unit, out var error));
        Assert.Null(unit);
        Assert.Equal(UnitResolutionError.WrongKind, error);
        Assert.Throws<ArgumentException>(() => UnitCatalog.Default.Resolve(QuantityKind.Duration, code));
    }
}
