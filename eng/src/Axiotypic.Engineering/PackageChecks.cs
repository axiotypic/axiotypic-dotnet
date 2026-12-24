// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Axiotypic.Engineering;

/// <summary>The rules for one package of a family, and for the consumers that restore it.</summary>
internal static partial class PackageChecks
{
    [GeneratedRegex(@"^package/services/metadata/core-properties/[^/]+\.psmdcp\z")]
    private static partial Regex CoreProperties { get; }

    [GeneratedRegex(@"^(runtime\.[a-z0-9-]+\.)?Microsoft\.DotNet\.ILCompiler\z")]
    private static partial Regex CompilerPackage { get; }

    /// <summary>Whether an entry belongs to the archive format and changes each time a package is packed.</summary>
    public static bool IsPackagingPart(ZipArchiveEntry entry)
    {
        return entry.FullName is "_rels/.rels" or "[Content_Types].xml" || CoreProperties.IsMatch(entry.FullName);
    }

    /// <summary>Checks a package and its symbol package.</summary>
    /// <param name="directory">The directory that holds both.</param>
    /// <param name="id">The package to check.</param>
    /// <param name="versions">The version that each package must have, including this one.</param>
    /// <param name="dependencies">The dependencies that the package must declare.</param>
    /// <param name="files">The files that it must hold beside those of every library.</param>
    /// <param name="repository">The repository that it must name.</param>
    /// <param name="commit">The commit that it must name.</param>
    public static void CheckPackage(
        string directory,
        string id,
        IReadOnlyDictionary<string, string> versions,
        IReadOnlyList<string> dependencies,
        IReadOnlyList<string> files,
        string repository,
        string commit)
    {
        var path = Path.Combine(directory, $"{id}.{versions[id]}");
        using (var package = ZipFile.OpenRead($"{path}.nupkg"))
        {
            CheckFiles(package, [$"{id}.nuspec", "README.md", $"lib/net11.0/{id}.dll", $"lib/net11.0/{id}.xml", .. files]);
            CheckManifest(PackageManifest.Read(package, id), id, versions, dependencies, repository, commit);
        }

        using var symbols = ZipFile.OpenRead($"{path}.snupkg");
        CheckFiles(symbols, [$"{id}.nuspec", $"lib/net11.0/{id}.pdb"]);
        var manifest = PackageManifest.Read(symbols, id);
        if (manifest.Id != id || manifest.Version != versions[id] || manifest.RepositoryCommit != commit ||
            manifest.PackageTypes is not ["SymbolsPackage"])
        {
            throw new CheckFailedException($"Unexpected symbol package for {id}.");
        }
    }

    public static void CheckManifest(
        PackageManifest manifest,
        string id,
        IReadOnlyDictionary<string, string> versions,
        IReadOnlyList<string> dependencies,
        string repository,
        string commit)
    {
        if (manifest.Id != id || manifest.Version != versions[id])
        {
            throw new CheckFailedException($"Unexpected package identity for {id}.");
        }

        ReleasePackages.CheckMetadata(manifest, repository, commit);
        if (manifest.Groups is not [{ TargetFramework: "net11.0" } group] || manifest.UngroupedDependencies.Count > 0)
        {
            throw new CheckFailedException($"{id} must declare one net11.0 dependency group.");
        }

        var found = group.Dependencies.Select(dependency => dependency.Id).ToList();
        if (Differences(dependencies, found).Count > 0)
        {
            throw new CheckFailedException($"Unexpected dependencies for {id}. Found {string.Join(", ", found)}.");
        }

        foreach (var dependency in group.Dependencies)
        {
            var expected = versions.GetValueOrDefault(dependency.Id);
            if (dependency.Version != expected)
            {
                throw new CheckFailedException(
                    $"{id} requires {dependency.Id} {dependency.Version}. Expected {expected ?? "a central version"}.");
            }

            if (!manifest.IsPrerelease && dependency.Version.Contains('-', StringComparison.Ordinal))
            {
                throw new CheckFailedException($"Stable package {id} depends on prerelease package {dependency.Id}.");
            }
        }
    }

    public static void CheckFiles(ZipArchive archive, IReadOnlyList<string> required)
    {
        var files = archive.Entries.Where(entry => !IsPackagingPart(entry)).ToList();
        if (files.Find(entry => entry.Length == 0) is { } empty)
        {
            throw new CheckFailedException($"Empty package entry {empty.FullName}.");
        }

        var differences = Differences(required, files.Select(entry => entry.FullName));
        if (differences.Count > 0)
        {
            throw new CheckFailedException($"Unexpected or missing package files: {string.Join(", ", differences)}.");
        }
    }

    /// <summary>Checks the packages that a consumer resolved, from its project.assets.json.</summary>
    public static void CheckGraph(
        JsonElement libraries,
        string consumer,
        IReadOnlyDictionary<string, string> versions,
        IReadOnlyList<string> expected,
        bool isStable)
    {
        List<string> names = [];
        foreach (var library in libraries.EnumerateObject())
        {
            if (library.Value.GetProperty("type").GetString() != "package")
            {
                throw new CheckFailedException($"{consumer} has a non-package reference {library.Name}.");
            }

            var separator = library.Name.IndexOf('/', StringComparison.Ordinal);
            var name = library.Name[..separator];
            var version = library.Name[(separator + 1)..];
            if (isStable && version.Contains('-', StringComparison.Ordinal))
            {
                throw new CheckFailedException($"{consumer} resolved prerelease {library.Name}.");
            }

            // The SDK supplies the trimmer when publishing self-contained applications, and the build tasks for the browser.
            // For Native AOT it also supplies the compiler, and the compiler's package for the platform, such as
            // runtime.linux-x64.Microsoft.DotNet.ILCompiler.
            if (name is "Microsoft.NET.ILLink.Tasks" or "Microsoft.NET.Sdk.WebAssembly.Pack" || CompilerPackage.IsMatch(name))
            {
                continue;
            }

            if (version != versions.GetValueOrDefault(name))
            {
                throw new CheckFailedException($"{consumer} resolved unexpected package {library.Name}.");
            }

            names.Add(name);
        }

        if (Differences(expected, names).Count > 0)
        {
            throw new CheckFailedException(
                $"Unexpected dependency graph for {consumer}. Found {string.Join(", ", names)}.");
        }
    }

    /// <summary>Checks that a build failed for the expected reason. Any other says nothing about the rejected code.</summary>
    public static void CheckRejected(string consumer, FailingBuild build, int exitCode, string log)
    {
        if (exitCode == 0)
        {
            throw new CheckFailedException($"{consumer} must fail to build with {build.Property}, but it succeeded.");
        }

        // An error can take several lines, so let the expression match across them.
        if (!Regex.IsMatch(log, build.Error, RegexOptions.Singleline))
        {
            throw new CheckFailedException(
                $"{consumer} must fail to build with {build.Property} and the error '{build.Error}'. {log}");
        }
    }

    /// <summary>Lists what is only on one side. A name that one side repeats more often counts too.</summary>
    public static IReadOnlyList<string> Differences(IEnumerable<string> expected, IEnumerable<string> found)
    {
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var name in expected)
        {
            counts[name] = counts.GetValueOrDefault(name) + 1;
        }

        foreach (var name in found)
        {
            counts[name] = counts.GetValueOrDefault(name) - 1;
        }

        return [.. counts.Where(pair => pair.Value != 0).Select(pair => pair.Key)];
    }
}
