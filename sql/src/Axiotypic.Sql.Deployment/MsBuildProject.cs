// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Reads the items of a <c>.sqlproj</c> file without evaluating it. It expands wildcards, and leaves properties,
/// conditions and imported files alone.
/// </summary>
internal static class MsBuildProject
{
    private static readonly char[] s_wildcards = ['*', '?'];

    /// <summary>
    /// The files of <paramref name="itemType"/> after applying <c>Include</c>, <c>Exclude</c> and <c>Remove</c>
    /// in project order. Paths have forward slashes and no leading <c>./</c>. Returns <see langword="null"/> for
    /// malformed XML.
    /// </summary>
    public static IReadOnlyList<string>? ReadItems(string projectFile, string itemType)
    {
        XDocument document;
        try
        {
            using var stream = File.OpenRead(projectFile);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            document = XDocument.Load(reader);
        }
        catch (XmlException)
        {
            return null;
        }

        var directory = Path.GetDirectoryName(Path.GetFullPath(projectFile))!;
        var items = new List<string>();
        foreach (var item in document.Descendants().Where(element => element.Name.LocalName == itemType))
        {
            // Exclude applies to this Include alone. Remove applies to all earlier items of this type.
            foreach (var remove in Paths(item, "Remove").Select(Pattern))
            {
                _ = items.RemoveAll(path => remove.IsMatch(path));
            }

            var excludes = Paths(item, "Exclude").Select(Pattern).ToList();
            items.AddRange(Paths(item, "Include")
                .SelectMany(include => Expand(directory, include))
                .Where(include => !excludes.Any(exclude => exclude.IsMatch(include))));
        }

        return items;
    }

    private static IEnumerable<string> Paths(XElement item, string attribute) =>
        ((string?)item.Attribute(attribute) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(NormalizeRelativePath);

    private static IEnumerable<string> Expand(string projectDirectory, string include)
    {
        var wildcard = include.IndexOfAny(s_wildcards);
        if (wildcard < 0)
        {
            return [include];
        }

        // Only the directory before the first wildcard can hold a match.
        var start = Path.Combine(projectDirectory, include[..(include[..wildcard].LastIndexOf('/', StringComparison.Ordinal) + 1)]);
        var pattern = Pattern(include);
        return !Directory.Exists(start)
            ? []
            : Directory.EnumerateFiles(start, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 })
                .Select(file => Path.GetRelativePath(projectDirectory, file).Replace('\\', '/'))
                .Where(file => pattern.IsMatch(file))
                .Order(StringComparer.Ordinal);
    }

    // As MSBuild reads them: ** is any number of directories, and * and ? stay within one name.
    private static Regex Pattern(string path) => new(
        "^" + Regex.Escape(path)
            .Replace(@"\*\*/", "(?:.*/)?", StringComparison.Ordinal)
            .Replace(@"\*\*", ".*", StringComparison.Ordinal)
            .Replace(@"\*", "[^/]*", StringComparison.Ordinal)
            .Replace(@"\?", "[^/]", StringComparison.Ordinal) + "$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string NormalizeRelativePath(string path)
    {
        var normalized = path.Replace('\\', '/').AsSpan();
        while (normalized.StartsWith("./", StringComparison.Ordinal))
        {
            // Keep .//steps relative when removing the current directory.
            normalized = normalized[2..].TrimStart('/');
        }

        return normalized.ToString();
    }
}
