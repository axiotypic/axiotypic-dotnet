// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Globalization;

/// <summary>
/// The codes in <see cref="IsoLanguageCodes"/>, kept apart from it so that a lookup does not build its sets.
/// </summary>
internal static class Iso639
{
    /// <summary>The officially assigned alpha-2 codes.</summary>
    public const string OfficiallyAssignedAlpha2 =
        "aa ab ae af ak am an ar as av ay az " +
        "ba be bg bi bm bn bo br bs " +
        "ca ce ch co cr cs cu cv cy " +
        "da de dv dz " +
        "ee el en eo es et eu " +
        "fa ff fi fj fo fr fy " +
        "ga gd gl gn gu gv " +
        "ha he hi ho hr ht hu hy hz " +
        "ia id ie ig ii ik io is it iu " +
        "ja jv " +
        "ka kg ki kj kk kl km kn ko kr ks ku kv kw ky " +
        "la lb lg li ln lo lt lu lv " +
        "mg mh mi mk ml mn mr ms mt my " +
        "na nb nd ne ng nl nn no nr nv ny " +
        "oc oj om or os " +
        "pa pi pl ps pt " +
        "qu " +
        "rm rn ro ru rw " +
        "sa sc sd se sg si sk sl sm sn so sq sr ss st su sv sw " +
        "ta te tg th ti tk tl tn to tr ts tt tw ty " +
        "ug uk ur uz " +
        "ve vi vo " +
        "wa wo " +
        "xh " +
        "yi yo " +
        "za zh zu";

    private static readonly LetterCodeIndex s_officiallyAssignedAlpha2 =
        LetterCodeIndex.Create(LetterCodeIndex.Parse<AsciiChar2>(OfficiallyAssignedAlpha2));

    /// <summary>Returns whether a code is officially assigned, in either case.</summary>
    public static bool IsOfficiallyAssigned(AsciiChar2 code)
    {
        return s_officiallyAssignedAlpha2.Contains(code);
    }
}
