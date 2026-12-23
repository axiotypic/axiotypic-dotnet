// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Axiotypic.Engineering;

/// <summary>A page that lists APIs in its front matter.</summary>
/// <param name="Path">The path of the source, relative to the root of the site.</param>
/// <param name="Title">The title of the page.</param>
/// <param name="Apis">The docfx names of the APIs.</param>
internal sealed record MethodPage(string Path, string Title, IReadOnlyList<string> Apis);

/// <summary>Links method pages to the API reference and back, and checks the finished pages.</summary>
internal static partial class MethodPages
{
    [GeneratedRegex(@"^- uid: (?<uid>.+)$|^  (?<key>nameWithType|href): (?<value>.+)$", RegexOptions.Multiline)]
    private static partial Regex MapLine { get; }

    // Matches the names of the levels, with or without color codes before them.
    [GeneratedRegex(@"(\b|\x1b\[[\d;]*m)(WARN(ING)?|ERROR)\b")]
    private static partial Regex Problem { get; }

    [GeneratedRegex(@"\s(?:href|src)=""(?<target>[^""]*)""")]
    private static partial Regex Link { get; }

    [GeneratedRegex(@"^([a-zA-Z][a-zA-Z0-9+.-]*:|//|#|$)")]
    private static partial Regex NotLocal { get; }

    /// <summary>Reads the pages that list APIs from the output of <c>quarto inspect</c>.</summary>
    public static IReadOnlyList<MethodPage> Read(string inspection)
    {
        using var document = JsonDocument.Parse(inspection);
        var pages = new List<MethodPage>();
        foreach (var file in document.RootElement.GetProperty("fileInformation").EnumerateObject())
        {
            var metadata = file.Value.GetProperty("metadata");
            if (metadata.TryGetProperty("apis", out var apis))
            {
                pages.Add(new(
                    file.Name.Replace('\\', '/'),
                    metadata.GetProperty("title").GetString()!,
                    [.. apis.EnumerateArray().Select(static api => api.GetString()!)]));
            }
        }

        return pages;
    }

    /// <summary>Writes a docfx overwrite file that links each API to the pages that describe it.</summary>
    /// <remarks>The links are relative to a page in <c>api/reference</c>.</remarks>
    public static string WriteOverwrites(IEnumerable<MethodPage> pages)
    {
        var text = new StringBuilder();
        foreach (var api in pages
            .SelectMany(static page => page.Apis.Select(api => (Api: api, Page: page)))
            .GroupBy(static link => link.Api, static link => link.Page, StringComparer.Ordinal))
        {
            var links = api.Select(static page => $"[{page.Title}](../../{Path.ChangeExtension(page.Path, "html")})");
            text.Append(null, $"---\nuid: '{api.Key}'\nconceptual: *content\n---\n\n**Method:** {string.Join(", ", links)}\n\n");
        }

        return text.ToString();
    }

    /// <summary>Lists the APIs on pages that the API reference does not have.</summary>
    public static IReadOnlyList<string> FindUnknownApis(IEnumerable<MethodPage> pages, JsonObject links)
    {
        return [.. pages.SelectMany(page => page.Apis
            .Where(api => !links.ContainsKey(api))
            .Select(api => $"{page.Path} names {api}, which is not in the API reference."))];
    }

    /// <summary>Reads the name and address of each API from the <c>xrefmap.yml</c> file that docfx writes.</summary>
    /// <returns>An object with the properties <c>name</c> and <c>href</c> for each API.</returns>
    public static JsonObject ReadLinks(string map)
    {
        var links = new JsonObject();
        var current = new JsonObject();
        foreach (Match line in MapLine.Matches(map.ReplaceLineEndings("\n")))
        {
            if (line.Groups["uid"].Success)
            {
                current = [];
                links[Unquote(line.Groups["uid"].Value)] = current;
            }
            else
            {
                var isName = line.Groups["key"].Value == "nameWithType";
                current[isName ? "name" : "href"] = (isName ? "" : "api/") + Unquote(line.Groups["value"].Value);
            }
        }

        return links;
    }

    /// <summary>Lists the warnings and errors in the output of Quarto.</summary>
    public static IReadOnlyList<string> FindProblems(string output)
    {
        return [.. output.Split('\n', StringSplitOptions.TrimEntries).Where(static line => Problem.IsMatch(line))];
    }

    /// <summary>Lists the links and images on the finished pages whose file does not exist.</summary>
    public static IReadOnlyList<string> FindBrokenLinks(string site)
    {
        var broken = new List<string>();
        foreach (var page in Directory.EnumerateFiles(site, "*.html", SearchOption.AllDirectories))
        {
            foreach (var target in Link.Matches(File.ReadAllText(page))
                .Select(static match => WebUtility.HtmlDecode(match.Groups["target"].Value))
                .Where(static target => !NotLocal.IsMatch(target))
                .Distinct(StringComparer.Ordinal))
            {
                var path = Uri.UnescapeDataString(target.Split('#', '?')[0]);
                var file = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(page)!, path));
                if (path is ['/', ..] || !(File.Exists(file) || File.Exists(Path.Combine(file, "index.html"))))
                {
                    broken.Add($"{Path.GetRelativePath(site, page).Replace('\\', '/')} links to {target}, which does not exist.");
                }
            }
        }

        return broken;
    }

    private static string Unquote(string value)
    {
        return value switch
        {
            ['\'', .. var inner, '\''] => inner.Replace("''", "'", StringComparison.Ordinal),
            ['"', .. var inner, '"'] => inner,
            _ => value,
        };
    }
}
