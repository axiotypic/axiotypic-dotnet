// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;
using Axiotypic.Hashing;
using Axiotypic.Testing;

namespace Axiotypic.Globalization.Tests;

public class LanguageTagTests
{
    [Theory]
    [MemberData(nameof(ValidLanguageTags))]
    public void TryFromValue_accepts_valid_language_tags(string tag)
    {
        Assert.True(AsciiString.TryParse(tag, default, out var asciiTag));
        Assert.True(LanguageTag.TryFromValue(asciiTag, out _));
    }

    [Theory]
    [InlineData("x-a")]
    [InlineData("x-1")]
    [InlineData("X-A")]
    [InlineData("x-a-a")]
    [InlineData("en-a-foo-x-A-bar")]
    [InlineData("en-a-foo-X-A-bar")]
    [InlineData("de-1901-u-1901-1901")]
    [InlineData("sl-rozaj-biske-x-rozaj")]
    [InlineData("en-a-abcde-b-abcde")]
    [InlineData("abcde-abcde")]
    public void AcceptsPrivateUseAndRepeatedTextOutsideTheSameRole(string tag)
    {
        Assert.True(LanguageTag.TryParseInvariant(tag, out var parsed));
        Assert.Equal(tag, parsed.ToString());
        Assert.Equal(parsed, JsonSerializer.Deserialize<LanguageTag>($"\"{tag}\""));
    }

