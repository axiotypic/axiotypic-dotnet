// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;

namespace Axiotypic.Engineering.Tests;

public class PackageChecksTests
{
    private const string Repository = SamplePackage.Repository;
    private const string Assembly = "lib/net11.0/Product.dll";
    private const string Documentation = "lib/net11.0/Product.xml";

    private static readonly string s_commit = new('a', 40);

    private static readonly PackageManifest s_manifest = new()
    {
        Id = "Product",
        Version = "1.0.0",
        Authors = "Axiotypic",
        LicenseType = "expression",
        License = "MIT",
        Readme = "README.md",
        Description = "Sample package",
        ReleaseNotes = "Initial release",
        ProjectUrl = Repository,
        RepositoryType = "git",
        RepositoryUrl = Repository,
        RepositoryCommit = s_commit,
        Groups = [new("net11.0", [new("Library", "2.0.0")])],
    };

    [Fact]
    public void ReadsAManifestInAnyNamespace()
    {
        XNamespace ns = "http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd";
        var document = new XDocument(new XElement(ns + "package", new XElement(
            ns + "metadata",
            new XElement(ns + "id", "Product"),
            new XElement(ns + "version", "1.0.0"),
            new XElement(ns + "authors", "Axiotypic"),
            new XElement(ns + "license", new XAttribute("type", "expression"), "MIT"),
            new XElement(ns + "readme", "README.md"),
            new XElement(ns + "description", "Sample package"),
            new XElement(ns + "releaseNotes", "Initial release"),
            new XElement(ns + "projectUrl", Repository),
            new XElement(
                ns + "repository",
                new XAttribute("type", "git"),
                new XAttribute("url", Repository),
                new XAttribute("commit", s_commit)),
            new XElement(ns + "dependencies", new XElement(
                ns + "group",
                new XAttribute("targetFramework", "net11.0"),
                new XElement(ns + "dependency", new XAttribute("id", "Library"), new XAttribute("version", "2.0.0")))))));

        Assert.Equivalent(s_manifest, PackageManifest.Parse(document), strict: true);
    }

    [Fact]
    public void AcceptsTheExpectedManifest()
    {
        CheckManifest(s_manifest);
    }

    [Fact]
    public void RejectsAnotherIdentity()
    {
        Rejected.With("Unexpected package identity for Product.", () => CheckManifest(s_manifest with { Id = "Other" }));
        Rejected.With("Unexpected package identity for Product.", () => CheckManifest(s_manifest with { Version = "1.0.1" }));
    }

    [Fact]
    public void RejectsMissingReleaseNotes()
    {
        Rejected.With("Missing release notes for Product.", () => CheckManifest(s_manifest with { ReleaseNotes = "" }));
    }

    [Fact]
    public void RejectsAnotherSource()
    {
        const string reason = "Product was not built from";
        Rejected.With(reason, () => CheckManifest(s_manifest with { RepositoryCommit = new('b', 40) }));
        Rejected.With(reason, () => CheckManifest(s_manifest with { RepositoryUrl = "https://example.com" }));
        Rejected.With(reason, () => CheckManifest(s_manifest with { RepositoryType = "" }));
        Rejected.With(reason, () => CheckManifest(s_manifest with { ProjectUrl = "https://example.com" }));
    }

    [Fact]
    public void RejectsIncompleteMetadata()
    {
        const string reason = "Incomplete package metadata for Product.";
        Rejected.With(reason, () => CheckManifest(s_manifest with { Authors = "Product" }));
        Rejected.With(reason, () => CheckManifest(s_manifest with { Readme = "" }));
        Rejected.With(reason, () => CheckManifest(s_manifest with { Description = " " }));
        Rejected.With(reason, () => CheckManifest(s_manifest with { Description = "Package Description" }));
    }

