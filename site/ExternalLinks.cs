// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;

namespace Axiotypic.Engineering;

/// <summary>Checks that the links from the site's sources to other sites still work.</summary>
internal static partial class ExternalLinks
{
    [GeneratedRegex(@"\bhttps?://[^\s<>""`|\\]+", RegexOptions.IgnoreCase)]
    private static partial Regex Address { get; }

    [GeneratedRegex(@"^https://github\.com/axiotypic/axiotypic-dotnet/(blob|tree)/main/(?<path>[^?]+)")]
    private static partial Regex RepositoryFile { get; }

    /// <summary>Finds each address once, without the part after <c>#</c>, and the files that link to it.</summary>
    /// <param name="sources">The text of each file, by path.</param>
    /// <param name="cslJson">The bibliography, as pandoc converts it to CSL JSON.</param>
    public static IReadOnlyDictionary<string, IReadOnlyCollection<string>> Find(
        IEnumerable<KeyValuePair<string, string>> sources, string cslJson)
    {
        ArgumentNullException.ThrowIfNull(sources);

        var links = new SortedDictionary<string, IReadOnlyCollection<string>>(StringComparer.Ordinal);
        foreach (var (path, text) in sources)
        {
            foreach (Match match in Address.Matches(text))
            {
                Add(Trim(match.Value), path);
            }
        }

        using var works = JsonDocument.Parse(cslJson);
        foreach (var work in works.RootElement.EnumerateArray())
        {
            if (work.TryGetProperty("URL", out var url))
            {
                Add(url.GetString()!, work.GetProperty("id").GetString()!);
            }
        }

        return links;

        void Add(string address, string source)
        {
            address = address.Split('#')[0];

            // The check of the bibliography covers DOIs. A page about building the site can name a local server.
            if (Uri.TryCreate(address, UriKind.Absolute, out var uri)
                && (uri.IsLoopback || uri.Host.Equals("doi.org", StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            if (!links.TryGetValue(address, out var files))
            {
                links.Add(address, files = new SortedSet<string>(StringComparer.Ordinal));
            }

            ((SortedSet<string>)files).Add(source);
        }
    }

    /// <summary>Checks one address.</summary>
    /// <param name="address">The address.</param>
    /// <param name="sources">What links to it.</param>
    /// <param name="client">Reads pages.</param>
    /// <param name="exists">
    /// Whether the checkout has a file or directory. Links to our own files need no server.
    /// </param>
    public static async Task<Finding> CheckAsync(
        string address, IEnumerable<string> sources, PoliteClient client, Predicate<string> exists)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(exists);

        var where = $"{address} (in {string.Join(", ", sources)})";
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
        {
            return new(Outcome.Failed, $"{where}: not a valid address");
        }

        if (RepositoryFile.Match(address) is { Success: true } file)
        {
            return exists(Uri.UnescapeDataString(file.Groups["path"].Value))
                ? new(Outcome.Passed, where)
                : new(Outcome.Failed, $"{where}: no such file in the repository");
        }

        var answer = await client.AskAsync(uri).ConfigureAwait(false);
        return answer.IsFound
            ? new(Outcome.Passed, where)
            : new(answer.IsMissing ? Outcome.Failed : Outcome.Uncertain, $"{where}: {answer.Text}");
    }

    // An address can contain brackets, so it ends at the first closing one that nothing in it opens.
    private static string Trim(string address)
    {
        var open = new Stack<char>();
        for (var i = 0; i < address.Length; i++)
        {
            switch (address[i])
            {
                case '(':
                    open.Push(')');
                    break;
                case '[':
                    open.Push(']');
                    break;
                case '{':
                    open.Push('}');
                    break;
                case ')' or ']' or '}' when !open.TryPop(out var expected) || expected != address[i]:
                    address = address[..i];
                    break;
            }
        }

        return address.TrimEnd('.', ',', ';', ':', '!', '?', '*', '\'');
    }
}
