// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Generators;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Axiotypic.Localization.Generators.Resources;

/// <summary>
/// The types the generator targets and the prefix of the diagnostics it reports.
/// </summary>
/// <remarks>
/// A host retargets the generator by setting the MSBuild properties named below. The package's <c>build</c> props list
/// each as a <c>CompilerVisibleProperty</c>. An unset or empty property keeps the default.
/// </remarks>
internal sealed record ResourceProviderOptions
{
    /// <summary>The MSBuild property naming the attribute that marks a provider.</summary>
    public const string AttributeProperty = "ResourceProviderAttribute";

    /// <summary>The MSBuild property naming the class each provider inherits.</summary>
    public const string BaseProperty = "ResourceProviderBase";

    /// <summary>The MSBuild property holding the prefix of the generator's diagnostic IDs.</summary>
    public const string DiagnosticPrefixProperty = "ResourceProviderDiagnosticPrefix";

    public const string DefaultAttribute = "Axiotypic.Localization.Resources.ResourceProviderAttribute";

    public const string DefaultBase = "Axiotypic.Localization.Resources.PackagedLocalizedResourceProvider";

    private const string GlobalAlias = "global::";

    public ResourceProviderOptions(string? attribute = null, string? baseType = null, string? diagnosticPrefix = null)
    {
        Attribute = TrimGlobalAlias(attribute) ?? DefaultAttribute;
        var metadataName = TrimGlobalAlias(baseType);
        BaseType = GlobalAlias + DefaultBase;
        if (metadataName is not null)
        {
            // Accept both metadata names and existing C# spellings such as App.@base or App.Base<int>.
            var name = GlobalAlias + string.Join(".", metadataName.Split('.', '+').Select(Identifiers.Escape));
            var syntax = SyntaxFactory.ParseName(name);
            if (!syntax.ContainsDiagnostics && syntax.Span == syntax.FullSpan && !syntax.ContainsDirectives)
            {
                BaseType = name;
            }
            else
            {
                InvalidBaseType = true;
            }
        }

        if (diagnosticPrefix is null || Diagnostics.IsValidPrefix(diagnosticPrefix))
        {
            DiagnosticPrefix = diagnosticPrefix ?? Diagnostics.DefaultPrefix;
        }
        else
        {
            DiagnosticPrefix = Diagnostics.DefaultPrefix;
            RejectedDiagnosticPrefix = diagnosticPrefix;
        }
    }

    public static ResourceProviderOptions Default { get; } = new();

    /// <summary>The metadata name of the attribute that marks a provider, such as <c>Ns.Outer+NameAttribute</c>.</summary>
    public string Attribute { get; }

    /// <summary>The class each provider inherits, as C# with the <c>global::</c> alias.</summary>
    public string BaseType { get; }

    public bool InvalidBaseType { get; }

    /// <summary>The prefix of the generator's diagnostic IDs.</summary>
    public string DiagnosticPrefix { get; }

    /// <summary>A configured prefix that is not a valid diagnostic ID prefix, reported once and replaced by the default.</summary>
    public string? RejectedDiagnosticPrefix { get; }

    /// <summary>Reads the options from the compilation's global analyzer options.</summary>
    public static ResourceProviderOptions From(AnalyzerConfigOptions options)
    {
        return new ResourceProviderOptions(
            BuildProperty.Read(options, AttributeProperty),
            BuildProperty.Read(options, BaseProperty),
            BuildProperty.Read(options, DiagnosticPrefixProperty));
    }

    private static string? TrimGlobalAlias(string? name)
    {
        if (name is null)
        {
            return null;
        }

        var trimmed = name.StartsWith(GlobalAlias, StringComparison.Ordinal) ? name.Substring(GlobalAlias.Length) : name;
        return trimmed.Length == 0 ? null : trimmed;
    }
}
