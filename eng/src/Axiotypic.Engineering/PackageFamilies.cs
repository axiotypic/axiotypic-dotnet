// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Axiotypic.Engineering;

/// <summary>Which families have package checks, and which of them a change can affect.</summary>
internal static partial class PackageFamilies
{
    /// <summary>Every package builds with these files, and every check runs from eng/ and these workflows.</summary>
    [GeneratedRegex(@"^(eng/|Directory\.[^/]+$|NuGet\.config$|global\.json$|\.editorconfig$|\.github/workflows/(full|packages|publish)\.yml$)")]
    private static partial Regex SharedFile { get; }

    /// <summary>These files affect the family's own checks, but are not sources for other families' packages.</summary>
    [GeneratedRegex("^[^/]+/(arviz-export|benchmarks|eng|samples|test)/")]
    private static partial Regex PrivateFile { get; }

    /// <summary>Lists the families with a contract. A family joins by adding one.</summary>
    /// <exception cref="CheckFailedException">
    /// A family has a contract in the earlier PowerShell format. Without this error, nothing would check its packages.
    /// </exception>
    public static IReadOnlyList<string> List(Checkout checkout)
    {
        const string earlier = "PackageContract.psd1";
        if (checkout.Match("*", "eng", earlier) is [var file, ..])
        {
            throw new CheckFailedException(
                $"Convert {FirstPart(checkout, file)}/eng/{earlier} to {PackageContract.FileName}, and delete it.");
        }

        return [.. checkout.Match("*", "eng", PackageContract.FileName).Select(path => FirstPart(checkout, path))];
    }

    /// <summary>
    /// Finds the other families whose source a family's packages and consumers build from, directly or through another one.
    /// </summary>
    public static IReadOnlyCollection<string> FindDependencies(Checkout checkout, string family)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Queue<string>(checkout.Match(family, "src", "*", "*.*proj"));
        foreach (var (other, packages) in PackageContract.ReadSettings(checkout, family).Families)
        {
            foreach (var package in packages)
            {
                pending.Enqueue(PackageBuild.FindProject(checkout.PathTo(other, "src", package), package));
            }
        }

        // Follow the referenced project. Its family can also contain adapters with unrelated dependencies.
        while (pending.TryDequeue(out var project))
        {
            if (!visited.Add(project))
            {
                continue;
            }

            var source = FirstPart(checkout, project);
            if (source != family)
            {
                found.Add(source);
            }

            foreach (var reference in XDocument.Load(project).Descendants()
                .Where(element => element.Name.LocalName == "ProjectReference")
                .Select(element => element.Attribute("Include")?.Value).OfType<string>())
            {
                pending.Enqueue(Path.GetFullPath(reference.Replace('\\', '/'), Path.GetDirectoryName(project)!));
            }
        }

        return found;
    }

    /// <summary>Finds the families with package checks that a change to some paths can affect.</summary>
    /// <param name="checkout">The checkout that holds the families.</param>
    /// <param name="paths">The changed paths, relative to the root, with forward slashes.</param>
    public static IReadOnlyList<string> SelectChanged(Checkout checkout, IReadOnlyCollection<string> paths)
    {
        var families = List(checkout);
        if (AffectsChecks(paths))
        {
            return families;
        }

        var changed = paths.Select(path => path.Split('/')[0]).ToHashSet(StringComparer.Ordinal);
        var sources = paths.Where(path => !PrivateFile.IsMatch(path))
            .Select(path => path.Split('/')[0])
            .ToHashSet(StringComparer.Ordinal);
        return [.. families.Where(family => changed.Contains(family)
            || FindDependencies(checkout, family).Any(sources.Contains)
            || checkout.Match(family, "test", "PackageConsumers", "*", "*.*proj")
                .Any(project => TestSelection.ConsumerReads(checkout, project, paths)))];
    }

    /// <summary>Whether a change to some paths can affect the checks themselves, and not only the packages.</summary>
    /// <param name="paths">The changed paths, relative to the root, with forward slashes.</param>
    public static bool AffectsChecks(IEnumerable<string> paths)
    {
        return paths.Any(SharedFile.IsMatch);
    }

    private static string FirstPart(Checkout checkout, string path)
    {
        return Path.GetRelativePath(checkout.Root, path).Replace('\\', '/').Split('/')[0];
    }
}
