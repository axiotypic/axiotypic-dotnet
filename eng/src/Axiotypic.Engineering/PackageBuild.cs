// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Axiotypic.Engineering;

/// <summary>Builds packages into local directories, for the checks.</summary>
internal static partial class PackageBuild
{
    [GeneratedRegex("^global-packages: (.+)$", RegexOptions.Multiline)]
    private static partial Regex GlobalPackages { get; }

    /// <summary>Extracts the source of a release.</summary>
    public static void ExportSource(Checkout checkout, string tag, string destination)
    {
        var archive = $"{destination}.zip";
        Command.Git(
            checkout.Root,
            $"Cannot extract {tag}. Fetch the release tags before validating packages.",
            "archive",
            "--format=zip",
            $"--output={archive}",
            $"refs/tags/{tag}");
        ZipFile.ExtractToDirectory(archive, destination);
    }

    /// <summary>Packs one library of a family.</summary>
    /// <param name="checkout">The checkout that holds the build settings.</param>
    /// <param name="source">The family's directory, in the checkout or in the source of a release.</param>
    /// <param name="id">The library to pack.</param>
    /// <param name="version">The version that the package must have.</param>
    /// <param name="output">The directory for the package.</param>
    /// <param name="configFile">The NuGet.config to restore with.</param>
    /// <param name="baseline">The package whose API the new one must keep, if there is one.</param>
    /// <param name="isRelease">Whether the source is that of an earlier release.</param>
    /// <returns>The path of the package.</returns>
    public static string Pack(
        Checkout checkout,
        string source,
        string id,
        string version,
        string output,
        string configFile,
        string? baseline = null,
        bool isRelease = false)
    {
        var project = FindProject(Path.Combine(source, "src", id), id);
        // Isolate intermediate files by run and source family. Tags can contain different revisions of the same
        // referenced project, and a local bin directory can be stale.
        var build = Path.Combine($"{output}-build", Path.GetFileName(source));
        List<string> options =
        [
            "pack", project, "-c", "Release", "-o", output, "--artifacts-path", build, "--verbosity", "quiet",
            $"-p:RestoreConfigFile={configFile}",
        ];
        if (isRelease)
        {
            // Historical code cannot be updated for new SDK warnings. Keep checkout builds strict.
            options.Add("-p:TreatWarningsAsErrors=false");
        }
        else
        {
            // Pack a library before its first release too, while its project still sets IsPackable to false.
            var targets = checkout.PathTo("eng", "packages", "Unpublished.targets");
            options.AddRange([$"-p:CustomBeforeDirectoryBuildTargets={targets}", $"-p:UnpublishedPackage={id}"]);
        }

        if (baseline is not null)
        {
            options.AddRange(["-p:EnablePackageValidation=true", $"-p:PackageValidationBaselinePath={baseline}"]);
        }

        Command.RunDotNet(checkout.Root, options);
        var package = Path.Combine(output, $"{id}.{version}.nupkg");
        return File.Exists(package) ? package : throw new CheckFailedException($"Expected {id} {version} from {source}.");
    }

    /// <summary>Finds the project of a library or a consumer, in either language.</summary>
    public static string FindProject(string directory, string name)
    {
        return Directory.GetFiles(directory, $"{name}.*proj") is [var project]
            ? project
            : throw new CheckFailedException($"Expected a single project for {name} in {directory}.");
    }

    /// <summary>Writes a NuGet.config like the repository's.</summary>
    /// <param name="checkout">The checkout that holds the NuGet.config to start from.</param>
    /// <param name="path">The file to write.</param>
    /// <param name="isOffline">Whether third-party packages come from the NuGet cache in place of nuget.org.</param>
    /// <param name="feed">The directory that Axiotypic packages come from, if consumers will restore them.</param>
    public static void WriteNuGetConfig(Checkout checkout, string path, bool isOffline, string? feed = null)
    {
        var document = XDocument.Load(checkout.PathTo("NuGet.config"));
        var sources = document.Root!.Element("packageSources")!;
        if (isOffline)
        {
            var cache = Command.Capture(
                checkout.Root, "dotnet", "nuget", "locals", "global-packages", "--list", "--force-english-output");
            var match = GlobalPackages.Match(cache.StandardOutput);
            if (cache.ExitStatus.ExitCode != 0 || !match.Success)
            {
                throw new CheckFailedException("Cannot locate the NuGet cache.");
            }

            var source = sources.Elements("add").Single();
            source.SetAttributeValue("value", match.Groups[1].Value.TrimEnd('\r'));
            source.SetAttributeValue("protocolVersion", null);
            source.SetAttributeValue("minPublishAgeHours", null);
        }

        // Every Axiotypic package comes from the local feed, never from a registry.
        if (feed is not null)
        {
            sources.Add(new XElement("add", new XAttribute("key", "built"), new XAttribute("value", feed)));
            document.Root.Element("packageSourceMapping")!.Add(new XElement(
                "packageSource",
                new XAttribute("key", "built"),
                new XElement("package", new XAttribute("pattern", "Axiotypic.*"))));
        }

        document.Save(path);
    }
}
