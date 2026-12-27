// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>The release bundles that may be published.</summary>
public sealed record BundleSettings
{
    /// <summary>The manifest's file name in a bundle. It must differ from every DACPAC's name, ignoring case.</summary>
    public string ManifestFile { get; init; } = "schemas.json";

    /// <summary>The manifest formats that are read. The last is the one that is written.</summary>
    public IReadOnlyList<BundleFormat> Formats { get; init; } = [new BundleFormat { Name = "axiotypic-schema-bundle/1" }];

    /// <summary>What a release tag puts in front of its version.</summary>
    public string TagPrefix { get; init; } = "v";

    internal void Validate()
    {
        SqlDeploymentSettings.Require(
            !string.IsNullOrWhiteSpace(ManifestFile) && !ManifestFile.AsSpan().ContainsAny('/', '\\', ':') && !ManifestFile.AsSpan().TrimEnd(" .").IsEmpty,
            $"the manifest '{ManifestFile}' is not a file name.");
        SqlDeploymentSettings.Require(Formats.Count > 0, "no bundle format is named.");
        SqlDeploymentSettings.Require(
            Formats.All(format => !string.IsNullOrWhiteSpace(format?.Name)) && Formats.DistinctBy(format => format.Name, StringComparer.Ordinal).Count() == Formats.Count,
            "each bundle format needs a name of its own.");
        SqlDeploymentSettings.Require(
            Formats.All(format => !format.AdditionalDatabaseMembers.Any(string.IsNullOrWhiteSpace)),
            "each additional database member needs a name.");
        SqlDeploymentSettings.Require(!TagPrefix.Any(char.IsWhiteSpace), "a tag prefix holds no spaces.");
    }
}
