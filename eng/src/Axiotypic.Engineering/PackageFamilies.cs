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

    /// <summary>Another family's tests, benchmarks and package contract cannot change its packages.</summary>
    [GeneratedRegex("^[^/]+/(benchmarks|eng|test)/")]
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
        var pending = new Queue<string>([family, .. PackageContract.ReadSettings(checkout, family).Families.Keys]);
        while (pending.TryDequeue(out var next))
        {
            if (next != family && !found.Add(next))
            {
                continue;
            }

            foreach (var project in checkout.Match(next, "src", "*", "*.*proj"))
            {
                foreach (var reference in XDocument.Load(project).Descendants()
                    .Where(element => element.Name.LocalName == "ProjectReference")
                    .Select(element => element.Attribute("Include")?.Value).OfType<string>())
                {
                    var path = Path.GetFullPath(reference.Replace('\\', '/'), Path.GetDirectoryName(project)!);
                    var other = FirstPart(checkout, path);
                    if (other != family)
                    {
                        pending.Enqueue(other);
                    }
                }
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
        if (paths.Any(SharedFile.IsMatch))
        {
            return families;
        }

        var changed = paths.Select(path => path.Split('/')[0]).ToHashSet(StringComparer.Ordinal);
        var sources = paths.Where(path => !PrivateFile.IsMatch(path))
            .Select(path => path.Split('/')[0])
            .ToHashSet(StringComparer.Ordinal);
        return [.. families.Where(
            family => changed.Contains(family) || FindDependencies(checkout, family).Any(sources.Contains))];
    }

    /// <summary>Finds which of some families have consumers to publish trimmed and with Native AOT.</summary>
    public static IReadOnlyList<string> SelectTrimmed(Checkout checkout, IEnumerable<string> families)
    {
        return [.. families.Where(
            family => PackageContract.ReadSettings(checkout, family).TrimmedConsumers.Count > 0)];
    }

    private static string FirstPart(Checkout checkout, string path)
    {
        return Path.GetRelativePath(checkout.Root, path).Replace('\\', '/').Split('/')[0];
    }
}
