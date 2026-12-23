// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

/// <summary>A Git repository for one test. Its settings do not depend on the user's.</summary>
internal sealed class GitRepository
{
    public GitRepository(string path)
    {
        Path = path;
        Git("init", "--quiet", "--initial-branch=main");
    }

    public string Path { get; }

    public string Git(params IEnumerable<string> arguments)
    {
        string[] settings =
        [
            "-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgSign=false",
            "-c", "tag.gpgSign=false", "-c", "core.autocrlf=false",
        ];
        return Command.Git(Path, "Git failed in a test.", [.. settings, .. arguments]);
    }

    /// <summary>Commits every file, with a version for the packages.</summary>
    public string Commit(string version)
    {
        var eng = Directory.CreateDirectory(System.IO.Path.Combine(Path, "eng")).FullName;
        File.WriteAllText(
            System.IO.Path.Combine(eng, "Version.props"),
            $"<Project><PropertyGroup><AxiotypicVersion>{version}</AxiotypicVersion></PropertyGroup></Project>");
        Git("add", "--all");
        Git("commit", "--quiet", "--allow-empty", "--message", $"Release {version}");
        return Git("rev-parse", "HEAD");
    }
}
