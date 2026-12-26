// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis;

namespace Axiotypic.Localization.Generators.Resources;

internal sealed record ResourceProviderInformation
{
    /// <summary>The metadata name of the attribute that marked the provider.</summary>
    public string AttributeName { get; set; } = ResourceProviderOptions.DefaultAttribute;

    public string ProviderName { get; set; } = null!;

    public string ProviderNamespace { get; set; } = null!;

    public string ProviderAccessibility { get; set; } = null!;

    /// <summary>The class the provider inherits, as C# with the <c>global::</c> alias.</summary>
    public string BaseType { get; set; } = ResourceProviderOptions.Default.BaseType;

    public string ResourcesName { get; set; } = null!;

    public string ResourcesFullyQualifiedName { get; set; } = null!;

    public string ResourcesPath { get; set; } = string.Empty;

    public string ProviderMetadataName { get; set; } = null!;

    public Location? UnsupportedDeclaration { get; set; }

    public Location? UnsupportedResource { get; set; }

    public EquatableArray<string> ContainingTypeDeclarations { get; set; } = EquatableArray<string>.Empty;

    public EquatableArray<string> MemberNames { get; set; } = EquatableArray<string>.Empty;
}
