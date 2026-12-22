// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.Primitives;

namespace Axiotypic.Globalization.Tests;

public class CountryCode3Tests
{
    [Theory]
    [MemberData(nameof(OfficiallyAssignedAlpha3Codes))]
    public void TryFromValue_succeeds_for_officially_assigned(AsciiChar3 code)
    {
        Assert.True(CountryCode3.TryFromValue(code, out _));
    }

    [Fact]
    public void NormalisesLowerCaseAndRejectsUnassignedCodes()
    {
        Assert.Equal(CountryCode3.UnitedKingdom, CountryCode3.ParseInvariant("gbr"));
        Assert.False(CountryCode3.TryParse("ZZZ", CultureInfo.InvariantCulture, out _));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CountryCode3>("\"ZZZ\""));
    }

    // Listed here, apart from the library's own table, so that a wrong or missing code fails.
    private const string AssignedCodes =
        "ABW AFG AGO AIA ALA ALB AND ARE ARG ARM ASM ATA ATF ATG AUS AUT AZE BDI BEL BEN BES BFA BGD BGR BHR " +
        "BHS BIH BLM BLR BLZ BMU BOL BRA BRB BRN BTN BVT BWA CAF CAN CCK CHE CHL CHN CIV CMR COD COG COK COL " +
        "COM CPV CRI CUB CUW CXR CYM CYP CZE DEU DJI DMA DNK DOM DZA ECU EGY ERI ESH ESP EST ETH FIN FJI FLK " +
        "FRA FRO FSM GAB GBR GEO GGY GHA GIB GIN GLP GMB GNB GNQ GRC GRD GRL GTM GUF GUM GUY HKG HMD HND HRV " +
        "HTI HUN IDN IMN IND IOT IRL IRN IRQ ISL ISR ITA JAM JEY JOR JPN KAZ KEN KGZ KHM KIR KNA KOR KWT LAO " +
        "LBN LBR LBY LCA LIE LKA LSO LTU LUX LVA MAC MAF MAR MCO MDA MDG MDV MEX MHL MKD MLI MLT MMR MNE MNG " +
        "MNP MOZ MRT MSR MTQ MUS MWI MYS MYT NAM NCL NER NFK NGA NIC NIU NLD NOR NPL NRU NZL OMN PAK PAN PCN " +
        "PER PHL PLW PNG POL PRI PRK PRT PRY PSE PYF QAT REU ROU RUS RWA SAU SDN SEN SGP SGS SHN SJM SLB SLE " +
        "SLV SMR SOM SPM SRB SSD STP SUR SVK SVN SWE SWZ SXM SYC SYR TCA TCD TGO THA TJK TKL TKM TLS TON TTO " +
        "TUN TUR TUV TWN TZA UGA UKR UMI URY USA UZB VAT VCT VEN VGB VIR VNM VUT WLF WSM YEM ZAF ZMB ZWE";

    [Fact]
    public void AssignedCodesMatchIso3166()
    {
        Assert.Equal(
            AssignedCodes.Split(' '),
            IsoCountryCodes.OfficiallyAssignedAlpha3Ascii.Select(code => code.ToString()).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Serialize_deserialize()
    {
        var v1 = CountryCode3.Canada;
        var json = JsonSerializer.Serialize(v1);
        Assert.Equal("\"CAN\"", json);
        var v3 = JsonSerializer.Deserialize<CountryCode3>(json);
        Assert.Equal(v1, v3);
    }

    [Fact]
    public void Default_ThrowsWhenRead()
    {
        var code = default(CountryCode3);

        _ = Assert.Throws<InvalidOperationException>(() => code.ToString());
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(code));
        Assert.Equal(default, code);
        Assert.NotEqual(CountryCode3.UnitedKingdom, code);
    }

    public static TheoryData<AsciiChar3> OfficiallyAssignedAlpha3Codes
    {
        get
        {
            var data = new TheoryData<AsciiChar3>();
            foreach (var code in IsoCountryCodes.OfficiallyAssignedAlpha3Ascii)
            {
                data.Add(code);
            }
            return data;
        }
    }
}
