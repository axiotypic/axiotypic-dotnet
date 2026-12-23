// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;

namespace Axiotypic.Engineering;

internal sealed record PackageDependency(string Id, string Version);

internal sealed record DependencyGroup(string TargetFramework, IReadOnlyList<PackageDependency> Dependencies);

/// <summary>The parts of a package's manifest that the checks read. A missing value is empty.</summary>
internal sealed record PackageManifest
{
    public required string Id { get; init; }

    public required string Version { get; init; }

    public string Authors { get; init; } = "";

    public string Description { get; init; } = "";

    public string ReleaseNotes { get; init; } = "";

    public string Readme { get; init; } = "";

    public string LicenseType { get; init; } = "";

    public string License { get; init; } = "";

    /// <summary>The text of the license file. Empty if the package names no file or does not hold it exactly once.</summary>
    public string LicenseText { get; init; } = "";

    public string ProjectUrl { get; init; } = "";

    public string RepositoryType { get; init; } = "";

    public string RepositoryUrl { get; init; } = "";

    public string RepositoryCommit { get; init; } = "";

    public IReadOnlyList<string> PackageTypes { get; init; } = [];

    public IReadOnlyList<DependencyGroup> Groups { get; init; } = [];

    /// <summary>Dependencies outside any group, which apply to every framework.</summary>
    public IReadOnlyList<PackageDependency> UngroupedDependencies { get; init; } = [];

    public IEnumerable<PackageDependency> AllDependencies =>
        UngroupedDependencies.Concat(Groups.SelectMany(group => group.Dependencies));

    public bool IsPrerelease => Version.Contains('-', StringComparison.Ordinal);

    public static PackageManifest Read(ZipArchive archive, string name)
    {
        var entries = archive.Entries.Where(entry =>
            !entry.FullName.Contains('/', StringComparison.Ordinal) &&
            entry.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase)).ToList();
        if (entries.Count != 1)
        {
            throw new CheckFailedException($"Expected one manifest in {name}.");
        }

        using var stream = entries[0].Open();
        var manifest = Parse(XDocument.Load(stream));
        if (manifest.LicenseType != "file")
        {
            return manifest;
        }

        // A file system that ignores case keeps only one of two such files, and it can be the other one.
        var licenses = archive.Entries
            .Where(entry => entry.FullName.Equals(manifest.License, StringComparison.OrdinalIgnoreCase)).ToList();
        return licenses.Count == 1 && licenses[0].FullName == manifest.License
            ? manifest with { LicenseText = ReadText(licenses[0]) }
            : manifest;
    }

    public static PackageManifest Parse(XDocument document)
    {
        // The namespace depends on the features that the manifest uses.
        var metadata = Child(document.Root, "metadata")
            ?? throw new CheckFailedException("A package manifest has no metadata.");
        var license = Child(metadata, "license");
        var repository = Child(metadata, "repository");
        var dependencies = Child(metadata, "dependencies");
        return new()
        {
            Id = Text("id"),
            Version = Text("version"),
            Authors = Text("authors"),
            Description = Text("description"),
            ReleaseNotes = Text("releaseNotes"),
            Readme = Text("readme"),
            LicenseType = Attribute(license, "type"),
            License = license?.Value ?? "",
            ProjectUrl = Text("projectUrl"),
            RepositoryType = Attribute(repository, "type"),
            RepositoryUrl = Attribute(repository, "url"),
            RepositoryCommit = Attribute(repository, "commit"),
            PackageTypes = [.. Children(Child(metadata, "packageTypes"), "packageType").Select(type => Attribute(type, "name"))],
            Groups = [.. Children(dependencies, "group")
                .Select(group => new DependencyGroup(Attribute(group, "targetFramework"), ReadDependencies(group)))],
            UngroupedDependencies = ReadDependencies(dependencies),
        };

        string Text(string name) => Child(metadata, name)?.Value ?? "";
    }

    private static string ReadText(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    private static List<PackageDependency> ReadDependencies(XElement? parent)
    {
        return [.. Children(parent, "dependency")
            .Select(element => new PackageDependency(Attribute(element, "id"), Attribute(element, "version")))];
    }

    private static IEnumerable<XElement> Children(XElement? parent, string name)
    {
        return parent?.Elements().Where(element => element.Name.LocalName == name) ?? [];
    }

    private static XElement? Child(XElement? parent, string name)
    {
        return Children(parent, name).FirstOrDefault();
    }

    private static string Attribute(XElement? element, string name)
    {
        return element?.Attribute(name)?.Value ?? "";
    }
}
