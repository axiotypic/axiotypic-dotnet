// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.IO.Compression;

namespace Axiotypic.Engineering.Tests;

/// <summary>A small package with the metadata of a real release. Each time it is packed, its packaging parts are new.</summary>
internal sealed record SamplePackage(string Id, string Version = SamplePackage.ReleaseVersion)
{
    public const string ReleaseVersion = "1.0.0";
    public const string Repository = "https://github.com/axiotypic/axiotypic-dotnet";

    public static string ReleaseCommit { get; } = new('a', 40);

    public IReadOnlyList<PackageDependency> Dependencies { get; init; } = [];

    public string Commit { get; init; } = ReleaseCommit;

    public string Notes { get; init; } = "See the release.";

    public string License { get; init; } = """<license type="expression">MIT</license>""";

    /// <summary>The text of LICENSE.txt, if the package holds that file.</summary>
    public string? LicenseText { get; init; }

    /// <summary>Files that come before LICENSE.txt. An archive can hold one name twice.</summary>
    public IReadOnlyList<(string Name, string Content)> OtherFiles { get; init; } = [];

    public string Content { get; init; } = "Assembly";

    public bool HasSymbols { get; init; }

    public bool IsSigned { get; init; }

    /// <summary>Writes the package, and its symbol package if it has one.</summary>
    public string Pack(string directory)
    {
        Directory.CreateDirectory(directory);
        var dependencies = string.Concat(
            Dependencies.Select(dependency => $"""<dependency id="{dependency.Id}" version="{dependency.Version}" />"""));
        var manifest = $"""
            <?xml version="1.0" encoding="utf-8"?>
            <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata>
              <id>{Id}</id><version>{Version}</version><authors>Axiotypic</authors>
              <description>Example</description><releaseNotes>{Notes}</releaseNotes>
              <readme>README.md</readme>{License}
              <projectUrl>{Repository}</projectUrl>
              <repository type="git" url="{Repository}" commit="{Commit}" />
              <dependencies><group targetFramework="net11.0">{dependencies}</group></dependencies>
            </metadata></package>
            """;
        List<(string, string)> entries =
        [
            ($"{Id}.nuspec", manifest),
            ("README.md", "Example"),
            ($"lib/net11.0/{Id}.dll", Content),
            ($"package/services/metadata/core-properties/{Guid.NewGuid():N}.psmdcp", $"{Guid.NewGuid()}"),
            ("[Content_Types].xml", "<Types />"),
            ("_rels/.rels", $"{Guid.NewGuid()}"),
            .. OtherFiles,
        ];
        if (LicenseText is not null)
        {
            entries.Add(("LICENSE.txt", LicenseText));
        }

        if (IsSigned)
        {
            entries.Add((".signature.p7s", "Repository signature"));
        }

        var path = Path.Combine(directory, $"{Id}.{Version}.nupkg");
        WriteArchive(path, entries);
        if (HasSymbols)
        {
            WriteArchive(
                Path.ChangeExtension(path, ".snupkg"), [($"{Id}.nuspec", manifest), ($"lib/net11.0/{Id}.pdb", "Symbols")]);
        }

        return path;
    }

    private static void WriteArchive(string path, IEnumerable<(string Name, string Content)> entries)
    {
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, content) in entries)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(content);
        }
    }
}
