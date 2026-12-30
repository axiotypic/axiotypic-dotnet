// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;

namespace Axiotypic.Globalization;

/// <summary>
/// Provides sets of ISO 639-1 language codes.
/// </summary>
/// <remarks>The sets match ISO 639-1 as of December 2026. They exclude withdrawn codes, such as <c>sh</c>.</remarks>
public static class IsoLanguageCodes
{
    /// <summary>
    /// Gets the set of officially assigned ISO 639-1 alpha-2 language codes as <see cref="AsciiChar2"/> values.
    /// </summary>
    public static readonly FrozenSet<AsciiChar2> OfficiallyAssignedAlpha2Ascii
        = LetterCodeIndex.Parse<AsciiChar2>(Iso639.OfficiallyAssignedAlpha2).ToFrozenSet(AsciiChar2Comparer.IgnoreCase);

    /// <summary>
    /// Gets the set of officially assigned ISO 639-1 alpha-2 language codes as <see cref="LanguageCode2"/> values.
    /// </summary>
    public static readonly FrozenSet<LanguageCode2> OfficiallyAssignedAlpha2
        = OfficiallyAssignedAlpha2Ascii.Select(LanguageCode2.FromAsciiChar2).ToFrozenSet();
}
