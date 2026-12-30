// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Nodes;

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>How releases are ordered, and which bundles are read.</summary>
public sealed class ReleaseTests
{
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";
    private static readonly string s_sha256 = new('a', 64);

    [Fact]
    public void Versions_order_by_their_numbers_and_then_their_labels()
    {
        string[] ordered = ["v1.0-alpha", "v1.0-alpha.1", "v1.0-alpha.2", "v1.0-alpha.10", "v1.0-alpha.beta", "v1.0-rc.1", "v1.0-rc.99999999999999999999", "v1.0-rc.100000000000000000000", "v1.0-rc.100000000000000000000a", "v1.0", "v1.0.0.1", "v1.2", "v1.10", "v2026.3.1"];
        var versions = ordered.Select(tag => ReleaseVersion.TryParseTag(tag, "v")!).ToList();

        for (var left = 0; left < versions.Count; left++)
        {
            for (var right = 0; right < versions.Count; right++)
            {
                Assert.True(Math.Sign(versions[left].CompareTo(versions[right])) == Math.Sign(left.CompareTo(right)), $"{ordered[left]} and {ordered[right]}");
            }
        }
    }

    [Theory]
    [InlineData("1.0.0")]
    [InlineData("v1")]
    [InlineData("v1.0.0+build")]
    [InlineData("v1.0.0\n")]
    [InlineData("vnext")]
    [InlineData("v1.\u0661")]
    public void A_tag_that_names_no_version_is_not_one(string tag) => Assert.Null(ReleaseVersion.TryParseTag(tag, "v"));

    [Theory]
    [InlineData("v1.1.0", ReleaseOrder.Newer, GateOutcome.Passed)]
    [InlineData("v1.0.0", ReleaseOrder.Retry, GateOutcome.Passed)]
    [InlineData("v0.9.0", ReleaseOrder.Older, GateOutcome.Refused)]
    [InlineData("v1.0.0.0", ReleaseOrder.Unordered, GateOutcome.Refused)]
    [InlineData("nightly", ReleaseOrder.Unordered, GateOutcome.Refused)]
    public void A_release_is_ordered_against_the_last_one(string tag, ReleaseOrder order, GateOutcome outcome)
    {
        var (gate, prior) = Evaluate(new JournalSettings(), tag, [Row("example/shop", "v1.0.0")]);

        Assert.Equal((order, outcome), (prior.Order, gate.Outcome));
    }

    [Fact]
    public void A_row_without_a_repository_belongs_to_the_one_the_settings_name()
    {
        var row = Row(null, "v2.0.0");

        Assert.Equal(ReleaseOrder.Older, Evaluate(new JournalSettings(), "v1.0.0", [row]).Prior.Order);
        Assert.Equal(ReleaseOrder.Older, Evaluate(new JournalSettings { RepositoryForUnnamedRows = "Example/Shop" }, "v1.0.0", [row]).Prior.Order);
        Assert.Equal(ReleaseOrder.MovedHere, Evaluate(new JournalSettings { RepositoryForUnnamedRows = "example/monolith" }, "v1.0.0", [row]).Prior.Order);
    }

    [Fact]
    public void A_row_that_names_no_release_does_not_hide_the_release_before_it()
    {
        var (unnamed, named, other) = (Row("example/shop", null), Row("example/shop", "v2.0.0"), Row("example/other", "v5.0.0"));

        Assert.Equal(ReleaseOrder.NoPriorRelease, Evaluate(new JournalSettings(), "v1.0.0", [unnamed]).Prior.Order);
        var (gate, prior) = Evaluate(new JournalSettings(), "v1.0.0", [unnamed, unnamed, named]);
        Assert.Equal((GateOutcome.Refused, ReleaseOrder.Older, "v2.0.0"), (gate.Outcome, prior.Order, prior.Release));
        Assert.Equal(ReleaseOrder.Newer, Evaluate(new JournalSettings(), "v2.1.0", [unnamed, named]).Prior.Order);
        // The other repository's schema replaced v2.0.0.
        Assert.Equal(ReleaseOrder.NoPriorRelease, Evaluate(new JournalSettings(), "v1.0.0", [unnamed, other, named]).Prior.Order);
    }

    [Fact]
    public void A_return_must_name_the_repository_that_published_last()
    {
        var rows = new[] { Row("example/other", "v5.0.0"), Row("example/shop", "v1.0.0") };

        Assert.Equal(ReleaseOrder.MovedAway, Evaluate(new JournalSettings(), "v1.1.0", rows).Prior.Order);
        Assert.Equal(ReleaseOrder.MovedAway, Evaluate(new JournalSettings(), "v1.1.0", rows, "example/third").Prior.Order);
        Assert.Equal(ReleaseOrder.MovedBack, Evaluate(new JournalSettings(), "v1.1.0", rows, "Example/Other").Prior.Order);
        // Once it has published again, its own releases order as before.
        Assert.Equal(ReleaseOrder.Older, Evaluate(new JournalSettings(), "v1.0.0", [Row("example/shop", "v1.1.0"), .. rows], "example/other").Prior.Order);
    }