    [Fact]
    public void RejectsAnotherLicense()
    {
        const string reason = "Product must state the license expression MIT.";
        Rejected.With(reason, () => CheckManifest(s_manifest with { License = "missing" }));
        Rejected.With(reason, () => CheckManifest(s_manifest with { LicenseType = "file" }));
    }

    [Fact]
    public void RequiresOneDependencyGroup()
    {
        const string reason = "Product must declare one net11.0 dependency group.";
        var group = s_manifest.Groups[0];
        Rejected.With(reason, () => CheckManifest(s_manifest with { Groups = [group with { TargetFramework = "net10.0" }] }));
        Rejected.With(reason, () => CheckManifest(s_manifest with { Groups = [group, group] }));
        Rejected.With(reason, () => CheckManifest(s_manifest with { Groups = [] }));
        Rejected.With(reason, () => CheckManifest(s_manifest with { UngroupedDependencies = [new("Library", "2.0.0")] }));
    }

    [Fact]
    public void RequiresTheExpectedDependencies()
    {
        Rejected.With(
            "Unexpected dependencies for Product. Found Other.",
            () => CheckManifest(WithDependencies(new PackageDependency("Other", "3.0.0"))));
        Rejected.With("Unexpected dependencies for Product.", () => CheckManifest(WithDependencies()));
        Rejected.With(
            "Product requires Library 1.0.0. Expected 2.0.0.",
            () => CheckManifest(WithDependencies(new PackageDependency("Library", "1.0.0"))));

        // A package with no dependencies declares an empty group.
        CheckManifest(WithDependencies(), dependencies: []);
        Rejected.With(
            "Unexpected dependencies for Product. Found Library.", () => CheckManifest(s_manifest, dependencies: []));
    }

    [Fact]
    public void RejectsAPrereleaseDependencyOnlyInAStablePackage()
    {
        var manifest = WithDependencies(new PackageDependency("Library", "2.0.0-preview.1"));

        Rejected.With(
            "Stable package Product depends on prerelease package Library.",
            () => CheckManifest(manifest, library: "2.0.0-preview.1"));
        CheckManifest(
            manifest with { Version = "1.0.0-preview.1" }, product: "1.0.0-preview.1", library: "2.0.0-preview.1");
    }

    [Fact]
    public void ChecksTheGraphOfAConsumer()
    {
        CheckGraph(isStable: true, ("Product/1.0.0", "package"), ("Library/2.0.0", "package"));
        CheckGraph(
            isStable: true,
            ("Product/1.0.0", "package"),
            ("Library/2.0.0", "package"),
            ("Microsoft.NET.ILLink.Tasks/11.0.1", "package"),
            ("Microsoft.NET.Sdk.WebAssembly.Pack/11.0.1", "package"),
            ("Microsoft.DotNet.ILCompiler/11.0.1", "package"),
            ("runtime.linux-x64.Microsoft.DotNet.ILCompiler/11.0.1", "package"));

        Rejected.With("Unexpected dependency graph for Sample.", () => CheckGraph(
            isStable: true, ("Product/1.0.0", "package"), ("Library/2.0.0", "package"), ("Other/3.0.0", "package")));
        Rejected.With("Unexpected dependency graph for Sample.", () => CheckGraph(isStable: true, ("Product/1.0.0", "package")));
        foreach (var name in (string[])["Example.Microsoft.DotNet.ILCompiler", "runtime.linux-x64.Example.Microsoft.DotNet.ILCompiler", "runtime.linux-x64.Microsoft.DotNet.ILCompiler.Example"])
        {
            Rejected.With($"Sample resolved unexpected package {name}/11.0.1.", () => CheckGraph(
                isStable: true, ("Product/1.0.0", "package"), ("Library/2.0.0", "package"), ($"{name}/11.0.1", "package")));
        }

        Rejected.With("Sample has a non-package reference Library/2.0.0.", () => CheckGraph(
            isStable: true, ("Product/1.0.0", "package"), ("Library/2.0.0", "project")));
        Rejected.With("Sample resolved prerelease Library/2.0.0-preview.1.", () => CheckGraph(
            isStable: true, ("Product/1.0.0", "package"), ("Library/2.0.0-preview.1", "package")));
        Rejected.With("Sample resolved unexpected package Library/2.0.0-preview.1.", () => CheckGraph(
            isStable: false, ("Product/1.0.0", "package"), ("Library/2.0.0-preview.1", "package")));
    }

