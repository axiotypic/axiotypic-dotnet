// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Axiotypic.Engineering;

/// <summary>A package that a release publishes.</summary>
/// <param name="Path">The package archive.</param>
/// <param name="Symbols">The symbol package beside it, if there is one.</param>
/// <param name="Manifest">The manifest in the archive.</param>
internal sealed record ReleasePackage(string Path, string? Symbols, PackageManifest Manifest)
{
    public string Id => Manifest.Id;

    public string Version => Manifest.Version;

    /// <summary>The other packages of this repository that the package depends on.</summary>
    public IEnumerable<string> OwnDependencies => Manifest.AllDependencies.Select(dependency => dependency.Id).Where(IsOwn);

    public static bool IsOwn(string id)
    {
        return id.StartsWith("Axiotypic.", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Reads and checks the packages of one release.</summary>
internal static class ReleasePackages
{
    // The only packages that state their license as a file. Each holds a font under a license of its own. The hash is of
    // the file that holds the font's license and the MIT License, with LF line endings.
    private static readonly Dictionary<string, string> s_fontLicenseHashes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Axiotypic.Typography.Fonts.DejaVuSans"] = "A56B53D678612A79860B1FE88FD2630C73D852F9DB05E3F8E9C4AB9F395824CD",
        ["Axiotypic.Typography.Fonts.NotoSansMath"] = "9BA2E54B4E3D3B1F4BCB41D765E94A668D09E2F1FEB7D529F6CDC1AAC0AB576F",
    };

    /// <summary>Reads every package in a directory, checks each one and returns them in the order to publish.</summary>
    public static IReadOnlyList<ReleasePackage> Read(string directory, string version, string repository, string commit)
    {
        List<ReleasePackage> packages = [];
        foreach (var path in Directory.EnumerateFiles(directory, "*.nupkg").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(path);
            using var archive = ZipFile.OpenRead(path);
            var manifest = PackageManifest.Read(archive, name);
            if (name != $"{manifest.Id}.{manifest.Version}.nupkg")
            {
                throw new CheckFailedException($"Unexpected file name {name}.");
            }

            var symbols = Path.ChangeExtension(path, ".snupkg");
            packages.Add(new(path, File.Exists(symbols) ? symbols : null, manifest));
        }

        if (packages.Count == 0)
        {
            throw new CheckFailedException($"No packages in {directory}.");
        }

        var ids = packages.Select(package => package.Id).ToHashSet(StringComparer.Ordinal);
        if (ids.Count != packages.Count)
        {
            throw new CheckFailedException("Each package must appear once.");
        }

        foreach (var package in packages)
        {
            CheckPackage(package.Manifest, version, ids, repository, commit);
        }

        return OrderByDependency(packages);
    }

    /// <summary>What every package must declare, whichever family it belongs to.</summary>
    public static void CheckMetadata(PackageManifest manifest, string repository, string commit)
    {
        if (manifest.RepositoryType != "git" || manifest.RepositoryUrl != repository ||
            manifest.RepositoryCommit != commit || manifest.ProjectUrl != repository)
        {
            throw new CheckFailedException($"{manifest.Id} was not built from {commit} in {repository}.");
        }

        if (s_fontLicenseHashes.TryGetValue(manifest.Id, out var fontLicenseHash))
        {
            CheckFontLicense(manifest, fontLicenseHash);
        }
        else if (manifest.LicenseType != "expression" || manifest.License != "MIT")
        {
            throw new CheckFailedException($"{manifest.Id} must state the license expression MIT.");
        }

        if (manifest.Authors != "Axiotypic" || manifest.Readme != "README.md" ||
            string.IsNullOrWhiteSpace(manifest.Description) ||
            // The SDK's description when a project has none.
            manifest.Description == "Package Description")
        {
            throw new CheckFailedException($"Incomplete package metadata for {manifest.Id}.");
        }

        if (!manifest.IsPrerelease && string.IsNullOrWhiteSpace(manifest.ReleaseNotes))
        {
            throw new CheckFailedException($"Missing release notes for {manifest.Id}.");
        }
    }

    private static void CheckFontLicense(PackageManifest manifest, string hash)
    {
        // There is no text unless the manifest names a file. A checkout on Windows can give it CRLF line endings.
        var text = Encoding.UTF8.GetBytes(manifest.LicenseText.ReplaceLineEndings("\n"));
        if (Convert.ToHexString(SHA256.HashData(text)) != hash)
        {
            throw new CheckFailedException(
                $"{manifest.Id} must state its license as one file with the text that ReleasePackages.cs records.");
        }
    }

    private static void CheckPackage(
        PackageManifest manifest, string version, HashSet<string> ids, string repository, string commit)
    {
        var id = manifest.Id;
        if (!id.StartsWith("Axiotypic.", StringComparison.Ordinal))
        {
            throw new CheckFailedException($"Unexpected package {id}.");
        }

        if (manifest.Version != version)
        {
            throw new CheckFailedException($"{id} has version {manifest.Version}, not {version}.");
        }

        CheckMetadata(manifest, repository, commit);
        foreach (var dependency in manifest.AllDependencies)
        {
            if (ReleasePackage.IsOwn(dependency.Id))
            {
                if (!ids.Contains(dependency.Id))
                {
                    throw new CheckFailedException($"{id} depends on {dependency.Id}, which this release does not include.");
                }

                if (dependency.Version != version)
                {
                    throw new CheckFailedException($"{id} requires {dependency.Id} {dependency.Version}, not {version}.");
                }
            }
            else if (!manifest.IsPrerelease && dependency.Version.Contains('-', StringComparison.Ordinal))
            {
                throw new CheckFailedException(
                    $"Stable package {id} depends on prerelease {dependency.Id} {dependency.Version}.");
            }
        }
    }

    /// <summary>
    /// Puts dependencies first, so that a consumer never finds a package whose dependencies are not yet on the feed.
    /// </summary>
    private static List<ReleasePackage> OrderByDependency(List<ReleasePackage> packages)
    {
        List<ReleasePackage> ordered = [];
        HashSet<string> placed = new(StringComparer.Ordinal);
        var remaining = packages.OrderBy(package => package.Id, StringComparer.Ordinal).ToList();
        while (remaining.Count > 0)
        {
            var ready = remaining.Where(package => package.OwnDependencies.All(placed.Contains)).ToList();
            if (ready.Count == 0)
            {
                throw new CheckFailedException(
                    $"Circular dependencies among {string.Join(", ", remaining.Select(package => package.Id))}.");
            }

            ordered.AddRange(ready);
            placed.UnionWith(ready.Select(package => package.Id));
            remaining.RemoveAll(package => placed.Contains(package.Id));
        }

        return ordered;
    }
}