    [Fact]
    public async Task A_manifest_is_written_the_same_way_each_time_and_read_back()
    {
        using var directory = new TestDirectory();
        await DacpacFile.WriteAsync(directory.FullName);
        var settings = new BundleSettings();
        var manifest = await BundleManifest.CreateAsync(
            directory.FullName, settings, "example/shop", "1.2.0", Commit, new Dictionary<string, string> { ["shop"] = "src\\Shop\\Shop.sqlproj" }, TestContext.Current.CancellationToken);
        await manifest.WriteAsync(directory.FullName, settings, TestContext.Current.CancellationToken);
        var first = await File.ReadAllBytesAsync(Path.Combine(directory.FullName, "schemas.json"), TestContext.Current.CancellationToken);

        var read = await BundleManifest.ReadAsync(directory.FullName, settings, TestContext.Current.CancellationToken);
        await read.WriteAsync(directory.FullName, settings, TestContext.Current.CancellationToken);

        Assert.Equal(first, await File.ReadAllBytesAsync(Path.Combine(directory.FullName, "schemas.json"), TestContext.Current.CancellationToken));
        Assert.Equal(("axiotypic-schema-bundle/1", "v1.2.0"), (read.Format, read.Tag));
        Assert.Equal("src/Shop/Shop.sqlproj", Assert.Single(read.Databases).Project);
    }

