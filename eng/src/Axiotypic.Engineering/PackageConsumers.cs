// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace Axiotypic.Engineering;

/// <summary>Restores, builds and runs the standalone programs that use a family's packages.</summary>
/// <param name="checkout">The checkout that holds the family.</param>
/// <param name="contract">The family's contract.</param>
/// <param name="work">The directory that holds the feed and NuGet.config for this run.</param>
/// <param name="fixtures">The directory of exchange files for the consumers to read, if the family has any.</param>
internal sealed class PackageConsumers(Checkout checkout, PackageContract contract, string work, string? fixtures)
{
    private readonly string _cache = Path.Combine(work, "cache");
    private readonly string[] _options = fixtures is null ? [] : [$"-p:FixtureDirectory={fixtures}"];

    /// <summary>Runs every consumer against the packages in the feed.</summary>
    public void Run()
    {
        foreach (var consumer in contract.Settings.Consumers.Keys.Order(StringComparer.Ordinal))
        {
            Run(consumer);
            Console.WriteLine($"Passed {consumer}");
        }
    }

    /// <summary>Restores a consumer from the feed, checks what it resolved and publishes it.</summary>
    /// <param name="consumer">The consumer to publish.</param>
    /// <param name="directory">The directory for the build and the published files.</param>
    /// <param name="properties">MSBuild options for the restore and the build.</param>
    /// <returns>The directory of the published files.</returns>
    public string Publish(string consumer, string directory, params IReadOnlyList<string> properties)
    {
        var project = FindProject(consumer);
        var build = Path.Combine(directory, "build");
        string[] options = [.. _options, .. properties];
        Command.RunDotNet(checkout.Root,
            [
                "restore", project, "--configfile", Path.Combine(work, "NuGet.config"), "--packages", _cache,
                "--artifacts-path", build, "--no-http-cache", "--verbosity", "quiet", .. options,
            ]);
        var expected = contract.ExpectedGraph(consumer);
        using (var stream = File.OpenRead(Path.Combine(build, "obj", consumer, "project.assets.json")))
        using (var assets = JsonDocument.Parse(stream))
        {
            var isStable = !contract.Candidate.Contains('-', StringComparison.Ordinal);
            PackageChecks.CheckGraph(
                assets.RootElement.GetProperty("libraries"), consumer, contract.Versions, expected, isStable);
        }

        foreach (var id in expected.Where(ReleasePackage.IsOwn))
        {
            CheckArchive(consumer, id);
        }

        var output = Path.Combine(directory, consumer);
        Command.RunDotNet(
            checkout.Root,
            ["publish", .. BuildArguments(project, build, options), "-o", output, "--verbosity", "quiet"]);
        return output;
    }

    /// <summary>Finds the program among the published files of a consumer.</summary>
    public static string FindProgram(string output, string consumer)
    {
        return Path.Combine(output, OperatingSystem.IsWindows() ? $"{consumer}.exe" : consumer);
    }

    private static string[] BuildArguments(string project, string build, IEnumerable<string> options)
    {
        return [project, "-c", "Release", "--no-restore", "--artifacts-path", build, .. options];
    }

    private string FindProject(string consumer)
    {
        return PackageBuild.FindProject(Path.Combine(contract.ConsumerDirectory, consumer), consumer);
    }

    private void Run(string consumer)
    {
        var output = Publish(consumer, work);
        var build = BuildArguments(FindProject(consumer), Path.Combine(work, "build"), _options);
        // The same project has just built without the property, so only the code that the property adds can fail.
        foreach (var failing in contract.Settings.FailingBuilds.Where(failing => failing.Consumer == consumer))
        {
            var result = Command.Capture(checkout.Root, "dotnet", ["build", .. build, $"-p:{failing.Property}=true"]);
            PackageChecks.CheckRejected(
                consumer, failing, result.ExitStatus.ExitCode, result.StandardOutput + result.StandardError);
            Console.WriteLine($"Rejected {consumer} with {failing.Property}");
        }

        var status = Process.Run(
            new ProcessStartInfo(FindProgram(output, consumer)) { WorkingDirectory = checkout.Root });
        if (status.ExitCode != 0)
        {
            throw new CheckFailedException($"{consumer} failed with exit code {status.ExitCode}.");
        }
    }

    /// <summary>A cached version with the same identity must never stand in for the package under test.</summary>
    private void CheckArchive(string consumer, string id)
    {
        var version = contract.Versions[id];
        var name = id.ToLowerInvariant();
        var cached = version.ToLowerInvariant();
        var restored = Path.Combine(_cache, name, cached, $"{name}.{cached}.nupkg");
        var built = Path.Combine(work, "feed", $"{id}.{version}.nupkg");
        if (!Hash(restored).SequenceEqual(Hash(built)))
        {
            throw new CheckFailedException($"Unexpected archive for {id} {version} in {consumer}.");
        }
    }

    private static byte[] Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return SHA256.HashData(stream);
    }
}
