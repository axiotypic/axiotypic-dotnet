// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.RegularExpressions;

namespace Axiotypic.Engineering;

/// <summary>A release that the rules allow.</summary>
/// <param name="Version">The version of every package.</param>
/// <param name="Commit">The commit that the packages are built from.</param>
/// <param name="Previous">The tag of the release that the notes start from, if there is one.</param>
/// <param name="IsLatest">Whether no other stable release is later. A fix to an older line is not the latest.</param>
internal sealed record Release(string Version, string Commit, string? Previous, bool IsLatest);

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

    /// <summary>Checks that a release from main is later than every other one, including the fixes to older lines.</summary>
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
    /// Checks that a release from a line's own branch is a fix: main released the line, and the version is later than
    /// every release in it. Later lines do not count.
    /// </summary>
    public static void CheckFix(string version, IEnumerable<string> tags)
    {
        var line = SemanticVersion.Parse(version).Line;
        string[] releases = [.. tags.Where(tag => TagVersion(tag)?.Line == line)];
        if (!releases.Contains($"v{line}.0"))
        {
            throw new CheckFailedException($"Release {line}.0 from main before a fix to it.");
        }

        CheckAdvance(version, releases);
    }

    /// <summary>
    /// Returns the tag of the release that the notes of a new one start from, or null for the first. A stable release
    /// follows the last stable one, and a pre-release follows the last release of either kind.
    /// </summary>
    public static string? PreviousRelease(string version, IEnumerable<string> tags)
    {
        var parsed = SemanticVersion.Parse(version);
        var previous = Releases(tags)
            .Where(release => release.CompareTo(parsed) < 0 && (parsed.IsPrerelease || !release.IsPrerelease))
            .Max();
        return previous is null ? null : $"v{previous}";
    }

    /// <summary>Returns whether a version is stable and no other stable release is later.</summary>
    public static bool IsLatest(string version, IEnumerable<string> tags)
    {
        var parsed = SemanticVersion.Parse(version);
        return !parsed.IsPrerelease
            && !Releases(tags).Any(release => !release.IsPrerelease && release.CompareTo(parsed) > 0);
    }

    /// <summary>
    /// Checks that a checkout can be released, and returns what to release. The commit must be on main or, for a fix to an
    /// older line, on that line's branch, such as release/0.23. With a tag, the tag must be v and the version, on this
    /// commit. Without one, this rehearses the version that the branch declares.
    /// </summary>
    public static Release CheckCheckout(Checkout checkout, string? tag)
    {
        var root = checkout.Root;
        var version = checkout.Version;
        CheckVersion(version);
        if (tag is not null && tag != $"v{version}")
        {
            throw new CheckFailedException($"The tag {tag} does not match {version} in eng/Version.props.");
        }

        var commit = Command.Git(root, "A release requires a Git checkout.", "rev-parse", "--verify", "HEAD");
        var branch = $"release/{SemanticVersion.Parse(version).Line}";
        var isOnMain = IsOnBranch(root, "main");
        if (!isOnMain && !IsOnBranch(root, branch))
        {
            throw new CheckFailedException($"Release a commit on main, or on {branch} for a fix to that line.");
        }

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
        string[] others = [.. tags.Where(other => other != tag)];
        if (isOnMain)
        {
            CheckAdvance(version, others);
        }
        else
        {
            CheckFix(version, others);
        }

        ApiLists.CheckShipped(checkout);
        return new(version, commit, PreviousRelease(version, others), IsLatest(version, others));
    }

    /// <summary>The shared releases, whose tags are v and the version. A family's own tags do not count.</summary>
    private static IEnumerable<SemanticVersion> Releases(IEnumerable<string> tags)
    {
        return tags.Select(tag => (Tag: tag, Version: TagVersion(tag)))
            .Where(release => release.Version is not null && release.Tag == $"v{release.Version}")
            .Select(release => release.Version!);
    }

    /// <summary>Returns whether the commit is on a branch of the remote. A branch that does not exist holds nothing.</summary>
    private static bool IsOnBranch(string root, string branch)
    {
        var name = $"refs/remotes/origin/{branch}";
        return Command.Capture(root, "git", "show-ref", "--verify", "--quiet", name).ExitStatus.ExitCode == 0
            && Command.Capture(root, "git", "merge-base", "--is-ancestor", "HEAD", name).ExitStatus.ExitCode switch
            {
                0 => true,
                1 => false,
                _ => throw new CheckFailedException($"Cannot compare this commit with {branch}."),
            };
    }
}
