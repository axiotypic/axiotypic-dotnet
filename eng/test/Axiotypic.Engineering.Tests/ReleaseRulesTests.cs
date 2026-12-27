// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

public class ReleaseRulesTests
{
    private static readonly string[] s_tags =
        ["numerics/v0.18.0", "measurements/v0.3.0-preview.1", "v0.19.0-preview.2", "latest", "notes/v1"];

    [Fact]
    public void AcceptsTheVersionInThisCheckout()
    {
        ReleaseRules.CheckVersion(TemporaryDirectory.Source.Version);
    }

    [Theory]
    [InlineData("0.19.0")]
    [InlineData("1.0.0")]
    [InlineData("10.20.30")]
    [InlineData("1.0.0-preview.1")]
    [InlineData("1.0.0-rc.12")]
    public void AcceptsAReleaseVersion(string version)
    {
        ReleaseRules.CheckVersion(version);
    }

    [Theory]
    [InlineData("1.0")]
    [InlineData("1.0.0.0")]
    [InlineData("01.0.0")]
    [InlineData("1.0.0+build")]
    [InlineData("v1.0.0")]
    [InlineData("1.0.0-preview")]
    [InlineData("1.0.0-preview.0")]
    [InlineData("1.0.0-preview.01")]
    [InlineData("1.0.0-beta.1")]
    [InlineData("1.0.0-Preview.1")]
    [InlineData("1.0.0-rc.1.1")]
    [InlineData("1.0.0\n")]
    [InlineData("")]
    public void RejectsAnyOtherVersion(string version)
    {
        Rejected.With("Use MAJOR.MINOR.PATCH", () => ReleaseRules.CheckVersion(version));
    }

    [Theory]
    [InlineData("v0.20.0", "0.20.0")]
    [InlineData("v0.20.0-rc.1", "0.20.0-rc.1")]
    [InlineData("measurements/v0.3.0", "0.3.0")]
    [InlineData("latest", null)]
    [InlineData("v-next", null)]
    [InlineData("notes/v1", null)]
    [InlineData("v1.0", null)]
    [InlineData("Numerics/v9.0.0", null)]
    public void ReadsTheVersionOfAReleaseTag(string tag, string? version)
    {
        Assert.Equal(version, ReleaseRules.TagVersion(tag)?.ToString());
    }

    [Theory]
    [InlineData("0.19.0-preview.10")]
    [InlineData("0.19.0-rc.1")]
    [InlineData("0.19.0")]
    [InlineData("0.20.0")]
    [InlineData("1.0.0-preview.1")]
    public void AcceptsAVersionAfterEveryEarlierRelease(string version)
    {
        ReleaseRules.CheckAdvance(version, s_tags);
    }

    [Theory]
    [InlineData("0.18.0", "numerics/v0.18.0")]
    [InlineData("0.19.0-preview.1", "v0.19.0-preview.2")]
    [InlineData("0.19.0-preview.2", "v0.19.0-preview.2")]
    [InlineData("0.17.0", "numerics/v0.18.0")]
    public void RejectsAVersionThatDoesNotAdvance(string version, string tag)
    {
        Rejected.With(
            $"{version} must advance past the earlier release {tag}.", () => ReleaseRules.CheckAdvance(version, s_tags));
    }

    [Theory]
    [InlineData("0.23.1")]
    [InlineData("0.23.2-rc.1")]
    [InlineData("1.2.4")]
    public void AcceptsAFixToAnOlderLine(string version)
    {
        ReleaseRules.CheckFix(version, ["v0.23.0", "v0.24.0", "v0.24.1", "v1.2.0", "v1.2.3", "v2.0.0"]);
    }

    [Theory]
    [InlineData("0.23.0", "0.23.0 must advance past the earlier release v0.23.0.")]
    [InlineData("0.23.1", "0.23.1 must advance past the earlier release v0.23.1.")]
    [InlineData("0.23.1-rc.1", "0.23.1-rc.1 must advance past the earlier release v0.23.1.")]
    [InlineData("0.22.1", "Release 0.22.0 from main before a fix to it.")]
    [InlineData("0.25.0", "Release 0.25.0 from main before a fix to it.")]
    public void RejectsAnyOtherVersionFromTheBranchOfALine(string version, string message)
    {
        Rejected.With(message, () => ReleaseRules.CheckFix(version, ["v0.22.0-rc.1", "v0.23.0", "v0.23.1", "v0.24.0"]));
    }

