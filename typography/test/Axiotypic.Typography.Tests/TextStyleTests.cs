// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Tests;

public class TextStyleTests
{
    private static readonly FontFace s_face = TestFont.Load("NotoSans-Regular.ttf");

    [Fact]
    public void AStyleStartsWithTheUsualChoices()
    {
        var style = new TextStyle(s_face, 10.5);

        Assert.Same(s_face, style.Face);
        Assert.Equal(10.5, style.Size);
        Assert.Equal(UnsupportedText.Reject, style.UnsupportedText);
        Assert.Null(style.Language);
        Assert.Empty(style.Features);
        Assert.Empty(new TextStyle(s_face, 1) { Features = default }.Features);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ASizeIsPositiveAndFinite(double size)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TextStyle(s_face, size));
    }

    [Fact]
    public void AStyleNeedsAFont()
    {
        Assert.Throws<ArgumentNullException>(() => new TextStyle(null!, 1));
    }

    [Theory]
    [InlineData("sr")]
    [InlineData("sr-Cyrl-RS")]
    [InlineData("SR-cyrl-rs")]
    [InlineData("de-1996")]
    [InlineData("es-419")]
    [InlineData("zh-yue-Hant-HK")]
    [InlineData("de-1901-1996")]
    [InlineData("sr-x-test")]
    [InlineData("en-u-hc-h12-t-es-x-u-1")]
    [InlineData("x-test")]
    [InlineData("zz")] // Layout reports it, because the form is right.
    public void ALanguageHasTheFormOfALanguageTag(string language)
    {
        Assert.Equal(language, new TextStyle(s_face, 1) { Language = language }.Language);
    }

    [Theory]
    [InlineData("")]
    [InlineData("sr_RS")]
    [InlineData("sr-")]
    [InlineData("Serbian (Cyrillic)")]
    [InlineData("1996")]
    [InlineData("unreasonable")]
    [InlineData("s")]
    [InlineData("sr-x")] // Something has to follow the x.
    [InlineData("x")]
    [InlineData("en-u")]
    [InlineData("en-u-x-test")]
    [InlineData("en-u-1")]
    [InlineData("sr-RS-Cyrl")]
    [InlineData("sr-RS-RS")]
    [InlineData("sr-12")]
    [InlineData("s\u0440")]
    [InlineData("\u212Ao")] // The sign for kelvin, which some comparisons take for a k.
    [InlineData("sr\n")]
    public void OtherTextIsNotALanguage(string language)
    {
        Assert.Throws<ArgumentException>(() => new TextStyle(s_face, 1) { Language = language });
    }

    [Theory]
    [InlineData("tnum", 1, "pnum", 1, false)]
    [InlineData("onum", 1, "lnum", 1, false)]
    [InlineData("sups", 1, "subs", 1, false)]
    [InlineData("kern", 1, "kern", 0, false)]
    [InlineData("tnum", 1, "pnum", 0, true)]
    [InlineData("kern", 0, "kern", 0, true)]
    [InlineData("tnum", 1, "lnum", 1, true)]
    public void FeaturesDoNotContradictEachOther(string first, int firstValue, string second, int secondValue, bool isValid)
    {
        FontFeature[] features = [new(first, firstValue), new(second, secondValue)];

        if (isValid)
        {
            Assert.Equal(features, new TextStyle(s_face, 1) { Features = [.. features] }.Features);
        }
        else
        {
            Assert.Throws<ArgumentException>(() => new TextStyle(s_face, 1) { Features = [.. features] });
        }
    }

    [Fact]
    public void InvalidTagsAreNotCopiedIntoErrorMessages()
    {
        const string Tag = "a\nbc";
        var feature = Assert.Throws<ArgumentException>("tag", () => new FontFeature(Tag));
        var language = Assert.Throws<ArgumentException>("value", () => new TextStyle(s_face, 1) { Language = Tag });

        Assert.DoesNotContain(Tag, feature.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Tag, language.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFeatureHasATagAndAValue()
    {
        Assert.Equal(new FontFeature("tnum", 1), new FontFeature("tnum"));
        Assert.NotEqual(new FontFeature("tnum", 0), new FontFeature("tnum"));
        Assert.Throws<ArgumentNullException>(() => new FontFeature(null!));
        Assert.Throws<ArgumentException>(() => new FontFeature("tnums"));
        Assert.Throws<ArgumentException>(() => new FontFeature("tn\u00FCm"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FontFeature("tnum", -1));
        Assert.Throws<ArgumentException>(() => new TextStyle(s_face, 1) { Features = [null!] });
    }
}