    [Theory]
    [InlineData("de-1901-1901")]
    [InlineData("de-DE-1901-1901")]
    [InlineData("sl-rozaj-biske-ROZAJ")]
    [InlineData("en-a-foo-A-bar")]
    [InlineData("en-a-foo-b-test-a-bar")]
    [InlineData("en-1-foo-1-bar")]
    public void RejectsRepeatedVariantsAndExtensionSingletons(string tag)
    {
        Assert.False(LanguageTag.TryParseInvariant(tag, out _));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<LanguageTag>($"\"{tag}\""));
    }

    // https://www.iana.org/assignments/language-subtag-registry, type "grandfathered".
    [Theory]
    [InlineData("art-lojban")]
    [InlineData("cel-gaulish")]
    [InlineData("en-GB-oed")]
    [InlineData("i-ami")]
    [InlineData("i-bnn")]
    [InlineData("i-default")]
    [InlineData("i-enochian")]
    [InlineData("i-hak")]
    [InlineData("i-klingon")]
    [InlineData("i-lux")]
    [InlineData("i-mingo")]
    [InlineData("i-navajo")]
    [InlineData("i-pwn")]
    [InlineData("i-tao")]
    [InlineData("i-tay")]
    [InlineData("i-tsu")]
    [InlineData("no-bok")]
    [InlineData("no-nyn")]
    [InlineData("sgn-BE-FR")]
    [InlineData("sgn-BE-NL")]
    [InlineData("sgn-CH-DE")]
    [InlineData("zh-guoyu")]
    [InlineData("zh-hakka")]
    [InlineData("zh-min")]
    [InlineData("zh-min-nan")]
    [InlineData("zh-xiang")]
    public void AcceptsGrandfatheredTagsInAnyCase(string tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        Assert.True(LanguageTag.TryParseInvariant(tag, out _));
        Assert.True(LanguageTag.TryParseInvariant(tag.ToUpperInvariant(), out _));
        Assert.False(LanguageTag.TryParseInvariant($"{tag}-", out _));
    }

    [Theory]
    [InlineData("aaa-bbb-ccc-ddd-Latn-001-abcde-1abc")] // Every kind of subtag before an extension, in order.
    [InlineData("abcd-Latn-GB")]
    [InlineData("abcdefgh-GB")]
    [InlineData("en-abcdefgh")]
    [InlineData("en-0-ab-9-12345678")]
    [InlineData("en-a-bb-cc-b-dd-x-y")]
    public void AcceptsEachSubtagInItsPlace(string tag)
    {
        Assert.True(LanguageTag.TryParseInvariant(tag, out _));
    }

    [Theory]
    [InlineData("aaa-bbb-ccc-ddd-eee")] // At most three extended language subtags,
    [InlineData("abcd-efg")] // and only after two or three letters.
    [InlineData("en-Latn-Cyrl")]
    [InlineData("en-GB-Latn")]
    [InlineData("en-GB-US")]
    [InlineData("en-1901-GB")]
    [InlineData("en-a-bb-x")]
    [InlineData("en-a-b-cc")] // A singleton needs a subtag of its own.
    [InlineData("en-a-x-bb")]
    [InlineData("en-a")]
    [InlineData("en-x")]
    [InlineData("en-1")]
    [InlineData("en-a1")]
    [InlineData("en-a11")]
    [InlineData("en-abc1")] // A variant of four characters starts with a digit.
    [InlineData("a1-GB")]
    [InlineData("1234-GB")]
    [InlineData("abcdefghi")]
    [InlineData("en-abcdefghi")]
    [InlineData("x-abcdefghi")]
    [InlineData("-en-US")]
    [InlineData("en-US-")]
    [InlineData("en--US")]
    [InlineData("i-other")]
    [InlineData("en-GB-oed-x-a")]
    public void RejectsSubtagsOutOfPlace(string tag)
    {
        Assert.False(LanguageTag.TryParseInvariant(tag, out _));
    }

    [Fact]
    public void IsValidValue_RejectsBytesThatAreNotAscii()
    {
        Assert.False(LanguageTag.IsValidValue("zh-Han\u00e9"u8));
        Assert.False(LanguageTag.IsValidValue("en-x-\u212a"u8));
    }

    [Theory]
    [InlineData("a-a")]
    [InlineData("x-!")]
    [InlineData("error/")]
    [InlineData("en-US\n")]
    [InlineData("en/gb")]
    public void TryFromValue_fails_with_invalid_language_tags(string tag)
    {
        Assert.True(AsciiString.TryParse(tag, default, out var asciiTag));
        Assert.False(LanguageTag.TryFromValue(asciiTag, out _));
    }

    [Theory]
    [MemberData(nameof(ValidLanguageTags))]
    public void Parse_succeeds_with_valid_language_tags(string tag)
    {
        var langTag = LanguageTag.ParseInvariant(tag);
        Assert.Equal(tag, langTag.ToString());
    }

    [Theory]
    [MemberData(nameof(ValidLanguageTags))]
    public void Serialize_to_json_string(string tag)
    {
        var json = JsonSerializer.Serialize(LanguageTag.ParseInvariant(tag));
        Assert.Equal($"\"{tag}\"", json);
    }

    [Theory]
    [MemberData(nameof(ValidLanguageTags))]
    public void Deserialize_from_json_string(string tag)
    {
        var langTag = JsonSerializer.Deserialize<LanguageTag>($"\"{tag}\"");
        Assert.Equal(LanguageTag.ParseInvariant(tag), langTag);
    }

    [Theory]
    [InlineData("en-GB", "en")]
    [InlineData("en", "en")]
    [InlineData("zh-CN", "zh")]
    [InlineData("zh", "zh")]
    [InlineData("uz-Latn-UZ", "uz")]
    [InlineData("x-custom", "x-custom")]
    public void GetLanguagePart(string code, string part)
    {
        Assert.Equal(part, LanguageTag.ParseInvariant(code).GetLanguagePart().ToString());
    }

    public static TheoryData<string> ValidLanguageTags { get; } =
    [
        "af",
        "af-ZA",
        "am",
        "am-ET",
        "ar",
        "ar-AE",
        "ar-BH",
        "ar-DZ",
        "ar-EG",
        "ar-IQ",
        "ar-JO",
        "ar-KW",
        "ar-LB",
        "ar-LY",
        "ar-MA",
        "ar-OM",
        "ar-QA",
        "ar-SA",
        "ar-SY",
        "ar-TN",
        "ar-YE",
        "arn",
        "arn-CL",
        "as",
        "as-IN",
        "az",
        "az-Arab",
        "az-Cyrl",
        "az-Cyrl-AZ",
        "az-Latn",
        "az-Latn-AZ",
        "ba",
        "ba-RU",
        "be",
        "be-BY",
        "bg",
        "bg-BG",
        "bn",
        "bn-BD",
        "bn-IN",
        "bo",
        "bo-CN",
        "br",
        "br-FR",
        "bs",
        "bs-Cyrl",
        "bs-Cyrl-BA",
        "bs-Latn",
        "bs-Latn-BA",
        "ca",
        "ca-ES",
        "co",
        "co-FR",
        "cs",
        "cs-CZ",
        "cy",
        "cy-GB",
        "da",
        "da-DK",
        "de",
        "de-AT",
        "de-CH",
        "de-DE",
        "de-LI",
        "de-LU",
        "dsb",
        "dsb-DE",
        "dv",
        "dv-MV",
        "el",
        "el-GR",
        "en",
        "en-029",
        "en-AU",
        "en-BZ",
        "en-CA",
        "en-GB",
        "en-IE",
        "en-IN",
        "en-JM",
        "en-MY",
        "en-NZ",
        "en-PH",
        "en-SG",
        "en-TT",
        "en-US",
        "en-ZA",
        "en-ZW",
        "es",
        "es-AR",
        "es-BO",
        "es-CL",
        "es-CO",
        "es-CR",
        "es-DO",
        "es-EC",
        "es-ES",
        "es-GT",
        "es-HN",
        "es-MX",
        "es-NI",
        "es-PA",
        "es-PE",
        "es-PR",
        "es-PY",
        "es-SV",
        "es-US",
        "es-UY",
        "es-VE",
        "et",
        "et-EE",
        "eu",
        "eu-ES",
        "fa",
        "fa-IR",
        "ff",
        "fi",
        "fi-FI",
        "fil",
        "fil-PH",
        "fo",
        "fo-FO",
        "fr",
        "fr-BE",
        "fr-CA",
        "fr-CH",
        "fr-FR",
        "fr-LU",
        "fr-MC",
        "fy",
        "fy-NL",
        "ga",
        "ga-IE",
        "gd",
        "gd-GB",
        "gl",
        "gl-ES",
        "gn",
        "gsw",
        "gsw-FR",
        "gu",
        "gu-IN",
        "ha",
        "ha-Latn",
        "ha-Latn-NG",
        "he",
        "he-IL",
        "hi",
        "hi-IN",
        "hr",
        "hr-BA",
        "hr-HR",
        "hsb",
        "hsb-DE",
        "hu",
        "hu-HU",
        "hy",
        "hy-AM",
        "id",
        "id-ID",
        "ig",
        "ig-NG",
        "ii",
        "ii-CN",
        "is",
        "is-IS",
        "it",
        "it-CH",
        "it-IT",
        "iu",
        "iu-Cans",
        "iu-Cans-CA",
        "iu-Latn",
        "iu-Latn-CA",
        "ja",
        "ja-JP",
        "jv",
        "ka",
        "ka-GE",
        "kk",
        "kk-KZ",
        "kl",
        "kl-GL",
        "km",
        "km-KH",
        "kn",
        "kn-IN",
        "ko",
        "ko-KR",
        "kok",
        "kok-IN",
        "ku",
        "ky",
        "ky-KG",
        "lb",
        "lb-LU",
        "lo",
        "lo-LA",
        "lt",
        "lt-LT",
        "lv",
        "lv-LV",
        "mg",
        "mi",
        "mi-NZ",
        "mk",
        "mk-MK",
        "ml",
        "ml-IN",
        "mn",
        "mn-Cyrl",
        "mn-MN",
        "mn-Mong",
        "mn-Mong-CN",
        "moh",
        "moh-CA",
        "mr",
        "mr-IN",
        "ms",
        "ms-BN",
        "ms-MY",
        "mt",
        "mt-MT",
        "my",
        "nb",
        "nb-NO",
        "ne",
        "ne-NP",
        "nl",
        "nl-BE",
        "nl-NL",
        "nn",
        "nn-NO",
        "no",
        "nso",
        "nso-ZA",
        "oc",
        "oc-FR",
        "om",
        "or",
        "or-IN",
        "pa",
        "pa-IN",
        "pl",
        "pl-PL",
        "prs",
        "prs-AF",
        "ps",
        "ps-AF",
        "pt",
        "pt-BR",
        "pt-PT",
        "qut",
        "qut-GT",
        "quz",
        "quz-BO",
        "quz-EC",
        "quz-PE",
        "rm",
        "rm-CH",
        "ro",
        "ro-RO",
        "ru",
        "ru-RU",
        "rw",
        "rw-RW",
        "sa",
        "sa-IN",
        "sah",
        "sah-RU",
        "sd",
        "se",
        "se-FI",
        "se-NO",
        "se-SE",
        "si",
        "si-LK",
        "sk",
        "sk-SK",
        "sl",
        "sl-SI",
        "sma",
        "sma-NO",
        "sma-SE",
        "smj",
        "smj-NO",
        "smj-SE",
        "smn",
        "smn-FI",
        "sms",
        "sms-FI",
        "sn",
        "so",
        "sq",
        "sq-AL",
        "sr",
        "sr-Cyrl",
        "sr-Cyrl-BA",
        "sr-Cyrl-CS",
        "sr-Cyrl-ME",
        "sr-Cyrl-RS",
        "sr-Latn",
        "sr-Latn-BA",
        "sr-Latn-CS",
        "sr-Latn-ME",
        "sr-Latn-RS",
        "st",
        "sv",
        "sv-FI",
        "sv-SE",
        "sw",
        "sw-KE",
        "syr",
        "syr-SY",
        "ta",
        "ta-IN",
        "te",
        "te-IN",
        "tg",
        "tg-Cyrl",
        "tg-Cyrl-TJ",
        "th",
        "th-TH",
        "ti",
        "tk",
        "tk-TM",
        "tn",
        "tn-ZA",
        "tr",
        "tr-TR",
        "ts",
        "tt",
        "tt-RU",
        "tzm",
        "tzm-Latn",
        "tzm-Latn-DZ",
        "ug",
        "ug-CN",
        "uk",
        "uk-UA",
        "ur",
        "ur-PK",
        "uz",
        "uz-Cyrl",
        "uz-Cyrl-UZ",
        "uz-Latn",
        "uz-Latn-UZ",
        "vi",
        "vi-VN",
        "wo",
        "wo-SN",
        "xh",
        "xh-ZA",
        "yo",
        "yo-NG",
        "zh",
        "zh-CN",
        "zh-HK",
        "zh-Hans",
        "zh-Hant",
        "zh-MO",
        "zh-SG",
        "zh-TW",
        "zu",
        "zu-ZA",
    ];

    [Theory]
    [MemberData(nameof(ValidLanguageTags))]
    public void TryParseAcceptsValidTags(string tag)
    {
        Assert.True(LanguageTag.TryParse(tag, CultureInfo.InvariantCulture, out var result));
        Assert.Equal(tag, result.ToString());
    }

    [Theory]
    [MemberData(nameof(ValidLanguageTags))]
    public void Equal_Equivalent_Languages(string tag)
    {
        Assert.Equal(LanguageTag.ParseInvariant(tag), LanguageTag.ParseInvariant(tag));
    }

    [Theory]
    [MemberData(nameof(ValidLanguageTags))]
    public void Equal_Equivalent_Languages_case_different(string tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        Assert.Equal(LanguageTag.ParseInvariant(tag), LanguageTag.ParseInvariant(tag.ToUpperInvariant()));
    }

    [Fact]
    public void DistinctLanguageTagsRemainDistinct()
    {
        Assert.NotEqual(LanguageTag.English, LanguageTag.EnglishUk);
        Assert.NotEqual(LanguageTag.EnglishUs, LanguageTag.EnglishUk);
    }

    [Theory]
    [MemberData(nameof(ValidLanguageTags))]
    public void GetHashCode_Equivalent_Languages(string tag)
    {
        Assert.Equal(LanguageTag.ParseInvariant(tag).GetHashCode(), LanguageTag.ParseInvariant(tag).GetHashCode());
    }

    [Theory]
    [MemberData(nameof(ValidLanguageTags))]
    public void GetHashCode_Equivalent_Languages_case_different(string tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        Assert.Equal(LanguageTag.ParseInvariant(tag).GetHashCode(), LanguageTag.ParseInvariant(tag.ToUpperInvariant()).GetHashCode());
    }

    [Theory]
    [MemberData(nameof(ValidLanguageTags))]
    public void ToString_as_initialized(string tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        Assert.Equal(tag.ToLowerInvariant(), LanguageTag.ParseInvariant(tag.ToLowerInvariant()).ToString());
    }

    [Theory]
    [MemberData(nameof(ValidLanguageTags))]
    public void ToString_formatted(string tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        Assert.Equal(tag, LanguageTag.ParseInvariant(tag.ToLowerInvariant()).ToStringFormatted());
    }

    [Fact]
    public void Parse_WithNullString_ShouldThrowArgumentNull()
    {
        static void Parse()
        {
            _ = LanguageTag.ParseInvariant(null!);
        }

        _ = Assert.Throws<ArgumentNullException>(Parse);
    }

    [Fact]
    public void Parse_WithInvalidCode_ShouldThrowFormatException()
    {
        const string code = "invalid1";

        static void Parse()
        {
            _ = LanguageTag.ParseInvariant(code);
        }

        _ = Assert.Throws<FormatException>(Parse);
    }

    [Fact]
    public void TryParse_WithInvalidCode_ShouldReturnFalse()
    {
        const string code = "invalid1";

        var success = LanguageTag.TryParse(code, null, out var result);

        Assert.False(success);
        Assert.Equal(default, result);
    }

    [Fact]
    public void TryParse_WithEmptySpan_ShouldReturnFalseAndDefaultResult()
    {
        var success = LanguageTag.TryParse(Span<char>.Empty, null, out var result);

        Assert.False(success);
        Assert.Equal(default, result);
    }

    [Fact]
    public void TryParse_WithNullString_ShouldReturnFalseAndDefaultResult()
    {
        var success = LanguageTag.TryParse(null, out var result);

        Assert.False(success);
        Assert.Equal(default, result);
    }

    [Fact]
    public void TryFormat_WithInvalidBuffer_ShouldReturnFalse()
    {
        var countryCode = LanguageTag.EnglishUk;
        Span<char> destination = stackalloc char[1];

        var result = countryCode.TryFormat(destination, out var charsWritten, null, null);

        Assert.False(result);
        Assert.Equal(0, charsWritten);
    }

    [Theory]
    [InlineData("X")]
    [InlineData("NN")]
    [InlineData("GG")]
    public void TryFormat_WithUnknownFormat_ThrowsWhateverTheBufferLength(string format)
    {
        _ = Assert.Throws<FormatException>(() => LanguageTag.EnglishUk.ToString(format, null));

        foreach (var length in new[] { 0, 1, LanguageTag.MaxLength })
        {
            var characters = Assert.Throws<FormatException>(
                () => LanguageTag.EnglishUk.TryFormat(new char[length], out _, format, null));
            var bytes = Assert.Throws<FormatException>(
                () => LanguageTag.EnglishUk.TryFormat(new byte[length], out _, format, null));

            Assert.Equal(characters.Message, bytes.Message);
        }
    }

    [Fact]
    public void TryFormat_WithValidBuffer_ShouldFormatCorrectly()
    {
        var code = LanguageTag.EnglishUk;
        Span<char> buffer = stackalloc char[5];

        var success = code.TryFormat(buffer, out var charsWritten, default, default);

        Assert.True(success);
        Assert.Equal(5, charsWritten);
        Assert.Equal("en-GB", buffer.ToString());
    }

    [Theory]
    [InlineData("en-gb", "N", "en-GB")]
    [InlineData("ZH-hAnt-tw", "n", "zh-Hant-TW")]
    [InlineData("en-CA-u-ca-x-GB", "N", "en-CA-u-ca-x-gb")]
    [InlineData("X-A", "N", "x-a")]
    [InlineData("en-gb", "", "en-gb")]
    [InlineData("en-gb", "U", "EN-GB")]
    [InlineData("en-GB", "L", "en-gb")]
    [InlineData("EN-A-BB-X-ZZZZ", "N", "en-a-bb-x-zzzz")]
    [InlineData("AAA-BBBB-CC-1234-X-YY", "N", "aaa-Bbbb-CC-1234-x-yy")]
    [InlineData("I-KLINGON", "N", "i-klingon")]
    [InlineData("SR-LATN-RS", "n", "sr-Latn-RS")]
    [InlineData("EN-X-ABCDEFGH-ABCDEFGH-ABCDEFGH-ABC", "N", "en-x-abcdefgh-abcdefgh-abcdefgh-abc")]
    public void FormatsCharactersAndUtf8Identically(string input, string format, string expected)
    {
        var tag = LanguageTag.ParseInvariant(input);
        Span<char> characters = stackalloc char[tag.Length];
        Span<byte> bytes = stackalloc byte[tag.Length];

        Assert.True(tag.TryFormat(characters, out var charsWritten, format, CultureInfo.InvariantCulture));
        Assert.True(tag.TryFormat(bytes, out var bytesWritten, format, CultureInfo.InvariantCulture));
        Assert.Equal(tag.Length, charsWritten);
        Assert.Equal(charsWritten, bytesWritten);
        Assert.Equal(expected, characters.ToString());
        Assert.Equal(expected, Encoding.UTF8.GetString(bytes));
    }

    [Theory]
    [InlineData("G")]
    [InlineData("g")]
    public void GeneralFormatKeepsTheOriginalCase(string format)
    {
        // The case differs from the lowercase, uppercase and RFC 5646 forms.
        const string Text = "eN-lATN-gB";
        var tag = LanguageTag.ParseInvariant(Text);
        Span<char> characters = stackalloc char[Text.Length];
        Span<byte> bytes = stackalloc byte[Text.Length];

        Assert.Equal(Text, tag.ToString(format, CultureInfo.InvariantCulture));
        Assert.Equal(tag.ToString(), tag.ToString(format, CultureInfo.InvariantCulture));

        Assert.True(tag.TryFormat(characters, out var written, format, CultureInfo.InvariantCulture));
        Assert.Equal(Text.Length, written);
        Assert.Equal(Text, characters.ToString());

        Assert.True(tag.TryFormat(bytes, out written, format, CultureInfo.InvariantCulture));
        Assert.Equal(Text.Length, written);
        Assert.True(bytes.SequenceEqual("eN-lATN-gB"u8));
    }

    [Theory]
    [InlineData("")]
    [InlineData("G")]
    [InlineData("g")]
    public void EmptyTagFormatsIntoEmptyDestination(string format)
    {
        var tag = default(LanguageTag);

        Assert.Equal(string.Empty, tag.ToString(format, CultureInfo.InvariantCulture));
        Assert.True(tag.TryFormat(Span<char>.Empty, out var charsWritten, format, CultureInfo.InvariantCulture));
        Assert.True(tag.TryFormat(Span<byte>.Empty, out var bytesWritten, format, CultureInfo.InvariantCulture));
        Assert.Equal(0, charsWritten);
        Assert.Equal(0, bytesWritten);
    }

    [Fact]
    public void NormalizedFormatRejectsShortBuffersWithoutWriting()
    {
        Span<char> characters = stackalloc char[4];
        Span<byte> bytes = stackalloc byte[4];
        characters.Fill('?');
        bytes.Fill((byte)'?');
        var tag = LanguageTag.EnglishUk;
        Assert.False(tag.TryFormat(characters, out var charsWritten, "N", CultureInfo.InvariantCulture));
        Assert.False(tag.TryFormat(bytes, out var bytesWritten, "N", CultureInfo.InvariantCulture));
        Assert.Equal(0, charsWritten);
        Assert.Equal(0, bytesWritten);
        Assert.Equal("????", characters.ToString());
        Assert.True(bytes.SequenceEqual("????"u8));
    }

    // https://www.rfc-editor.org/rfc/rfc5646.html#appendix-A
    [Theory]
    [InlineData("en")]
    [InlineData("en-CA-x-ca")]
    [InlineData("en-CA-x-foo-ca")]
    [InlineData("i-klingon")]
    [InlineData("x-whatever")]
    [InlineData("x-ab")]
    [InlineData("x-latn")]
    [InlineData("sgn-BE-FR")]
    [InlineData("az-Latn-x-latn")]
    [InlineData("zh-cmn-Hans-CN")]
    [InlineData("zh-Hans-CN")]
    [InlineData("sl-rozaj-biske")]
    [InlineData("de-CH-1901")]
    [InlineData("sl-IT-nedis")]
    [InlineData("de-CH-x-phonebk")]
    [InlineData("az-Arab-x-aze-derbend")]
    [InlineData("qaa-Qaaa-QM-x-southern")]
    public void ToStringFormatted_WithCodeWithManyParts_ShouldReturnCorrect(string expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var code = LanguageTag.ParseInvariant(expected.ToLowerInvariant());

        var result = code.ToStringFormatted();

        Assert.Equal(expected, result);
    }

    [Fact]
    public void ValidationHonorsTheLengthLimitForAsciiCharactersAndBytes()
    {
        var tag = (AsciiString)"en-x-abcdefgh-abcdefgh-abcdefgh-abc";
        Assert.Equal(LanguageTag.MaxLength, tag.Length);
        Assert.True(LanguageTag.IsValidValue(tag.AsSpan()));
        Assert.True(LanguageTag.IsValidValue(tag.AsBytes()));

        var longer = (AsciiString)"en-x-abcdefgh-abcdefgh-abcdefgh-abcd";
        Assert.False(LanguageTag.IsValidValue(longer.AsSpan()));
        Assert.False(LanguageTag.IsValidValue(longer.AsBytes()));
    }

    [Fact]
    public void FactoriesPreserveCaseAtTheLengthLimit()
    {
        const string Text = "EN-x-abcdefgh-abcdefgh-abcdefgh-AbC";
        Assert.Equal(LanguageTag.MaxLength, Text.Length);
        Assert.Equal(Text, LanguageTag.FromString(Text).ToString());
        Assert.Equal(Text, LanguageTag.FromCharSpan(Text).ToString());
        Assert.Equal(Text, LanguageTag.FromByteSpan(Encoding.ASCII.GetBytes(Text)).ToString());
    }

    [Theory]
    [InlineData("en_US")]
    [InlineData("en-x-abcdefgh-abcdefgh-abcdefgh-abcd")]
    public void FactoriesNameTheInvalidArgument(string languageTag)
    {
        ArgumentNullException.ThrowIfNull(languageTag);
        var bytes = Encoding.ASCII.GetBytes(languageTag);
        _ = Assert.Throws<ArgumentOutOfRangeException>(nameof(languageTag), () => LanguageTag.FromString(languageTag));
        _ = Assert.Throws<ArgumentOutOfRangeException>(nameof(languageTag), () => LanguageTag.FromCharSpan(languageTag));
        _ = Assert.Throws<ArgumentOutOfRangeException>(nameof(languageTag), () => LanguageTag.FromByteSpan(bytes));
    }

    [Theory]
    [InlineData("fr-\u00e9")]
    [InlineData("en-x-abcdefgh-abcdefgh-abcdefgh-abc\u00e9")]
    public void FactoriesReportNonAsciiEvenBeyondTheLengthLimit(string languageTag)
    {
        ArgumentNullException.ThrowIfNull(languageTag);
        var bytes = Encoding.UTF8.GetBytes(languageTag);
        _ = Assert.Throws<FormatException>(() => LanguageTag.FromString(languageTag));
        _ = Assert.Throws<FormatException>(() => LanguageTag.FromCharSpan(languageTag));
        _ = Assert.Throws<FormatException>(() => LanguageTag.FromByteSpan(bytes));
    }

    [Fact]
    public void FactoriesRejectOversizedInputWithoutCopyingIt()
    {
        var text = new string('a', 256 * 1024);
        var bytes = Encoding.ASCII.GetBytes(text);
        var before = AllocationCounter.Start();
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => LanguageTag.FromString(text));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => LanguageTag.FromCharSpan(text));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => LanguageTag.FromByteSpan(bytes));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Allow room for the exceptions, but less than one copy of the input.
        Assert.True(allocated < bytes.Length, $"Allocated {allocated} bytes.");
    }

    [Fact]
    public void LanguagePartIgnoresCaseAndRegion()
    {
        var tag = LanguageTag.FromString("EN-gb");
        Assert.True(tag.LanguagePartEquals(LanguageTag.EnglishUs));
        Assert.False(tag.LanguagePartEquals(LanguageTag.FromString("fr-CA")));
        Assert.False(tag.LanguagePartEquals(LanguageTag.FromString("eng")));
    }

    [Fact]
    public void FromCultureInfo_WithValid_ShouldReturnCorrectCode()
    {
        var ci = new CultureInfo("en-IE");

        var code = LanguageTag.FromCultureInfo(ci);

        Assert.Equal(LanguageTag.EnglishIreland, code);
    }

    [Theory]
    [InlineData("de_phoneboo")] // the name that .NET on Linux gives de-u-co-phonebk
    [InlineData("en_US")]
    [InlineData("fr-\u00e9")]
    [InlineData("en-x-abcdefgh-abcdefgh-abcdefgh-abcd")] // 36 characters
    public void FromCultureInfo_WhenTheNameIsNotATag_Throws(string name)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>("cultureInfo", () => LanguageTag.FromCultureInfo(new NamedCulture(name)));
    }

    // The names of real cultures depend on the host.
    private sealed class NamedCulture(string name) : CultureInfo("")
    {
        public override string Name { get; } = name;
    }

    [Theory]
    [InlineData("en-gb", "en-GB")]
    [InlineData("und", "")]
    public void GetCultureInfo_ReturnsTheCulture(string tag, string expected)
    {
        Assert.Equal(expected, LanguageTag.FromString(tag).GetCultureInfo().Name);
    }

    [Theory]
    [InlineData("zh-hant-tw")]
    [InlineData("en-x-custom")]
    public void GetCultureInfo_WhenTheNameDependsOnTheHost_ReturnsWhatDotNetHas(string tag)
    {
        Assert.Equal(CultureInfo.GetCultureInfo(tag), LanguageTag.FromString(tag).GetCultureInfo());
    }

    [Fact]
    public void Default_IsEmptyTextThatJsonRefusesToWriteOrRead()
    {
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(default(LanguageTag)));
        Assert.Equal("", default(LanguageTag).ToString());
        Assert.False(LanguageTag.TryParse("", CultureInfo.InvariantCulture, out _));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<LanguageTag>("\"\""));
    }

    [Fact]
    public void FromCultureInfo_WithInvariantCulture_ReturnsUndetermined()
    {
        Assert.Equal("und", LanguageTag.FromCultureInfo(CultureInfo.InvariantCulture).ToString());
    }

    [Fact]
    public void Equal_operator_when_case_different()
    {
        var t1 = LanguageTag.ParseInvariant("en-GB");
        var t2 = LanguageTag.ParseInvariant("en-gb");
        Assert.True(t1 == t2);
        Assert.Equal(t1.GetRepeatableHashCode(), t2.GetRepeatableHashCode());
    }

    [Theory]
    [InlineData("EN-GB")]
    [InlineData("zh-Hant-TW")]
    [InlineData("EN-X-ABCDEFGH-ABCDEFGH-ABCDEFGH-ABC")]
    public void GetRepeatableHashCode_HashesTheLowerCaseBytes(string tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        var lower = Encoding.ASCII.GetBytes(tag.ToLowerInvariant());

        Assert.Equal(
            RepeatableHash64Provider.Default.GetRepeatableHashCode(lower),
            LanguageTag.ParseInvariant(tag).GetRepeatableHashCode());
        Assert.Equal(
            RepeatableHash64Provider.Default.GetRepeatableHashCode(ReadOnlySpan<byte>.Empty),
            default(LanguageTag).GetRepeatableHashCode());
    }

    [Fact]
    public void GetLanguagePart_HandlesEmptyAndGrandfatheredTags()
    {
        var empty = default(LanguageTag);
        Assert.True(empty.GetLanguagePartSpan().IsEmpty);
        Assert.Equal(default(LanguageTag), empty.GetLanguagePart());
        Assert.True(empty.LanguagePartEquals(empty));
        Assert.False(empty.LanguagePartEquals(LanguageTag.EnglishIreland));
        Assert.False(LanguageTag.EnglishIreland.LanguagePartEquals(empty));

        var grandfathered = LanguageTag.ParseInvariant("i-klingon");
        Assert.Equal(9, grandfathered.GetLanguagePartSpan().Length);
        Assert.Equal("i-klingon", grandfathered.GetLanguagePart().ToString());
        Assert.True(grandfathered.LanguagePartEquals(LanguageTag.ParseInvariant("I-KLINGON")));
    }

    [Theory]
    [InlineData("en-a-bb-bb-bb-bb-bb-bb-bb-bb-bb-!")]
    [InlineData("x-a-a-a-a-a-a-a-a-a-a-a-a-a-a-a-!")]
    public void IsValidValue_AdversarialRepeatedSubtags_ReturnsFalsePromptly(string tag)
    {
        Assert.True(AsciiString.TryParse(tag, CultureInfo.InvariantCulture, out var ascii));
        Assert.False(LanguageTag.IsValidValue(ascii));
    }
}
