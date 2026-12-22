// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axiotypic.Generators;

/// <summary>
/// Writes types as text for the source generators.
/// </summary>
internal static class TypeFormat
{
    /// <summary>
    /// Gets the name that <c>Compilation.GetTypeByMetadataName</c> takes, such as <c>Namespace.Outer+Inner`1</c>.
    /// </summary>
    public static string GetMetadataName(INamedTypeSymbol type)
    {
        var name = type.MetadataName;
        for (var outer = type.ContainingType; outer is not null; outer = outer.ContainingType)
        {
            name = outer.MetadataName + "+" + name;
        }

        // Not ToDisplayString, which escapes a segment that is a C# keyword.
        for (var ns = type.ContainingNamespace; ns is { IsGlobalNamespace: false }; ns = ns.ContainingNamespace)
        {
            name = ns.MetadataName + "." + name;
        }

        return name;
    }

    /// <summary>
    /// Gets the declaration that reopens a partial type, such as <c>partial record struct Outer&lt;T&gt;</c>.
    /// </summary>
    public static string GetPartialDeclaration(TypeDeclarationSyntax type)
    {
        var keyword = type.IsKind(SyntaxKind.RecordStructDeclaration) ? "record struct" : type.Keyword.Text;
        var declaration = $"partial {keyword} {type.Identifier.Text}";

        // The compiler combines the attributes of every part, so repeating those on a type parameter duplicates them.
        return type.TypeParameterList is { } list
            ? $"{declaration}<{string.Join(", ", list.Parameters.Select(static p => p.WithAttributeLists(default)))}>"
            : declaration;
    }
}
