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
    /// The <c>Include</c> values of each item of <paramref name="itemTypes"/>, with forward slashes and no leading
    /// <c>./</c>, or <see langword="null"/> when the file is not well-formed XML. A wildcard gives the files beneath the
    /// project's directory that it matches, less those that the item's <c>Exclude</c> does.
    /// </summary>
    public static IReadOnlyList<string>? ReadItems(string projectFile, params string[] itemTypes)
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
        return [.. document.Descendants()
            .Where(element => itemTypes.Contains(element.Name.LocalName, StringComparer.Ordinal))
            .SelectMany(element =>
            {
                var excludes = Paths(element, "Exclude").Select(Pattern).ToList();
                return Paths(element, "Include")
                    .SelectMany(include => Expand(directory, include))
                    .Where(include => !excludes.Any(exclude => exclude.IsMatch(include)));
            })];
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
