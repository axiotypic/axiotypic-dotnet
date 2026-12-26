// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;

namespace Axiotypic.Engineering;

/// <summary>A checkout of this repository, or a test's copy of one.</summary>
internal sealed class Checkout(string root)
{
    private const string VersionFile = "eng/Version.props";

    public string Root { get; } = Path.GetFullPath(root);

    /// <summary>The version that every package shares.</summary>
    public string Version => Property(VersionFile, "AxiotypicVersion");

    public string RepositoryUrl => Property("Directory.Build.props", "RepositoryUrl");

    /// <summary>Finds the checkout that holds a directory.</summary>
    public static Checkout Find(string directory)
    {
        for (var parent = new DirectoryInfo(directory); parent is not null; parent = parent.Parent)
        {
            if (File.Exists(Path.Combine(parent.FullName, VersionFile)))
            {
                return new(parent.FullName);
            }
        }

        throw new CheckFailedException($"{directory} is not in a checkout with {VersionFile}.");
    }

    public string PathTo(params ReadOnlySpan<string> parts)
    {
        return Path.Combine([Root, .. parts]);
    }

    /// <summary>
    /// Finds the files or directories whose path below the root matches a pattern for each part, in the ordinal order of
    /// each part.
    /// </summary>
    public IReadOnlyList<string> Match(params IEnumerable<string> patterns)
    {
        IEnumerable<string> found = [Root];
        foreach (var pattern in patterns)
        {
            found = found.Where(Directory.Exists).SelectMany(
                path => Directory.EnumerateFileSystemEntries(path, pattern).Order(StringComparer.Ordinal));
        }

        return [.. found];
    }

    /// <summary>Lists the files that differ between a commit and HEAD, relative to the root, with forward slashes.</summary>
    /// <param name="since">The commit.</param>
    /// <param name="pathspecs">The Git pathspecs of the files to list. With none, it lists them all.</param>
    public IReadOnlyList<string> ListChanges(string since, params IEnumerable<string> pathspecs)
    {
        // Without --no-renames, a file that moves would show only its new path.
        var paths = Command.Git(
            Root,
            $"Cannot compare HEAD with {since}.",
            ["-c", "core.quotePath=false", "diff", "--name-only", "--no-renames", since, "HEAD", "--", .. pathspecs]);
        return paths.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private string Property(string file, string name)
    {
        var value = XDocument.Load(PathTo(file)).Root!.Elements("PropertyGroup").Elements(name).FirstOrDefault()?.Value;
        return string.IsNullOrWhiteSpace(value) ? throw new CheckFailedException($"{file} must set {name}.") : value;
    }
}
