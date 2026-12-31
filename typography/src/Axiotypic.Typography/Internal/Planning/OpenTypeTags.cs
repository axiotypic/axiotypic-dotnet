// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;
using Axiotypic.Typography.Internal.SharpAstro.IO;

namespace Axiotypic.Typography.Internal.Planning;

/// <summary>Finds the OpenType tags for a script and a language.</summary>
/// <remarks>
/// The tags come from the OpenType registry. See
/// https://learn.microsoft.com/typography/opentype/spec/scripttags and
/// https://learn.microsoft.com/typography/opentype/spec/languagetags.
/// </remarks>
internal static class OpenTypeTags
{
    // The scripts that the two shapers handle. The others need syllables, reordering or joining that the library lacks.
    // A run of only shared characters, such as digits, counts as Latin. Digits then have the same forms and widths
    // whether or not a letter follows them, as in a column with "12" and "12 A".
    private static readonly FrozenDictionary<string, Tag> s_scripts = Read(
        "Zyyy latn", "Latn latn", "Grek grek", "Cyrl cyrl", "Arab arab", "Hebr hebr");

    // Languages written in those scripts, by the first part of their BCP 47 tag.
    private static readonly FrozenDictionary<string, Tag> s_languages = Read(
        "af AFK", "ar ARA", "az AZE", "be BEL", "bg BGR", "bs BOS", "ca CAT", "cs CSY", "cy WEL", "da DAN",
        "de DEU", "el ELL", "en ENG", "es ESP", "et ETI", "eu EUQ", "fa FAR", "fi FIN", "fr FRA", "ga IRI",
        "gl GAL", "he IWR", "hr HRV", "hu HUN", "id IND", "is ISL", "it ITA", "kk KAZ", "lt LTH", "lv LVI",
        "mk MKD", "ms MLY", "mt MTS", "nb NOR", "nl NLD", "nn NYN", "no NOR", "pl PLK", "pt PTG", "ro ROM",
        "ru RUS", "sk SKY", "sl SLV", "sq SQI", "sr SRB", "sv SVE", "tr TRK", "uk UKR", "ur URD", "vi VIT");

    /// <summary>Gets the tag for an ISO 15924 code, or false for a script that the library does not shape.</summary>
    public static bool TryGetScript(string code, out Tag script)
    {
        return s_scripts.TryGetValue(code, out script);
    }

    /// <summary>Gets the tag for a BCP 47 language, or false for a language that the library does not know.</summary>
    /// <param name="language">A well-formed tag. Only its first part counts, in any case.</param>
    /// <param name="tag">The OpenType tag, or null for <c>und</c>, which asks for no language.</param>
    public static bool TryGetLanguage(string language, out Tag? tag)
    {
        var end = language.IndexOf('-', StringComparison.Ordinal);
        var primary = end < 0 ? language.AsSpan() : language.AsSpan(0, end);
        tag = null;
        if (primary.Equals("und", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!s_languages.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(primary, out var found))
        {
            return false;
        }

        tag = found;
        return true;
    }

    private static FrozenDictionary<string, Tag> Read(params ReadOnlySpan<string> rows)
    {
        var tags = new Dictionary<string, Tag>();
        foreach (var row in rows)
        {
            var space = row.IndexOf(' ', StringComparison.Ordinal);
            tags.Add(row[..space], Tag.Parse(row[(space + 1)..].PadRight(4)));
        }

        return tags.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}
