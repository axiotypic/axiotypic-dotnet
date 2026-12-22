// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

public class UnitCatalogueTests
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
        Assert.Throws<FormatException>(() => UnitCode.Parse(text));
    }

    [Fact]
    public void NullAndUninitialisedCodesAreInvalid()
    {
        Assert.False(UnitCode.TryParse(null, out var code));
        Assert.Throws<ArgumentNullException>(() => UnitCode.Parse(null!));
        Assert.Equal(string.Empty, code.Text);
        Assert.Throws<ArgumentException>(() => UnitCatalogue.Default.TryResolve(QuantityKind.Count, code, out _, out _));
        Assert.Throws<ArgumentException>(() => UnitCatalogue.Default.Resolve(QuantityKind.Mass, default));
    }

    [Theory]
    [InlineData(QuantityKind.Unspecified)]
    [InlineData((QuantityKind)99)]
    public void InvalidKindsAreArgumentErrors(QuantityKind kind)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            UnitCatalogue.Default.TryResolve(kind, KnownUnits.Second.Code, out _, out _));
    }

    [Fact]
    public void EveryNamedUnitResolvesToTheSameDefinition()
    {
        Check(QuantityKind.Duration, "s", KnownUnits.Second);
        Check(QuantityKind.Duration, "min", KnownUnits.Minute);
        Check(QuantityKind.Duration, "h", KnownUnits.Hour);
        Check(QuantityKind.Length, "mm", KnownUnits.Millimetre);
        Check(QuantityKind.Length, "cm", KnownUnits.Centimetre);
        Check(QuantityKind.Length, "m", KnownUnits.Metre);
        Check(QuantityKind.Length, "km", KnownUnits.Kilometre);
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
            var code = UnitCode.Parse(text);
            Assert.Equal(text, code.Text);
            Assert.Equal(expected.Code, code);
            Assert.Equal(kind, expected.Kind);
            Assert.Equal(conversion, expected.ConversionKind);
            Assert.Same(expected, UnitCatalogue.Default.Resolve(kind, code));
            Assert.True(UnitCatalogue.Default.TryResolve(kind, code, out var actual, out var error));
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
            Assert.NotEqual(UnitCode.Parse("MIN"), KnownUnits.Minute.Code);
            Assert.Equal("min", KnownUnits.Minute.Code.ToString());
            Assert.Same(KnownUnits.Minute, UnitCatalogue.Default.Resolve(QuantityKind.Duration, UnitCode.Parse("min")));
            Assert.Equal("lb", UnitOfMass.Pound.Abbreviation);
            Assert.Throws<NotSupportedException>(() =>
                UnitCatalogue.Default.Resolve(QuantityKind.Mass, UnitCode.Parse(UnitOfMass.Pound.Abbreviation)));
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
        Assert.False(UnitCatalogue.Default.TryResolve(QuantityKind.Mass, code, out var unit, out var error));
        Assert.Null(unit);
        Assert.Equal(UnitResolutionError.UnsupportedCode, error);
        Assert.Throws<NotSupportedException>(() => UnitCatalogue.Default.Resolve(QuantityKind.Mass, code));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("kg")]
    public void KnownCodeCannotBeUsedForAnotherKind(string text)
    {
        var code = UnitCode.Parse(text);
        Assert.False(UnitCatalogue.Default.TryResolve(QuantityKind.Duration, code, out var unit, out var error));
        Assert.Null(unit);
        Assert.Equal(UnitResolutionError.WrongKind, error);
        Assert.Throws<ArgumentException>(() => UnitCatalogue.Default.Resolve(QuantityKind.Duration, code));
    }
}