    [Theory]
    [InlineData("format", "other/1", "axiotypic-schema-bundle/1")]
    [InlineData("repository", "my shop", "'repository'")]
    [InlineData("version", "latest", "'version'")]
    [InlineData("tag", "v1.3.0", "the tag of its version")]
    [InlineData("commit", "0123456", "'commit'")]
    [InlineData("previous_tag", "stable", "'previous_tag'")]
    [InlineData("extra", "x", "'extra'")]
    [InlineData("databases/0/file", "../shop.dacpac", "not shop.dacpac")]
    [InlineData("databases/0/project", "src/\n../shop.sqlproj", "'project'")]
    [InlineData("databases/0/project", "src/\0shop.sqlproj", "'project'")]
    [InlineData("databases/0/id", "sh op", "'id'")]
    [InlineData("databases/0/sha256", "abc", "'sha256'")]
    [InlineData("databases/0/fingerprint", "x", "'fingerprint'")]
    public void A_manifest_that_breaks_its_format_is_refused(string path, string value, string expected)
    {
        ArgumentNullException.ThrowIfNull(path);
        var manifest = Manifest();
        var parent = path.Split('/').SkipLast(1).Aggregate<string, JsonNode>(manifest, (node, part) => int.TryParse(part, out var index) ? node[index]! : node[part]!);
        parent[path.Split('/')[^1]] = value;

        var exception = Assert.Throws<SqlDeploymentException>(() => BundleManifest.Parse(manifest.ToJsonString(), "The manifest", new BundleSettings()));

        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_database_cannot_list_the_same_step_twice_even_on_different_sides()
    {
        var manifest = Manifest();
        var steps = manifest["databases"]![0]!["added_steps"]!.AsArray();
        foreach (var side in new[] { "pre", "post" })
        {
            steps.Add(new JsonObject { ["id"] = "20270104_fill_notes", ["side"] = side, ["script_hash"] = s_sha256 });
        }

        var error = Assert.Throws<SqlDeploymentException>(() => BundleManifest.Parse(manifest.ToJsonString(), "The manifest", new BundleSettings()));

        Assert.Contains("20270104_fill_notes", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_invalid_step_side_cannot_be_written_as_post_deployment()
    {
        using var directory = new TestDirectory();
        var settings = new BundleSettings();
        var manifest = BundleManifest.Parse(Manifest().ToJsonString(), "The manifest", settings);
        var step = new BundleStep("20270104_fill_notes", (StepSide)42, s_sha256);
        manifest = manifest with { Databases = [manifest.Databases[0] with { AddedSteps = [step] }] };

        await Assert.ThrowsAsync<SqlDeploymentException>(() => manifest.WriteAsync(directory.FullName, settings, TestContext.Current.CancellationToken));

        Assert.False(File.Exists(Path.Combine(directory.FullName, settings.ManifestFile)));
    }

    [Fact]
    public void A_tag_must_fit_the_journal_without_truncation()
    {
        var manifest = Manifest();
        var version = "1.0-" + new string('a', 252);
        manifest["version"] = version;
        manifest["tag"] = "v" + version;

        var error = Assert.Throws<SqlDeploymentException>(() => BundleManifest.Parse(manifest.ToJsonString(), "The manifest", new BundleSettings()));

        Assert.Contains("256", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_manifest_cannot_give_two_values_for_a_member()
    {
        var text = Manifest().ToJsonString().Replace("\"id\":", "\"id\":\"other\",\"id\":", StringComparison.Ordinal);

        Assert.Throws<SqlDeploymentException>(() => BundleManifest.Parse(text, "The manifest", new BundleSettings()));
    }

    [Fact]
    public async Task A_database_id_is_checked_before_looking_for_its_file()
    {
        using var directory = new TestDirectory();
        var error = await Assert.ThrowsAsync<SqlDeploymentException>(() => BundleManifest.CreateAsync(
            directory.FullName, new BundleSettings(), "example/shop", "1.0", Commit,
            new Dictionary<string, string> { ["../other"] = "Shop.sqlproj" }, TestContext.Current.CancellationToken));

        Assert.Contains("database id", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("shop.dacpac")]
    [InlineData("Shop.DACPAC")]
    [InlineData("shop.dacpac. ")]
    public async Task A_manifest_cannot_replace_its_own_DACPAC(string file)
    {
        using var directory = new TestDirectory();
        var path = await DacpacFile.WriteAsync(directory.FullName);
        var token = TestContext.Current.CancellationToken;
        var original = await File.ReadAllBytesAsync(path, token);
        var manifest = BundleManifest.Parse(Manifest().ToJsonString(), "The manifest", new BundleSettings());
        var settings = new BundleSettings { ManifestFile = file };

        await Assert.ThrowsAsync<SqlDeploymentException>(() => manifest.WriteAsync(directory.FullName, settings, token));
        Assert.Equal(original, await File.ReadAllBytesAsync(path, token));
    }

    [Fact]
    public async Task A_manifest_cannot_be_written_outside_the_bundle()
    {
        using var directory = new TestDirectory();
        var bundle = Directory.CreateDirectory(Path.Combine(directory.FullName, "bundle"));
        var manifest = BundleManifest.Parse(Manifest().ToJsonString(), "The manifest", new BundleSettings());
        var settings = new BundleSettings { ManifestFile = "../other.json" };

        await Assert.ThrowsAsync<SqlDeploymentException>(() => manifest.WriteAsync(bundle.FullName, settings, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Path.Combine(directory.FullName, "other.json")));
    }

    [Theory]
    [InlineData("model.xml")]
    [InlineData("MODEL.XML")]
    [InlineData("DacMetadata.xml")]
    [InlineData("predeploy.sql")]
    [InlineData("postdeploy.sql")]
    [InlineData("refactor.xml")]
    public async Task The_parts_used_to_review_a_DACPAC_must_be_unambiguous(string part)
    {
        using var directory = new TestDirectory();
        var path = await DacpacFile.WriteAsync(directory.FullName, "", (part, "one"), (part, "two"));

        var error = await Assert.ThrowsAsync<SqlDeploymentException>(() => Dacpac.OpenAsync(path, TestContext.Current.CancellationToken));
        Assert.Contains(part, error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Another_format_can_be_read_with_its_additional_members()
    {
        var settings = new BundleSettings { Formats = [new BundleFormat { Name = "shop/1", AdditionalDatabaseMembers = ["fingerprint"] }, new BundleFormat { Name = "shop/2" }] };
        var manifest = Manifest();
        manifest["format"] = "shop/1";

        var missing = Assert.Throws<SqlDeploymentException>(() => BundleManifest.Parse(manifest.ToJsonString(), "The manifest", settings));
        manifest["databases"]![0]!["fingerprint"] = null;

        Assert.Contains("'fingerprint'", missing.Message, StringComparison.Ordinal);
        Assert.Equal("shop/1", BundleManifest.Parse(manifest.ToJsonString(), "The manifest", settings).Format);
    }

    private static JsonObject Manifest() => new()
    {
        ["format"] = "axiotypic-schema-bundle/1",
        ["repository"] = "example/shop",
        ["version"] = "1.2.0",
        ["tag"] = "v1.2.0",
        ["commit"] = Commit,
        ["previous_tag"] = "v1.2.0-rc.1",
        ["previous_commit"] = null,
        ["databases"] = new JsonArray(new JsonObject
        {
            ["id"] = "shop",
            ["project"] = "src/Shop.sqlproj",
            ["file"] = "shop.dacpac",
            ["sha256"] = s_sha256,
            ["added_steps"] = new JsonArray(),
        }),
    };

    private static AppliedRelease Row(string? repository, string? tag) => new(repository, tag, Commit, s_sha256, DateTimeOffset.UnixEpoch, null);

    private static (GateResult Gate, PriorRelease Prior) Evaluate(JournalSettings journal, string tag, IReadOnlyList<AppliedRelease> rows, string? returnedFrom = null) =>
        ReleaseOrdering.Evaluate(
            new SqlDeploymentSettings { Journal = journal },
            "the database",
            new ReleaseRequest { BundleDirectory = "bundle", Repository = "example/shop", Tag = tag, Commit = Commit, ReturnedFrom = returnedFrom },
            s_sha256,
            journal: true,
            rows);
}
