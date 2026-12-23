// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;
using Axiotypic.Globalization.Text.Json;
using Axiotypic.Values.Primitives;

namespace Axiotypic.Globalization.Tests;

public class CountryCodeTests
{
    // Compared with codes listed here, apart from the library's own tables, so that an extra or missing code fails.
    [Fact]
    public void OfficiallyAssignedCodesMatchIso3166()
    {
        Assert.Equal(
            s_validCountryCodes,
            IsoCountryCodes.OfficiallyAssignedAlpha2Ascii.Select(code => code.ToString()).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void UserAssignedCodesMatchIso3166()
    {
        // ISO 3166-1 leaves AA, QM to QZ, XA to XZ and ZZ to users.
        string[] expected = ["AA", .. Codes('Q', 'M'), .. Codes('X', 'A'), "ZZ"];

        Assert.Equal(
            expected,
            IsoCountryCodes.UserAssignedAlpha2Ascii.Select(code => code.ToString()).Order(StringComparer.Ordinal));
        Assert.All(expected, code => Assert.Equal(code, CountryCode.ParseInvariant(code).ToString()));

        static IEnumerable<string> Codes(char first, char start)
        {
            return Enumerable.Range(start, 'Z' - start + 1).Select(second => $"{first}{(char)second}");
        }
    }

    [Fact]
    public void Serialize_deserialize()
    {
        var v1 = CountryCode.Canada;
        var json = JsonSerializer.Serialize(v1);
        Assert.Equal("\"CA\"", json);
        var v2 = JsonSerializer.Deserialize<CountryCode>(json);
        Assert.Equal(v1, v2);
    }

    [Fact]
    public void CanBeAJsonPropertyName()
    {
        var names = new Dictionary<CountryCode, string> { [CountryCode.UnitedKingdom] = "United Kingdom" };
        var json = JsonSerializer.Serialize(names);
        Assert.Equal("""{"GB":"United Kingdom"}""", json);
        Assert.Equal(names, JsonSerializer.Deserialize<Dictionary<CountryCode, string>>(json));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<CountryCode, string>>("""{"JJ":""}"""));
    }

    [Fact]
    public void CanBeAJsonPropertyNameWithItsStringConverterInTheOptions()
    {
        var options = new JsonSerializerOptions { Converters = { JsonStringCountryCodeConverter.Default } };
        var names = new Dictionary<CountryCode, string> { [CountryCode.UnitedKingdom] = "United Kingdom" };
        var json = JsonSerializer.Serialize(names, options);
        Assert.Equal("""{"GB":"United Kingdom"}""", json);
        Assert.Equal(names, JsonSerializer.Deserialize<Dictionary<CountryCode, string>>(json, options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<CountryCode, string>>("""{"JJ":""}""", options));
    }

    [Fact]
    public void ReadsTwoEscapedLetters()
    {
        Assert.Equal(CountryCode.UnitedKingdom, JsonSerializer.Deserialize<CountryCode>("\"\\u0067\\u0062\""));
    }

    [Fact]
    public void RejectsOversizedJsonAtTheLengthCheck()
    {
        var json = $"\"{new string('A', 65536)}\"";
        var error = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CountryCode>(json));
        Assert.Contains("too long", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheStringConverterRejectsLongTextWithoutCopyingIt(bool asPropertyName)
    {
        var text = new string('A', 1 << 20);
        var json = Encoding.UTF8.GetBytes(asPropertyName ? $$"""{"{{text}}":0}""" : $"\"{text}\"");
        var before = GC.GetAllocatedBytesForCurrentThread();
        _ = Assert.Throws<JsonException>(() =>
        {
            var reader = new Utf8JsonReader(json);
            _ = reader.Read();
            return asPropertyName && reader.Read()
                ? JsonStringCountryCodeConverter.Default.ReadAsPropertyName(ref reader, typeof(CountryCode), JsonSerializerOptions.Default)
                : JsonStringCountryCodeConverter.Default.Read(ref reader, typeof(CountryCode), JsonSerializerOptions.Default);
        });
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1 << 17);
    }

    [Theory]
    [InlineData("\"\\u0047BX\"")]
    [InlineData("\"JJ\"")] // well-formed but unassigned
    [InlineData("\"USA\"")]
    [InlineData("\"\"")]
    public void Deserialize_with_invalid_code_throws_JsonException(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CountryCode>(json));
    }

    [Fact]
    public void Valid_CountryCode_Parse()
    {
        foreach (var code in s_validCountryCodes)
        {
            var parsed = CountryCode.Parse(code, CultureInfo.InvariantCulture);
            Assert.Equal(code, parsed.ToString());
        }
    }

    [Fact]
    public void TryFormat_WithValidCode_ShouldReturnTrue()
    {
        var countryCode = CountryCode.India;
        Span<char> destination = stackalloc char[2];

        var result = countryCode.TryFormat(destination, out var charsWritten, null, null);

        Assert.True(result);
        Assert.Equal(2, charsWritten);
        Assert.Equal(countryCode.ToString(), new(destination));
    }

    [Fact]
    public void Parse_WithNullString_ShouldThrowArgumentException()
    {
        _ = Assert.Throws<ArgumentNullException>(() => CountryCode.Parse((string?)null!, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void TryFormat_WithInvalidBuffer_ShouldReturnFalse()
    {
        var countryCode = CountryCode.Australia;
        Span<char> destination = stackalloc char[1];

        var result = countryCode.TryFormat(destination, out var charsWritten, null, null);

        Assert.False(result);
        Assert.Equal(0, charsWritten);
    }

    [Fact]
    public void Default_ThrowsWhenRead()
    {
        var code = default(CountryCode);

        _ = Assert.Throws<InvalidOperationException>(() => code.ToString());
        _ = Assert.Throws<InvalidOperationException>(() => code.ToStringLower());
        _ = Assert.Throws<InvalidOperationException>(() => code.ToStringUpper());
        _ = Assert.Throws<InvalidOperationException>(() => code.ToCharArray());
        _ = Assert.Throws<InvalidOperationException>(() => code.ToAsciiChar2());
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(code));
        Assert.Equal(default, code);
        Assert.NotEqual(CountryCode.UnitedKingdom, code);
    }

    [Fact]
    public void EqualValuesAreEqual()
    {
        var v1 = CountryCode.Parse("GB", CultureInfo.InvariantCulture);
        var v2 = CountryCode.Parse(v1.ToString(), CultureInfo.InvariantCulture);
        Assert.Equal(v1, v2);
    }

    [Fact]
    public void EqualValuesAreEqual_case_insensitive()
    {
        var v1 = CountryCode.Parse("GB", CultureInfo.InvariantCulture);
        var v2 = CountryCode.Parse(v1.ToString().ToLowerInvariant(), CultureInfo.InvariantCulture);
        Assert.Equal(v1, v2);
    }

    [Fact]
    public void EqualValuesAsObjectsAreEqual()
    {
        var v1 = (object)CountryCode.Parse("GB", CultureInfo.InvariantCulture);
        var v2 = (object)CountryCode.Parse(v1.ToString()!, CultureInfo.InvariantCulture);
        Assert.Equal(v1, v2);
    }

    [Fact]
    public void EqualValuesAsObjectsAreEqual_case_insensitive()
    {
        var v1 = (object)CountryCode.Parse("gb", CultureInfo.InvariantCulture);
        var v2 = (object)CountryCode.Parse("GB", CultureInfo.InvariantCulture);
        Assert.Equal(v1, v2);
    }

    private static readonly string[] s_validCountryCodes =
    [
        "AD",
        "AE",
        "AF",
        "AG",
        "AI",
        "AL",
        "AM",
        "AO",
        "AQ",
        "AR",
        "AS",
        "AT",
        "AU",
        "AW",
        "AX",
        "AZ",
        "BA",
        "BB",
        "BD",
        "BE",
        "BF",
        "BG",
        "BH",
        "BI",
        "BJ",
        "BL",
        "BM",
        "BN",
        "BO",
        "BQ",
        "BR",
        "BS",
        "BT",
        "BV",
        "BW",
        "BY",
        "BZ",
        "CA",
        "CC",
        "CD",
        "CF",
        "CG",
        "CH",
        "CI",
        "CK",
        "CL",
        "CM",
        "CN",
        "CO",
        "CR",
        "CU",
        "CV",
        "CW",
        "CX",
        "CY",
        "CZ",
        "DE",
        "DJ",
        "DK",
        "DM",
        "DO",
        "DZ",
        "EC",
        "EE",
        "EG",
        "EH",
        "ER",
        "ES",
        "ET",
        "FI",
        "FJ",
        "FK",
        "FM",
        "FO",
        "FR",
        "GA",
        "GB",
        "GD",
        "GE",
        "GF",
        "GG",
        "GH",
        "GI",
        "GL",
        "GM",
        "GN",
        "GP",
        "GQ",
        "GR",
        "GS",
        "GT",
        "GU",
        "GW",
        "GY",
        "HK",
        "HM",
        "HN",
        "HR",
        "HT",
        "HU",
        "ID",
        "IE",
        "IL",
        "IM",
        "IN",
        "IO",
        "IQ",
        "IR",
        "IS",
        "IT",
        "JE",
        "JM",
        "JO",
        "JP",
        "KE",
        "KG",
        "KH",
        "KI",
        "KM",
        "KN",
        "KP",
        "KR",
        "KW",
        "KY",
        "KZ",
        "LA",
        "LB",
        "LC",
        "LI",
        "LK",
        "LR",
        "LS",
        "LT",
        "LU",
        "LV",
        "LY",
        "MA",
        "MC",
        "MD",
        "ME",
        "MF",
        "MG",
        "MH",
        "MK",
        "ML",
        "MM",
        "MN",
        "MO",
        "MP",
        "MQ",
        "MR",
        "MS",
        "MT",
        "MU",
        "MV",
        "MW",
        "MX",
        "MY",
        "MZ",
        "NA",
        "NC",
        "NE",
        "NF",
        "NG",
        "NI",
        "NL",
        "NO",
        "NP",
        "NR",
        "NU",
        "NZ",
        "OM",
        "PA",
        "PE",
        "PF",
        "PG",
        "PH",
        "PK",
        "PL",
        "PM",
        "PN",
        "PR",
        "PS",
        "PT",
        "PW",
        "PY",
        "QA",
        "RE",
        "RO",
        "RS",
        "RU",
        "RW",
        "SA",
        "SB",
        "SC",
        "SD",
        "SE",
        "SG",
        "SH",
        "SI",
        "SJ",
        "SK",
        "SL",
        "SM",
        "SN",
        "SO",
        "SR",
        "SS",
        "ST",
        "SV",
        "SX",
        "SY",
        "SZ",
        "TC",
        "TD",
        "TF",
        "TG",
        "TH",
        "TJ",
        "TK",
        "TL",
        "TM",
        "TN",
        "TO",
        "TR",
        "TT",
        "TV",
        "TW",
        "TZ",
        "UA",
        "UG",
        "UM",
        "US",
        "UY",
        "UZ",
        "VA",
        "VC",
        "VE",
        "VG",
        "VI",
        "VN",
        "VU",
        "WF",
        "WS",
        "YE",
        "YT",
        "ZA",
        "ZM",
        "ZW"
    ];

    [Fact]
    public void SeparatesUserAssignedAndOfficialCountryCodes()
    {
        var code = CountryCode.FromString("xk");
        Assert.Equal(CountryCode.Kosovo, code);
        Assert.Equal("XK", code.ToString());
        Assert.Contains(code.ToAsciiChar2(), IsoCountryCodes.UserAssignedAlpha2Ascii.AsEnumerable());
        Assert.DoesNotContain(code, IsoCountryCodes.OfficiallyAssignedAlpha2.AsEnumerable());
    }

    [Fact]
    public void FromAsciiChar2_ValidatesAndNormalizes()
    {
        Assert.Equal(CountryCode.UnitedKingdom, CountryCode.FromAsciiChar2(new AsciiChar2("gb")));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => CountryCode.FromAsciiChar2(new AsciiChar2("JJ")));
    }
}
