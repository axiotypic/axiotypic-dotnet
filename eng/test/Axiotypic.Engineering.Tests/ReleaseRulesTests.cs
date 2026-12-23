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
        Assert.Equal(("1.1.0", commit), ReleaseRules.CheckCheckout(checkout, "v1.1.0"));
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
        Rejected.With("Release a commit on main.", () => ReleaseRules.CheckCheckout(checkout, "v1.1.0"));
        clone.Git("update-ref", "refs/remotes/origin/main", "HEAD");
        Rejected.With("v1.1.0 does not identify this commit.", () => ReleaseRules.CheckCheckout(checkout, "v1.1.0"));
    }
}
