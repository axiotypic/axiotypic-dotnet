// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
        BaseType = GlobalAlias + (TrimGlobalAlias(baseType) ?? DefaultBase).Replace('+', '.');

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

    /// <summary>The prefix of the generator's diagnostic IDs.</summary>
    public string DiagnosticPrefix { get; }

    /// <summary>A configured prefix that is not a valid diagnostic ID prefix, reported once and replaced by the default.</summary>
    public string? RejectedDiagnosticPrefix { get; }

    /// <summary>Reads the options from the compilation's global analyzer options.</summary>
    public static ResourceProviderOptions From(AnalyzerConfigOptions options)
    {
        return new ResourceProviderOptions(
            Read(options, AttributeProperty),
            Read(options, BaseProperty),
            Read(options, DiagnosticPrefixProperty));
    }

    private static string? Read(AnalyzerConfigOptions options, string property)
    {
        return options.TryGetValue("build_property." + property, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : null;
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
