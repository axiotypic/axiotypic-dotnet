// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Text.Json;

namespace Axiotypic.Engineering.Tests;

/// <summary>The publishing path, with no network, credentials or pushes.</summary>
public sealed class PackageFeedTests : IDisposable
{
    private static readonly SamplePackage s_analysis = new("Axiotypic.Analysis")
    {
        Dependencies = [new("Axiotypic.Values", "1.0.0"), new("FSharp.Core", "11.0.100")],
    };

    private readonly TemporaryDirectory _directory = new();
    private readonly FakeServer _server = new();
    private readonly HttpClient _http;
    private readonly PackageFeed _feed;
    private readonly IReadOnlyList<ReleasePackage> _packages;
    private readonly ReleasePackage _last;

    public PackageFeedTests()
    {
        _http = new(_server);
        _feed = new(_http, _server.Push, TimeSpan.Zero);
        var release = Path.Combine(_directory.Path, "release");
        s_analysis.Pack(release);
        new SamplePackage("Axiotypic.Values") { HasSymbols = true }.Pack(release);
        new SamplePackage("Axiotypic.Collections").Pack(release);
        _packages = ReleasePackages.Read(
            release, SamplePackage.ReleaseVersion, SamplePackage.Repository, SamplePackage.ReleaseCommit);
        _last = _packages[^1];
    }

    public void Dispose()
    {
        _http.Dispose();
        _server.Dispose();
        _directory.Dispose();
    }

    [Fact]
    public void ListsWhatTheFeedLacksWithoutAPush()
    {
        _server.Add(_packages[0]);

        Assert.Equal(["Axiotypic.Values", "Axiotypic.Analysis"], _feed.PlanUpload(_packages).Select(package => package.Id));
        Assert.Empty(_server.Uploads);
    }

    [Fact]
    public void StopsWhenTheFeedRefusesARead()
    {
        _server.Respond = _ => new(HttpStatusCode.Forbidden);

        Rejected.With("Cannot check Axiotypic.Collections (HTTP 403).", () => _feed.Publish(_packages, "token"));
        Assert.Empty(_server.Uploads);
    }

    [Fact]
    public void StopsBeforeTheFirstPushWhenTheLastPackageDiffers()
    {
        _server.Files[_last.Id] = Repack(s_analysis with { Content = "Changed assembly" });

        Assert.Throws<PackageConflictException>(() => _feed.Publish(_packages, "token"));
        Assert.Empty(_server.Uploads);
    }

