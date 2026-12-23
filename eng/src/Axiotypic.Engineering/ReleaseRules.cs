// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.RegularExpressions;

namespace Axiotypic.Engineering;

/// <summary>The release rules in docs/versioning.md. Every package takes the one version in eng/Version.props.</summary>
internal static partial class ReleaseRules
{
    /// <summary>
    /// Semantic Versioning 2.0.0 without build metadata. The only prerelease labels are preview.N and rc.N.
    /// </summary>
    [GeneratedRegex(@"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-(preview|rc)\.[1-9][0-9]*)?\z")]
    private static partial Regex ReleaseVersion { get; }

    /// <summary>
    /// A release tag is v followed by the version. Before 0.19.0, each family had its own tags, such as numerics/v0.18.0.
    /// </summary>
    [GeneratedRegex(@"^(?:[a-z][a-z0-9-]*/)?v([0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?)\z")]
    private static partial Regex ReleaseTag { get; }

    public static void CheckVersion(string version)
    {
        if (!ReleaseVersion.IsMatch(version))
        {
            throw new CheckFailedException(
                $"Use MAJOR.MINOR.PATCH with an optional -preview.N or -rc.N label, not '{version}'.");
        }
    }

    /// <summary>Returns the version that a release tag names, or null if it is not a release tag.</summary>
    public static SemanticVersion? TagVersion(string tag)
    {
        var match = ReleaseTag.Match(tag);
        return match.Success && SemanticVersion.TryParse(match.Groups[1].Value, out var version) ? version : null;
    }

    public static void CheckAdvance(string version, IEnumerable<string> tags)
    {
        var parsed = SemanticVersion.Parse(version);
        foreach (var tag in tags)
        {
            if (TagVersion(tag) is { } earlier && earlier.CompareTo(parsed) >= 0)
            {
                throw new CheckFailedException($"{version} must advance past the earlier release {tag}.");
            }
        }
    }

    /// <summary>
    /// Checks that a checkout can be released, and returns its version and commit. With a tag, the tag must be v and the
    /// version, on this commit. Without one, this rehearses the version that main declares.
    /// </summary>
    public static (string Version, string Commit) CheckCheckout(Checkout checkout, string? tag)
    {
        var root = checkout.Root;
        var version = checkout.Version;
        CheckVersion(version);
        if (tag is not null && tag != $"v{version}")
        {
            throw new CheckFailedException($"The tag {tag} does not match {version} in eng/Version.props.");
        }

        var commit = Command.Git(root, "A release requires a Git checkout.", "rev-parse", "--verify", "HEAD");
        Command.Git(root, "Release a commit on main.", "merge-base", "--is-ancestor", "HEAD", "refs/remotes/origin/main");
        if (tag is not null)
        {
            var name = $"refs/tags/{tag}";
            var wrong = $"{tag} does not identify this commit.";
            if (Command.Git(root, wrong, "rev-parse", "--verify", $"{name}^{{commit}}") != commit)
            {
                throw new CheckFailedException(wrong);
            }

            // A rerun can check out an old event ref. Check that the tag on the remote has not moved.
            var moved = $"{tag} was deleted or moved.";
            var local = Command.Git(root, wrong, "rev-parse", "--verify", name);
            if (Command.Git(root, moved, "ls-remote", "--exit-code", "--refs", "origin", name) != $"{local}\t{name}")
            {
                throw new CheckFailedException(moved);
            }
        }

        var tags = Command.Git(root, "Cannot list the release tags.", "tag", "--list")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        CheckAdvance(version, tags.Where(other => other != tag));
        ApiLists.CheckShipped(checkout);
        return (version, commit);
    }
}
