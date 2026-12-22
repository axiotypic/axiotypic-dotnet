// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis;

namespace Axiotypic.Values.Generators;

internal static class AccessibilityHelper
{
    public static string GetKeyword(Accessibility accessibility)
    {
        return accessibility switch
        {
            Accessibility.NotApplicable => throw new NotImplementedException(),
            Accessibility.Private => "private",
            Accessibility.ProtectedAndInternal => "private protected",
            Accessibility.Protected => "protected",
            Accessibility.Internal => "internal",
            Accessibility.ProtectedOrInternal => "protected internal",
            Accessibility.Public => "public",
            _ => throw new NotImplementedException(),
        };
    }
}
