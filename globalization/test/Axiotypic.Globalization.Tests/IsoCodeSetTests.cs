// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Globalization.Tests;

/// <summary>
/// The value types look codes up in an index of their own, so these tests check that it agrees with the public sets.
/// </summary>
public class IsoCodeSetTests
{
    // Each letter in both cases, the characters next to them, and the character that a default value holds.
    private static readonly char[] s_characters = ['\0', .. Enumerable.Range('@', '{' - '@' + 1).Select(value => (char)value)];

    [Fact]
    public void TwoCharacterCodesAreValidOnlyIfTheirSetHasThem()
    {
        var codes = from c0 in s_characters from c1 in s_characters select new AsciiChar2(c0, c1);

        Assert.DoesNotContain(codes, code =>
            CountryCode.IsValidValue(code) != IsoCountryCodes.AssignedAlpha2Ascii.Contains(code)
            || LanguageCode2.IsValidValue(code) != IsoLanguageCodes.OfficiallyAssignedAlpha2Ascii.Contains(code));
    }

    [Fact]
    public void ThreeCharacterCodesAreValidOnlyIfTheirSetHasThem()
    {
        var codes = from c0 in s_characters from c1 in s_characters from c2 in s_characters select new AsciiChar3(c0, c1, c2);

        Assert.DoesNotContain(codes, code =>
            CountryCode3.IsValidValue(code) != IsoCountryCodes.OfficiallyAssignedAlpha3Ascii.Contains(code));
    }
}
