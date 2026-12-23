// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace Axiotypic.Engineering;

/// <summary>The feed that releases go to. Reading it needs no credentials.</summary>
/// <param name="http">Reads the feed.</param>
/// <param name="push">Runs dotnet with the arguments that push a package.</param>
/// <param name="retryDelay">How long to wait for a pushed package before looking again.</param>
internal sealed class PackageFeed(HttpClient http, Action<IReadOnlyList<string>> push, TimeSpan retryDelay)
{
    /// <summary>The public Axiotypic feed on feedz.io.</summary>
    public const string Source = Base + "/index.json";

    private const string Base = "https://f.feedz.io/axiotypic/axiotypic-dotnet/nuget";
    private const int Attempts = 12;

    /// <summary>
    /// Finds the packages that the feed lacks. It checks every package before the first push, so that a conflict stops the
    /// release before it starts.
    /// </summary>
    public IReadOnlyList<ReleasePackage> PlanUpload(IEnumerable<ReleasePackage> packages)
    {
        List<ReleasePackage> pending = [];
        foreach (var package in packages)
        {
            if (HasVersion(package))
            {
                CheckContents(package);
                Console.WriteLine($"Already on the feed with the same contents: {package.Id}");
            }
            else
            {
                pending.Add(package);
            }
        }

        return pending;
    }

    /// <summary>Pushes the packages that the feed lacks, in order, and checks each one on the feed.</summary>
    public void Publish(IReadOnlyList<ReleasePackage> packages, string token)
    {
        foreach (var package in PlanUpload(packages))
        {
            // Without --skip-duplicate a concurrent push fails, and the next attempt compares its contents.
            push(["nuget", "push", package.Path, "--source", Source, "--api-key", token, "--no-symbols"]);
            WaitFor(package);
        }

        // Symbols go last, for every package, so that a rerun completes the symbols of an earlier attempt.
        foreach (var symbols in packages.Select(package => package.Symbols).OfType<string>())
        {
            push(["nuget", "push", symbols, "--source", Source, "--api-key", token, "--skip-duplicate"]);
        }
    }

    /// <summary>Waits until the feed serves a package with the expected contents.</summary>
    /// <exception cref="PackageConflictException">The feed has other contents, which is final even on the first read.</exception>
    public void WaitFor(ReleasePackage package)
    {
        // The version list and the package can become visible at different times after a push.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (!HasVersion(package))
                {
                    throw new CheckFailedException($"{package.Id} {package.Version} did not appear on the feed.");
                }

                CheckContents(package);
                return;
            }
            catch (Exception exception) when (attempt < Attempts && IsTransient(exception))
            {
                Thread.Sleep(retryDelay);
            }
        }
    }

    // HttpClient reports a timeout as a canceled task.
    private static bool IsTransient(Exception exception)
    {
        return exception is (CheckFailedException and not PackageConflictException)
            or HttpRequestException or TaskCanceledException or IOException;
    }

    private bool HasVersion(ReleasePackage package)
    {
        using var response = Get($"{package.Id.ToLowerInvariant()}/index.json");
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new CheckFailedException($"Cannot check {package.Id} (HTTP {(int)response.StatusCode}).");
        }

        try
        {
            using var stream = response.Content.ReadAsStream();
            using var index = JsonDocument.Parse(stream);
            var version = package.Version.ToLowerInvariant();
            return index.RootElement.GetProperty("versions").EnumerateArray().Any(item => item.GetString() == version);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new CheckFailedException($"Invalid version list for {package.Id}.", exception);
        }
    }

    private void CheckContents(ReleasePackage package)
    {
        var name = package.Id.ToLowerInvariant();
        var version = package.Version.ToLowerInvariant();
        using var response = Get($"{name}/{version}/{name}.{version}.nupkg");
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new CheckFailedException($"Cannot download {name} {version} (HTTP {(int)response.StatusCode}).");
        }

        using var remote = response.Content.ReadAsStream();
        using var local = File.OpenRead(package.Path);
        var published = HashContents(remote, $"{name} {version} from the feed");
        if (published.Count == 0 || !published.SequenceEqual(HashContents(local, package.Path)))
        {
            throw new PackageConflictException(
                $"{package.Id} {package.Version} is on the feed with different contents.");
        }
    }

    /// <summary>
    /// Hashes what a package delivers. It leaves out the packaging parts that change each time a package is packed, and a
    /// repository signature that a feed may add.
    /// </summary>
    private static List<(string Name, string Hash)> HashContents(Stream stream, string name)
    {
        try
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            List<(string Name, string Hash)> contents = [];
            foreach (var entry in archive.Entries.Where(
                entry => entry.FullName != ".signature.p7s" && !PackageChecks.IsPackagingPart(entry)))
            {
                using var content = entry.Open();
                contents.Add((entry.FullName, Convert.ToHexString(SHA256.HashData(content))));
            }

            contents.Sort(static (left, right) =>
            {
                var order = string.CompareOrdinal(left.Name, right.Name);
                return order != 0 ? order : string.CompareOrdinal(left.Hash, right.Hash);
            });
            return contents;
        }
        catch (InvalidDataException exception)
        {
            throw new CheckFailedException($"Cannot read {name} as a package. {exception.Message}", exception);
        }
    }

    /// <summary>Reads the NuGet flat container, which the service index names PackageBaseAddress.</summary>
    private HttpResponseMessage Get(string resource)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Base}/v3/packages/{resource}");
        return http.Send(request);
    }
}
