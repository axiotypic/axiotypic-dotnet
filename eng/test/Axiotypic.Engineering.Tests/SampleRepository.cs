// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

/// <summary>
/// A Git repository with the build files of this checkout, and the sample families in place of the real ones. The release
/// v1.0.0 holds only the widgets, so the other families are new.
/// </summary>
internal sealed class SampleRepository
{
    private static readonly string s_samples = TemporaryDirectory.Source.PathTo("eng", "packages", "samples");

    /// <summary>Creates the repository.</summary>
    /// <param name="path">The directory for it.</param>
    /// <param name="change">A change to the widgets library after the release, given its directory.</param>
    public SampleRepository(string path, Action<string>? change = null)
    {
        Checkout = new(path);
        string[] files =
        [
            "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "NuGet.config", "global.json",
            ".editorconfig", ".gitignore",
        ];
        Directory.CreateDirectory(Path.Combine(path, "eng", "packages"));
        foreach (var file in files
            .Concat(Directory.EnumerateFiles(TemporaryDirectory.Source.PathTo("eng")).Select(RelativeToSource))
            .Concat(Directory.EnumerateFiles(TemporaryDirectory.Source.PathTo("eng", "packages")).Select(RelativeToSource)))
        {
            File.Copy(TemporaryDirectory.Source.PathTo(file), Path.Combine(path, file));
        }

        CopySample("widgets", "widgets");
        var repository = new GitRepository(path);
        repository.Git("remote", "add", "origin", TemporaryDirectory.Source.RepositoryUrl);
        // The release pins an SDK that is not installed, as an old one does once the repository has moved on.
        File.WriteAllText(Checkout.PathTo("global.json"), CommandTests.MissingSdk);
        repository.Commit("1.0.0");
        repository.Git("tag", "v1.0.0");
        File.Copy(TemporaryDirectory.Source.PathTo("global.json"), Checkout.PathTo("global.json"), overwrite: true);

        CopySample("starter", "starter");
        CopySample("widgets", "gadgets");
        File.AppendAllLines(Path.Combine(path, "widgets", "test", "Fixtures", "labels-v1.txt"), ["cog|2|cog x2"]);
        change?.Invoke(Path.Combine(path, "widgets", "src", "Axiotypic.Widgets"));
        repository.Commit("1.1.0");
    }

    public Checkout Checkout { get; }

    /// <summary>Replaces text in a file, which must hold it.</summary>
    public static void Replace(string file, string original, string replacement)
    {
        var text = File.ReadAllText(file);
        Assert.Contains(original, text, StringComparison.Ordinal);
        File.WriteAllText(file, text.Replace(original, replacement, StringComparison.Ordinal));
    }

    /// <summary>Adds code to the end of the widgets consumer Labels.Tests.</summary>
    public static void AddToLabels(Checkout checkout, string code)
    {
        Replace(
            checkout.PathTo("widgets", "test", "PackageConsumers", "Labels.Tests", "Program.cs"),
            "#if CHECK_COUNT_TYPE",
            $"{code}\n\n#if CHECK_COUNT_TYPE");
    }

    private static string RelativeToSource(string path)
    {
        return Path.GetRelativePath(TemporaryDirectory.Source.Root, path);
    }

    private void CopySample(string sample, string family)
    {
        var source = Path.Combine(s_samples, sample);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Checkout.PathTo(family, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }
}
