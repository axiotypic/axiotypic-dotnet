// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.RegularExpressions;

namespace Axiotypic.Engineering.Tests;

public partial class PackageReadmeTests
{
    /// <summary>
    /// The target of a link, an image, a reference definition or an HTML attribute, unless it starts with a scheme such
    /// as https or is a heading in the same file.
    /// </summary>
    [GeneratedRegex(
        """(?:\]\(\s*<?|^ {0,3}\[[^\]]*\]:\s*<?|\b(?:href|src)\s*=\s*["'])(?!#|[a-z][a-z0-9+.-]*:)(?<target>[^\s)>"']+)""",
        RegexOptions.IgnoreCase)]
    private static partial Regex RelativeLink { get; }

    [GeneratedRegex("(`+).*?\\1")]
    private static partial Regex InlineCode { get; }

    /// <summary>A package holds its own README and none of the other files that a relative link could name.</summary>
    [Fact]
    public void LinksToOtherFilesWithFullUrls()
    {
        // Asking MSBuild would start a process for each project, so read the text. A project that sets IsPackable in any
        // other way is checked too.
        var readmes = TemporaryDirectory.Source.Match("*", "src", "*", "*.*proj")
            .Where(project => !File.ReadAllText(project).Contains("<IsPackable>false</IsPackable>", StringComparison.Ordinal))
            .Select(project => Path.Combine(Path.GetDirectoryName(project)!, "README.md"))
            .ToList();

        Assert.NotEmpty(readmes);
        var links = readmes.SelectMany(readme => FindRelativeLinks(File.ReadLines(readme))
            .Select(link => $"{Path.GetRelativePath(TemporaryDirectory.Source.Root, readme)}:{link.Line} {link.Target}")).ToList();
        Assert.True(
            links.Count == 0,
            $"Link to {TemporaryDirectory.Source.RepositoryUrl}/blob/main/<path> instead, because a package does not hold " +
            $"these files:\n{string.Join('\n', links)}");
    }

    [Fact]
    public void FindsEachKindOfRelativeLinkOutsideCode()
    {
        string[] lines =
        [
            "[a](A.cs), [`b`](../b/README.md#heading) and ![c](<c.png>)",
            "[full](https://example.com/a.md), [here](#heading) and [mail](mailto:a@example.com)",
            "[d]: d.md",
            "[full]: https://example.com",
            "<img src=\"e.png\"> and `code[0](x)`",
            "```csharp",
            "code[0](x);",
            "```",
            "[f](/f.md)",
        ];

        Assert.Equal(
            [(1, "A.cs"), (1, "../b/README.md#heading"), (1, "c.png"), (3, "d.md"), (5, "e.png"), (9, "/f.md")],
            FindRelativeLinks(lines));
    }

    private static IEnumerable<(int Line, string Target)> FindRelativeLinks(IEnumerable<string> lines)
    {
        var isCode = false;
        foreach (var (index, line) in lines.Index())
        {
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                isCode = !isCode;
            }
            else if (!isCode)
            {
                foreach (Match link in RelativeLink.Matches(InlineCode.Replace(line, "")))
                {
                    yield return (index + 1, link.Groups["target"].Value);
                }
            }
        }
    }
}
