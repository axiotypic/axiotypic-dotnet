// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Globalization.EntityFrameworkCore.Tests;

public sealed class ValueConverterTests
{
    [Theory]
    [InlineData("GB", "GB")]
    [InlineData("gb", "GB")]
    public void Country_codes_are_stored_in_uppercase(string text, string stored)
    {
        AssertStored(CountryCodeToStringConverter.Default, CountryCode.ParseInvariant(text), stored);
    }

    [Fact]
    public void Three_letter_country_codes_are_stored_in_uppercase()
    {
        AssertStored(CountryCode3ToStringConverter.Default, CountryCode3.ParseInvariant("gbr"), "GBR");
    }

    [Fact]
    public void Currency_codes_are_stored_in_uppercase()
    {
        AssertStored(CurrencyCodeToStringConverter.Default, CurrencyCode.ParseInvariant("gbp"), "GBP");
    }

    [Fact]
    public void Language_codes_are_stored_in_lowercase()
    {
        AssertStored(LanguageCode2ToStringConverter.Default, LanguageCode2.ParseInvariant("EN"), "en");
    }

    [Theory]
    [InlineData("en-gb", "en-GB")]
    [InlineData("ZH-hant-tw", "zh-Hant-TW")]
    [InlineData("en", "en")]
    public void Language_tags_are_stored_in_conventional_case(string text, string stored)
    {
        AssertStored(LanguageTagToStringConverter.Default, LanguageTag.ParseInvariant(text), stored);
    }

    public static TheoryData<ValueConverter> TextConverters =>
    [
        CountryCodeToStringConverter.Default,
        CountryCode3ToStringConverter.Default,
        CurrencyCodeToStringConverter.Default,
        LanguageCode2ToStringConverter.Default,
        LanguageTagToStringConverter.Default,
    ];

    [Theory]
    [MemberData(nameof(TextConverters))]
    public void Text_that_is_not_a_code_throws(ValueConverter converter)
    {
        Assert.Throws<FormatException>(() => converter.ConvertFromProvider("?!"));
    }

    private static void AssertStored(ValueConverter converter, object value, string stored)
    {
        Assert.Equal(stored, converter.ConvertToProvider(value));
        Assert.Equal(value, converter.ConvertFromProvider(stored));
    }
}