    [Fact]
    public void DoesNotRetryDifferentContents()
    {
        _server.Files[_last.Id] = Repack(s_analysis with { Content = "Changed assembly" });

        Assert.Throws<PackageConflictException>(() => _feed.WaitFor(_last));
        Assert.Equal(1, _server.Downloads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IgnoresPackagingPartsAndARepositorySignature(bool isSigned)
    {
        _server.Files[_last.Id] = Repack(s_analysis with { IsSigned = isSigned });

        _feed.WaitFor(_last);

        Assert.Equal(1, _server.Downloads);
    }

    [Fact]
    public void RetriesAnUnreadableDownload()
    {
        _server.Files[_last.Id] = [1, 2, 3];

        Rejected.With("Cannot read axiotypic.analysis 1.0.0 from the feed as a package.", () => _feed.WaitFor(_last));
        Assert.Equal(12, _server.Downloads);
    }

    [Theory]
    [InlineData("index.json", 404)]
    [InlineData("index.json", 503)]
    [InlineData("index.json", 0)]
    [InlineData(".nupkg", 404)]
    [InlineData(".nupkg", 503)]
    [InlineData(".nupkg", 0)]
    public void RetriesAFaultThatPasses(string suffix, int status)
    {
        _server.Add(_last);
        var requests = 0;
        _server.Respond = path => !path.EndsWith(suffix, StringComparison.Ordinal) || ++requests > 1
            ? null
            // HttpClient reports a timeout in this way.
            : status == 0 ? throw new TaskCanceledException("Timeout.", new TimeoutException()) : new((HttpStatusCode)status);

        _feed.WaitFor(_last);

        Assert.Equal(2, requests);
    }

    [Fact]
    public void EndsWithTheLastErrorWhenAFaultPersists()
    {
        _server.Add(_last);
        var requests = 0;
        _server.Respond = path =>
        {
            if (!path.EndsWith(".nupkg", StringComparison.Ordinal))
            {
                return null;
            }

            requests++;
            return new(HttpStatusCode.ServiceUnavailable);
        };

        Rejected.With("Cannot download axiotypic.analysis 1.0.0 (HTTP 503).", () => _feed.WaitFor(_last));
        Assert.Equal(12, requests);
    }

    /// <summary>A release that stopped after its first push is finished, then run once more.</summary>
    [Fact]
    public void ResumesAPartialReleaseWithoutPushingAPackageTwice()
    {
        _server.Add(_packages[0]);

        _feed.Publish(_packages, "token");
        _feed.Publish(_packages, "token");

        Assert.Equal(["Axiotypic.Values", "Axiotypic.Analysis"], _server.Uploads);
        // Every run pushes the symbols, so that a rerun completes them.
        Assert.Equal(["Axiotypic.Values.1.0.0.snupkg", "Axiotypic.Values.1.0.0.snupkg"], _server.Symbols);
    }

    private byte[] Repack(SamplePackage package)
    {
        return File.ReadAllBytes(package.Pack(Path.Combine(_directory.Path, Path.GetRandomFileName())));
    }

    /// <summary>
    /// Stands in for the feed and for dotnet nuget push. A pushed package becomes visible through the read API.
    /// </summary>
    private sealed class FakeServer : HttpMessageHandler
    {
        private const string Suffix = $".{SamplePackage.ReleaseVersion}.nupkg";

        /// <summary>The packages on the feed. A feed ignores the case of a package's name.</summary>
        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Uploads { get; } = [];

        public List<string> Symbols { get; } = [];

        public int Downloads { get; private set; }

        /// <summary>Gives a response of its own to a path, or null for the usual one.</summary>
        public Func<string, HttpResponseMessage?> Respond { get; set; } = _ => null;

        public void Add(ReleasePackage package)
        {
            Files[package.Id] = File.ReadAllBytes(package.Path);
        }

        public void Push(IReadOnlyList<string> arguments)
        {
            Assert.Equal(["nuget", "push"], arguments.Take(2));
            Assert.Equal(["--source", PackageFeed.Source, "--api-key", "token"], arguments.Skip(3).Take(4));
            var name = Path.GetFileName(arguments[2]);
            if (name.EndsWith(".snupkg", StringComparison.Ordinal))
            {
                Assert.Equal(["--skip-duplicate"], arguments.Skip(7));
                Symbols.Add(name);
                return;
            }

            Assert.Equal(["--no-symbols"], arguments.Skip(7));
            var id = name[..^Suffix.Length];
            Files.Add(id, File.ReadAllBytes(arguments[2]));
            Uploads.Add(id);
        }

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            const string packages = "/axiotypic/axiotypic-dotnet/nuget/v3/packages/";
            var path = request.RequestUri!.AbsolutePath;
            Assert.StartsWith(packages, path, StringComparison.Ordinal);
            if (Respond(path) is { } response)
            {
                return response;
            }

            var parts = path[packages.Length..].Split('/');
            var id = parts[0];
            Assert.Equal(id.ToLowerInvariant(), id);
            if (!Files.TryGetValue(id, out var content))
            {
                return new(HttpStatusCode.NotFound);
            }

            if (parts is [_, "index.json"])
            {
                var versions = JsonSerializer.Serialize(new { versions = new[] { SamplePackage.ReleaseVersion } });
                return new(HttpStatusCode.OK) { Content = new StringContent(versions) };
            }

            Assert.Equal([SamplePackage.ReleaseVersion, $"{id}{Suffix}"], parts.Skip(1));
            Downloads++;
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(Send(request, cancellationToken));
        }
    }
}