    [Fact]
    public void RequiresExactlyTheExpectedFiles()
    {
        CheckFiles("text", Assembly, Documentation);
        CheckFiles("text", Assembly, Documentation, "_rels/.rels", "[Content_Types].xml");

        const string reason = "Unexpected or missing package files:";
        Rejected.With($"{reason} {Documentation}.", () => CheckFiles("text", Assembly));
        Rejected.With($"{reason} runtimes/extra.dll.", () => CheckFiles("text", Assembly, Documentation, "runtimes/extra.dll"));
        Rejected.With($"{reason} {Assembly}.", () => CheckFiles("text", Assembly, Documentation, Assembly));
        Rejected.With($"Empty package entry {Assembly}.", () => CheckFiles("", Assembly, Documentation));
    }

    [Fact]
    public void ListsWhatIsOnOneSideAndCountsRepeats()
    {
        Assert.Empty(PackageChecks.Differences(["a", "b", "b"], ["b", "a", "b"]));
        Assert.Equal(["a", "c"], PackageChecks.Differences(["b", "a"], ["c", "b"]));
        Assert.Equal(["a"], PackageChecks.Differences(["a", "a"], ["a"]));
        Assert.Equal(["a"], PackageChecks.Differences(["a"], ["a", "a"]));
        Assert.Equal(["A", "a"], PackageChecks.Differences(["a"], ["A"]));
    }

    [Fact]
    public void RequiresABuildToFailWithTheExpectedError()
    {
        var build = new FailingBuild("Sample", "CheckCount", "error CS1503:.*'string' to 'int'");

        PackageChecks.CheckRejected(
            "Sample", build, 1, "Program.cs(9,7): error CS1503: Argument 2: cannot convert\n from 'string' to 'int'");

        Rejected.With(
            "Sample must fail to build with CheckCount, but it succeeded.",
            () => PackageChecks.CheckRejected("Sample", build, 0, ""));
        Rejected.With(
            "Sample must fail to build with CheckCount and the error",
            () => PackageChecks.CheckRejected("Sample", build, 1, "Program.cs(9,7): error CS0103: The name does not exist"));
    }

    private static PackageManifest WithDependencies(params PackageDependency[] dependencies)
    {
        return s_manifest with { Groups = [new("net11.0", dependencies)] };
    }

    private static void CheckManifest(
        PackageManifest manifest, string[]? dependencies = null, string product = "1.0.0", string library = "2.0.0")
    {
        PackageChecks.CheckManifest(
            manifest, "Product", Versions(product, library), dependencies ?? ["Library"], Repository, s_commit);
    }

    private static void CheckGraph(bool isStable, params (string Name, string Type)[] libraries)
    {
        var graph = JsonSerializer.SerializeToElement(
            libraries.ToDictionary(library => library.Name, library => new { type = library.Type }));
        PackageChecks.CheckGraph(graph, "Sample", Versions("1.0.0", "2.0.0"), ["Product", "Library"], isStable);
    }

    private static Dictionary<string, string> Versions(string product, string library)
    {
        return new() { ["Product"] = product, ["Library"] = library, ["Other"] = "3.0.0" };
    }

    private static void CheckFiles(string content, params string[] paths)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var path in paths)
            {
                using var writer = new StreamWriter(archive.CreateEntry(path).Open());
                writer.Write(content);
            }
        }

        using var package = new ZipArchive(stream, ZipArchiveMode.Read);
        PackageChecks.CheckFiles(package, [Assembly, Documentation]);
    }
}
