// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;

namespace Axiotypic.Engineering;

/// <summary>Checks that the bibliography identifies each work, and holds every work that the repository cites.</summary>
internal static partial class Bibliography
{
    [GeneratedRegex(@"\b10\.\d{4,9}/[^\s""<>\]`]+")]
    private static partial Regex Doi { get; }

    /// <summary>Lists what is wrong with the bibliography.</summary>
    /// <param name="cslJson">The bibliography, as pandoc converts it to CSL JSON.</param>
    /// <param name="sources">The text of each file that can cite a work, by path.</param>
    public static IReadOnlyList<string> FindProblems(string cslJson, IEnumerable<KeyValuePair<string, string>> sources)
    {
        var problems = new List<string>();
        var entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var document = JsonDocument.Parse(cslJson);
        foreach (var entry in document.RootElement.EnumerateArray())
        {
            var key = entry.GetProperty("id").GetString()!;
            if (entry.TryGetProperty("DOI", out var doi))
            {
                if (!entries.TryAdd(doi.GetString()!, key))
                {
                    problems.Add($"{key} has the same DOI as {entries[doi.GetString()!]}.");
                }
            }
            else if (!entry.TryGetProperty("URL", out _))
            {
                problems.Add($"{key} has no DOI and no URL.");
            }
        }

        foreach (var (path, text) in sources)
        {
            foreach (var doi in FindDois(text).Where(doi => !entries.ContainsKey(doi)))
            {
                problems.Add($"{path} cites {doi}, which is not in the bibliography.");
            }
        }

        return problems;
    }

    /// <summary>Finds each DOI in a text once.</summary>
    internal static IEnumerable<string> FindDois(string text)
    {
        return Doi.Matches(text).Select(static match => Trim(match.Value)).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    // A DOI can contain parentheses, so remove a closing one only if nothing in the DOI opens it.
    private static string Trim(string doi)
    {
        while (doi[^1] is '.' or ',' or ';' or ':' or '*' or '\''
            || (doi[^1] == ')' && doi.Count(static c => c == ')') > doi.Count(static c => c == '(')))
        {
            doi = doi[..^1];
        }

        return doi;
    }
}
