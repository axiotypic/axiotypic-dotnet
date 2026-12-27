// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Microsoft.CodeAnalysis.CSharp;

namespace Axiotypic.Localization.Generators.Resources;

internal static class Identifiers
{
    public static bool IsGeneratedMember(string name)
    {
        return name is "Default" or "ResourceManager" or "s_stringsResourceManager" or "SetLookupCulture";
    }

    public static string CSharpName(string name)
    {
        // C# drops formatting characters when it compares names. The resource manager keeps them.
        foreach (var c in name)
        {
            if (char.GetUnicodeCategory(c) == UnicodeCategory.Format)
            {
                return SyntaxFactory.ParseToken(name).ValueText;
            }
        }

        return name;
    }

    public static string Escape(string name)
    {
        return SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(name) != SyntaxKind.None
            ? "@" + name
            : name;
    }
}
