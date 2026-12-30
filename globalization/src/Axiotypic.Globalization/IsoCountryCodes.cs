// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;

namespace Axiotypic.Globalization;

/// <summary>
/// Provides sets of ISO 3166-1 country codes.
/// </summary>
/// <remarks>
/// The sets match ISO 3166-1 as of December 2026. They exclude withdrawn codes, such as <c>AN</c>, and exceptionally
/// reserved codes, such as <c>EU</c>.
/// </remarks>
public static class IsoCountryCodes
{
    /// <summary>
    /// Gets the set of officially assigned alpha-2 ASCII codes.
    /// </summary>
    public static readonly FrozenSet<AsciiChar2> OfficiallyAssignedAlpha2Ascii
        = LetterCodeIndex.Parse<AsciiChar2>(Iso3166.OfficiallyAssignedAlpha2).ToFrozenSet(AsciiChar2Comparer.IgnoreCase);

    /// <summary>
    /// Gets the set of user-assigned alpha-2 ASCII codes.
    /// </summary>
    public static readonly FrozenSet<AsciiChar2> UserAssignedAlpha2Ascii
        = LetterCodeIndex.Parse<AsciiChar2>(Iso3166.UserAssignedAlpha2).ToFrozenSet(AsciiChar2Comparer.IgnoreCase);

    /// <summary>
    /// Gets the set of officially assigned and user-assigned alpha-2 ASCII codes.
    /// </summary>
    public static readonly FrozenSet<AsciiChar2> AssignedAlpha2Ascii
        = OfficiallyAssignedAlpha2Ascii.Concat(UserAssignedAlpha2Ascii).ToFrozenSet(AsciiChar2Comparer.IgnoreCase);

    /// <summary>
    /// Gets the set of officially assigned alpha-3 codes.
    /// </summary>
    public static readonly FrozenSet<AsciiChar3> OfficiallyAssignedAlpha3Ascii
        = LetterCodeIndex.Parse<AsciiChar3>(Iso3166.OfficiallyAssignedAlpha3).ToFrozenSet(AsciiChar3Comparer.IgnoreCase);

    /// <summary>
    /// Gets the set of officially assigned ISO 3166-1 alpha-2 country codes as <see cref="CountryCode"/> values.
    /// </summary>
    public static readonly FrozenSet<CountryCode> OfficiallyAssignedAlpha2
        = OfficiallyAssignedAlpha2Ascii.Select(CountryCode.FromValue).ToFrozenSet();

    /// <summary>
    /// Gets the set of officially assigned ISO 3166-1 alpha-3 country codes as <see cref="CountryCode3"/> values.
    /// </summary>
    public static readonly FrozenSet<CountryCode3> OfficiallyAssignedAlpha3
        = OfficiallyAssignedAlpha3Ascii.Select(CountryCode3.FromValue).ToFrozenSet();
}