    [Theory]
    [InlineData("0.25.0", "v0.24.0", true)]
    [InlineData("0.24.1", "v0.24.0", true)]
    [InlineData("0.23.2", "v0.23.1", false)]
    [InlineData("0.25.0-preview.2", "v0.25.0-preview.1", false)]
    [InlineData("0.19.0", null, false)]
    public void ComparesAReleaseWithTheOthers(string version, string? previous, bool isLatest)
    {
        string[] tags = ["numerics/v0.18.0", "v0.23.0", "v0.24.0", "v0.23.1", "v0.25.0-preview.1", "latest"];
        Assert.Equal(previous, ReleaseRules.PreviousRelease(version, tags));
        Assert.Equal(isLatest, ReleaseRules.IsLatest(version, tags));
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public void ReleasesAFixFromTheBranchOfItsLine()
    {
        using var directory = new TemporaryDirectory();
        var origin = new GitRepository(Directory.CreateDirectory(Path.Combine(directory.Path, "origin")).FullName);
        origin.Commit("1.0.0");
        origin.Git("tag", "v1.0.0");
        origin.Commit("1.1.0");
        origin.Git("tag", "v1.1.0");
        origin.Git("switch", "--quiet", "--create", "release/1.0", "v1.0.0");
        var commit = origin.Commit("1.0.1");
        origin.Git("tag", "v1.0.1");
        var path = Path.Combine(directory.Path, "checkout");
        origin.Git("clone", "--quiet", origin.Path, path);
        var checkout = new Checkout(path);

        Assert.Equal(new Release("1.0.1", commit, "v1.0.0", IsLatest: false), ReleaseRules.CheckCheckout(checkout, "v1.0.1"));

        // Another line's version cannot come from this branch, even when it is new.
        var clone = new GitRepository(path);
        clone.Commit("1.2.0");
        clone.Git("update-ref", "refs/remotes/origin/release/1.0", "HEAD");
        Rejected.With(
            "Release a commit on main, or on release/1.2 for a fix to that line.",
            () => ReleaseRules.CheckCheckout(checkout, tag: null));
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public void ChecksTheTagAndTheCommitOfACheckout()
    {
        using var directory = new TemporaryDirectory();
        var origin = new GitRepository(Directory.CreateDirectory(Path.Combine(directory.Path, "origin")).FullName);
        origin.Commit("1.0.0");
        origin.Git("tag", "v1.0.0");
        var commit = origin.Commit("1.1.0");
        origin.Git("tag", "--annotate", "v1.1.0", "--message", "1.1.0");
        var path = Path.Combine(directory.Path, "checkout");
        origin.Git("clone", "--quiet", origin.Path, path);
        var checkout = new Checkout(path);

        // A release names its tag. A rehearsal has none, so the version must also be new.
        Assert.Equal(new Release("1.1.0", commit, "v1.0.0", IsLatest: true), ReleaseRules.CheckCheckout(checkout, "v1.1.0"));
        Rejected.With(
            "1.1.0 must advance past the earlier release v1.1.0.", () => ReleaseRules.CheckCheckout(checkout, tag: null));
        Rejected.With(
            "The tag v1.0.0 does not match 1.1.0 in eng/Version.props.",
            () => ReleaseRules.CheckCheckout(checkout, "v1.0.0"));

        // The tag moves, then disappears, after the checkout.
        origin.Git("tag", "--force", "v1.1.0", "v1.0.0");
        Rejected.With("v1.1.0 was deleted or moved.", () => ReleaseRules.CheckCheckout(checkout, "v1.1.0"));
        origin.Git("tag", "--delete", "v1.1.0");
        Rejected.With("v1.1.0 was deleted or moved.", () => ReleaseRules.CheckCheckout(checkout, "v1.1.0"));

        // A later commit has the same version but not the tag, and it is not on main.
        var clone = new GitRepository(path);
        clone.Commit("1.1.0");
        Rejected.With(
            "Release a commit on main, or on release/1.1 for a fix to that line.",
            () => ReleaseRules.CheckCheckout(checkout, "v1.1.0"));
        clone.Git("update-ref", "refs/remotes/origin/main", "HEAD");
        Rejected.With("v1.1.0 does not identify this commit.", () => ReleaseRules.CheckCheckout(checkout, "v1.1.0"));
    }
}
