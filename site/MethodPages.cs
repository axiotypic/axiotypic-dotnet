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

    [GeneratedRegex(@"\{#(?<label>(eq|sec|fig|tbl|lst|thm|lem|cor|prp|cnj|def|exm|exr|sol|rem|nte|tip|wrn|imp|cau)-[^\s}]+)")]
    private static partial Regex Label { get; }

    [GeneratedRegex(@"\{\{<(?!.*>\}\}).*")]
    private static partial Regex OpenShortcode { get; }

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
                var path = file.Name.Replace('\\', '/');
                if (!metadata.TryGetProperty("title", out var title) || title.ValueKind != JsonValueKind.String)
                {
                    throw new InvalidDataException($"{path} has no title in its front matter.");
                }

                if (apis.ValueKind != JsonValueKind.Array
                    || apis.GetArrayLength() == 0
                    || apis.EnumerateArray().Any(static api => api.ValueKind != JsonValueKind.String))
                {
                    throw new InvalidDataException($"{path} needs a list of names under apis in its front matter.");
                }

                pages.Add(new(path, title.GetString()!, [.. apis.EnumerateArray().Select(static api => api.GetString()!)]));
            }
        }

        return pages;
    }

    /// <summary>
    /// Lists what is wrong with the sources of the pages and that Quarto does not report. It leaves out a page that is not a
    /// chapter. It resolves a label that two pages share to the later page. It drops the text after an open shortcode.
    /// </summary>
    /// <param name="inspection">The output of <c>quarto inspect</c>.</param>
    /// <param name="sources">The text of each <c>.qmd</c> file, by its path relative to the root of the site.</param>
    public static IReadOnlyList<string> FindSourceProblems(
        string inspection, IReadOnlyCollection<KeyValuePair<string, string>> sources)
    {
        using var document = JsonDocument.Parse(inspection);
        var chapters = document.RootElement.GetProperty("fileInformation").EnumerateObject()
            .Select(static file => file.Name.Replace('\\', '/'))
            .ToHashSet(StringComparer.Ordinal);
        var unlisted = sources
            .Where(source => !Path.GetFileName(source.Key).StartsWith('_', StringComparison.Ordinal) && !chapters.Contains(source.Key))
            .Select(static source => $"{source.Key} is not a chapter in _quarto.yml.");
        var repeated = sources
            .SelectMany(static source => Label.Matches(source.Value)
                .Select(match => (Label: match.Groups["label"].Value, source.Key)))
            .GroupBy(static use => use.Label, static use => use.Key, StringComparer.Ordinal)
            .Where(static label => label.Count() > 1)
            .Select(static label => $"{string.Join(" and ", label.Distinct())} give the label {label.Key} more than once.");
        var open = sources.SelectMany(static source => OpenShortcode.Matches(source.Value)
            .Select(match => $"{source.Key} does not close {match.Value.Trim()}."));
        return [.. unlisted, .. repeated, .. open];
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
            var links = api.Select(static page => $"[{page.Title}]({GetAddress(page)})");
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

    /// <summary>Gives the links for the APIs of each page, by the path of the page, for <c>filters/apis.lua</c>.</summary>
    public static JsonObject SelectLinks(IEnumerable<MethodPage> pages, JsonObject links)
    {
        return new(pages.Select(page => KeyValuePair.Create<string, JsonNode?>(
            page.Path, new JsonArray([.. page.Apis.Select(api => links[api]!.DeepClone())]))));
    }

    /// <summary>
    /// Lists the pages that an API does not link back to. docfx ignores the text for an enum member and for a group of
    /// overloads, without a warning.
    /// </summary>
    /// <param name="pages">The method pages.</param>
    /// <param name="links">The links that <see cref="ReadLinks"/> returns.</param>
    /// <param name="site">The directory of the finished site.</param>
    public static IReadOnlyList<string> FindMissingLinksBack(IEnumerable<MethodPage> pages, JsonObject links, string site)
    {
        // Several APIs can share a page of the reference, so count the links.
        return [.. pages.SelectMany(page => page.Apis
            .Distinct(StringComparer.Ordinal)
            .GroupBy(api => ((string)links[api]!["href"]!).Split('#')[0], StringComparer.Ordinal)
            .Where(group => Link.Matches(File.ReadAllText(Path.Combine(site, group.Key)))
                .Count(match => match.Groups["target"].Value == GetAddress(page)) < group.Count())
            .Select(group => $"{group.Key} does not link back to {page.Path} from each of {string.Join(", ", group)}."))];
    }

    // The address of a page, relative to a page in api/reference.
    private static string GetAddress(MethodPage page) => $"../../{Path.ChangeExtension(page.Path, "html")}";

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
        var root = Path.GetFullPath(site) + Path.DirectorySeparatorChar;
        foreach (var page in Directory.EnumerateFiles(site, "*.html", SearchOption.AllDirectories))
        {
            foreach (var target in Link.Matches(File.ReadAllText(page))
                .Select(static match => WebUtility.HtmlDecode(match.Groups["target"].Value))
                .Where(static target => !NotLocal.IsMatch(target))
                .Distinct(StringComparer.Ordinal))
            {
                var path = Uri.UnescapeDataString(target.Split('#', '?')[0]);
                var file = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(page)!, path));
                if (path is ['/', ..]
                    || !file.StartsWith(root, StringComparison.Ordinal)
                    || !(File.Exists(file) || File.Exists(Path.Combine(file, "index.html"))))
                {
                    broken.Add($"{Path.GetRelativePath(site, page).Replace('\\', '/')} links to {target}, which does not exist.");
                }
            }
        }

        return broken;
    }

    /// <summary>
    /// Marks each finished page so that search engines leave it out. Lists the pages that it could not mark.
    /// </summary>
    public static IReadOnlyList<string> HideFromSearch(string site)
    {
        const string Head = "<head>";
        var unmarked = new List<string>();
        foreach (var page in Directory.EnumerateFiles(site, "*.html", SearchOption.AllDirectories)
            // docfx loads these parts of a page into its sidebar. They have no head.
            .Where(static page => Path.GetFileName(page) != "toc.html"))
        {
            var text = File.ReadAllText(page);
            var start = text.IndexOf(Head, StringComparison.Ordinal);
            if (start < 0)
            {
                unmarked.Add($"{Path.GetRelativePath(site, page).Replace('\\', '/')} has no {Head} for the robots tag.");
                continue;
            }

            File.WriteAllText(page, text.Insert(start + Head.Length, "<meta name=\"robots\" content=\"noindex\">"));
        }

        return unmarked;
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
