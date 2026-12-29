// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Axiotypic.Engineering;

/// <summary>
/// Checks that each DOI in the bibliography exists, and that its public record describes the same work.
/// </summary>
internal static partial class DoiRecords
{
    // Crossref accepts more, but the address would become long.
    private const int BatchSize = 40;

    // Where Crossref can give a year.
    private static readonly string[] s_dates = ["issued", "published", "published-print", "published-online"];

    // How pandoc divides a family name, such as "van den Eshof".
    private static readonly string[] s_family = ["dropping-particle", "non-dropping-particle", "family"];

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tag { get; }

    [GeneratedRegex(@"\\[A-Za-z]+")]
    private static partial Regex TexCommand { get; }

    // Some old journals numbered their articles, and the record keeps the number: "LXXVI. The probability variations".
    [GeneratedRegex(@"^\s*(ART\.\s*)?[IVXLCDM]+\.\W*")]
    private static partial Regex ArticleNumber { get; }

    /// <summary>Checks each work that has a DOI.</summary>
    /// <param name="cslJson">The bibliography, as pandoc converts it to CSL JSON.</param>
    /// <param name="client">Reads the records.</param>
    public static async Task<Finding[]> CheckAsync(string cslJson, PoliteClient client)
    {
        ArgumentNullException.ThrowIfNull(client);

        using var works = JsonDocument.Parse(cslJson);
        var batches = await Task.WhenAll(works.RootElement.EnumerateArray()
            .Where(static work => ReadText(work, "DOI").Length > 0)
            .Chunk(BatchSize)
            .Select(batch => CheckAsync(batch, client))).ConfigureAwait(false);
        return [.. batches.SelectMany(static findings => findings)];
    }

    // Asks Crossref for many records at once, because it limits how often anyone can ask.
    private static async Task<Finding[]> CheckAsync(JsonElement[] entries, PoliteClient client)
    {
        // A comma separates the DOIs in the request, so ask for a DOI that contains one on its own.
        var dois = entries.Select(static entry => ReadText(entry, "DOI")).Where(static doi => !HasComma(doi));
        var filter = string.Join(',', dois.Select(static doi => $"doi:{Uri.EscapeDataString(doi)}"));
        var records = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        if (filter.Length > 0)
        {
            var fields = $"DOI,title,subtitle,author,editor,{string.Join(',', s_dates)}";
            var answer = await client.AskAsync(
                new($"https://api.crossref.org/works?rows={BatchSize}&select={fields}&filter={filter}"), read: true)
                .ConfigureAwait(false);
            try
            {
                if (!answer.IsFound)
                {
                    throw new InvalidOperationException(answer.Text);
                }

                using var json = JsonDocument.Parse(answer.Text);
                foreach (var record in json.RootElement.GetProperty("message").GetProperty("items").EnumerateArray())
                {
                    records[ReadText(record, "DOI")] = record.Clone();
                }
            }
            catch (Exception exception) when (IsUnreadable(exception))
            {
                return [.. entries.Select(entry =>
                    new Finding(Outcome.Uncertain, $"{Name(entry)}: Crossref: {exception.Message}"))];
            }
        }

        return await Task.WhenAll(entries.Select(async entry =>
        {
            try
            {
                var doi = ReadText(entry, "DOI");
                return records.TryGetValue(doi, out var record) ? Compare(entry, ReadCrossref(record), "Crossref")
                    : HasComma(doi) ? await CheckAloneAsync(entry, client).ConfigureAwait(false)
                    : await CheckElsewhereAsync(entry, client).ConfigureAwait(false);
            }
            catch (Exception exception) when (IsUnreadable(exception))
            {
                return new(
                    Outcome.Uncertain, $"{Name(entry)}: a record that this check cannot read. {exception.Message}");
            }
        })).ConfigureAwait(false);
    }

    private static bool HasComma(string doi) => doi.Contains(',', StringComparison.Ordinal);

    // Asks Crossref for one record.
    private static async Task<Finding> CheckAloneAsync(JsonElement entry, PoliteClient client)
    {
        var answer = await client.AskAsync(
            new($"https://api.crossref.org/works/{Uri.EscapeDataString(ReadText(entry, "DOI"))}"), read: true)
            .ConfigureAwait(false);
        if (answer.IsMissing)
        {
            return await CheckElsewhereAsync(entry, client).ConfigureAwait(false);
        }

        if (!answer.IsFound)
        {
            return new(Outcome.Uncertain, $"{Name(entry)}: Crossref: {answer.Text}");
        }

        using var json = JsonDocument.Parse(answer.Text);
        return Compare(entry, ReadCrossref(json.RootElement.GetProperty("message")), "Crossref");
    }

    // Checks a work that Crossref does not have.
    private static async Task<Finding> CheckElsewhereAsync(JsonElement entry, PoliteClient client)
    {
        var doi = Uri.EscapeDataString(ReadText(entry, "DOI"));
        var answer = await client.AskAsync(new($"https://api.datacite.org/dois/{doi}"), read: true)
            .ConfigureAwait(false);
        if (answer.IsFound)
        {
            using var json = JsonDocument.Parse(answer.Text);
            var record = json.RootElement.GetProperty("data").GetProperty("attributes");
            return Compare(entry, ReadDataCite(record), "DataCite");
        }

        if (!answer.IsMissing)
        {
            return new(Outcome.Uncertain, $"{Name(entry)}: DataCite: {answer.Text}");
        }

        // Another agency can have it, so ask who registered it. Only this answer shows that a DOI does not exist.
        answer = await client.AskAsync(new($"https://doi.org/doiRA/{doi}"), read: true).ConfigureAwait(false);
        if (!answer.IsFound)
        {
            return new(Outcome.Uncertain, $"{Name(entry)}: doi.org: {answer.Text}");
        }

        using var registrations = JsonDocument.Parse(answer.Text);
        var registration = registrations.RootElement[0];
        return ReadText(registration, "RA") is { Length: > 0 } agency
            ? new(
                Outcome.Uncertain, $"{Name(entry)}: registered with {agency}, and this check found no record to compare")
            : new(Outcome.Failed, $"{Name(entry)}: {ReadText(registration, "status")}");
    }

    private static bool IsUnreadable(Exception exception)
    {
        return exception
            is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException;
    }

    private static string Name(JsonElement entry)
    {
        return $"{ReadText(entry, "id")} (https://doi.org/{ReadText(entry, "DOI")})";
    }

    private static Finding Compare(JsonElement work, Work record, string agency)
    {
        var (name, entry) = (Name(work), ReadCsl(work));
        List<string> wrong = [];
        List<string> unknown = [];
        Judge("title", entry.Titles[0], record.Titles, HasTitle(entry.Titles[0], record.Titles));
        Judge("year", entry.Years.FirstOrDefault("none"), record.Years, record.Years.Intersect(entry.Years).Any());
        Judge("authors", Join(entry.Authors), record.Authors, HasAuthors(entry.Authors, record.Authors));

        // A record can lack a detail and still show that another one is wrong.
        return wrong.Count > 0 ? new(Outcome.Failed, $"{name}: {string.Join("; ", wrong)}")
            : unknown.Count > 0 ? new(Outcome.Uncertain, $"{name}: {agency} has no {string.Join(" and no ", unknown)}")
            : new(Outcome.Passed, name);

        void Judge<T>(string detail, string ours, IReadOnlyCollection<T> theirs, bool agrees)
        {
            if (theirs.Count == 0)
            {
                unknown.Add(detail);
            }
            else if (!agrees)
            {
                wrong.Add($"{detail}: \"{ours}\", but {agency} has \"{Join(theirs)}\"");
            }
        }

        static string Join<T>(IEnumerable<T> values) => string.Join(" / ", values);
    }

    private static bool HasTitle(string title, IEnumerable<string> titles)
    {
        var expected = Simplify(title);
        return titles.Any(other => Simplify(other) == expected
            || Simplify(ArticleNumber.Replace(Tag.Replace(other, ""), "")) == expected);
    }

    // A record can list the committees and boards of an organization as authors too, so look only for the ones we name.
    // It can also name the same person twice.
    private static bool HasAuthors(IReadOnlyList<Author> ours, IReadOnlyList<Author> theirs)
    {
        var people = ours.Where(static author => !author.IsOrganization).ToList();
        var others = theirs.Where(static author => !author.IsOrganization).Distinct().ToList();
        return people.Count == others.Count
            && people.Zip(others).All(static pair => IsSamePerson(pair.First, pair.Second))
            && ours.Where(static author => author.IsOrganization)
                .All(author => theirs.Any(other => Simplify(other.ToString()) == Simplify(author.ToString())));
    }

    // Records disagree about where a family name starts, as in "van den Eshof, Jasper" and "Eshof, Jasper van den". So
    // look for the words of each family name anywhere in the other name, and compare the first initials.
    private static bool IsSamePerson(Author ours, Author theirs)
    {
        var (all, others) = (Words(ours.ToString()), Words(theirs.ToString()));
        return Words(ours.Family).IsSubsetOf(others)
            && Words(theirs.Family).IsSubsetOf(all)
            && (ours.Given.Length == 0 || theirs.Given.Length == 0
                || Simplify(ours.Given).FirstOrDefault() == Simplify(theirs.Given).FirstOrDefault());

        static HashSet<string> Words(string name)
        {
            return [.. name.Split([' ', '-', '\u2010', '\u2011', '\u00A0'], StringSplitOptions.RemoveEmptyEntries)
                .Select(Simplify).Where(static word => word.Length > 0)];
        }
    }

    /// <summary>
    /// Keeps the letters and digits of a text, without case, accents, markup and mathematics, which records write in
    /// many ways.
    /// </summary>
    internal static string Simplify(string text)
    {
        text = WebUtility.HtmlDecode(Tag.Replace(text, ""));

        // One record writes R-hat with a circumflex after the letter.
        text = TexCommand.Replace(text, "").Replace("\u02C6", "hat", StringComparison.Ordinal);
        var simple = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormKD))
        {
            // Our entry can have \alpha where the record has the Greek letter.
            if (char.IsLetterOrDigit(c) && c is not (>= '\u0370' and <= '\u03FF'))
            {
                simple.Append(char.ToLowerInvariant(c));
            }
        }

        return simple.ToString();
    }

    private static Work ReadCsl(JsonElement entry)
    {
        var people = ReadList(entry, "author");
        return new(
            [ReadText(entry, "title")],
            ReadYears(entry, "issued"),
            [.. (people.Count > 0 ? people : ReadList(entry, "editor")).Select(static person =>
                ReadText(person, "literal") is { Length: > 0 } organization
                    ? new Author(organization, "", IsOrganization: true)
                    : new Author(
                        string.Join(' ', s_family.Select(part => ReadText(person, part))).Trim(),
                        ReadText(person, "given"),
                        Suffix: ReadText(person, "suffix")))]);
    }

    private static Work ReadCrossref(JsonElement record)
    {
        var people = ReadList(record, "author");

        // An article can appear online in one year and in print in the next, and an entry can give either.
        return new(
            JoinSubtitles(
                ReadList(record, "title").Select(static title => title.GetString()!),
                ReadList(record, "subtitle").Select(static title => title.GetString()!)),
            [.. s_dates
                .SelectMany(date => ReadYears(record, date)).Distinct()],
            [.. (people.Count > 0 ? people : ReadList(record, "editor")).Select(static person =>
                ReadText(person, "name") is { Length: > 0 } organization
                    ? new Author(organization, "", IsOrganization: true)
                    : new Author(
                        ReadText(person, "family"), ReadText(person, "given"), Suffix: ReadText(person, "suffix")))]);
    }

    private static Work ReadDataCite(JsonElement record)
    {
        var titles = ReadList(record, "titles");
        List<string> years = [];
        if (record.TryGetProperty("publicationYear", out var year) && year.ValueKind == JsonValueKind.Number)
        {
            years.Add(year.ToString());
        }

        // A preprint keeps its DOI and its year when its authors submit a new version. An entry can cite any version.
        years.AddRange(ReadList(record, "dates")
            .Where(static date => ReadText(date, "dateType") == "Submitted")
            .Select(static date => ReadText(date, "date").Split('-')[0]));
        return new(
            JoinSubtitles(
                titles.Where(static title => !IsSubtitle(title)).Select(static title => ReadText(title, "title")),
                titles.Where(IsSubtitle).Select(static title => ReadText(title, "title"))),
            [.. years.Distinct()],
            [.. ReadList(record, "creators").Select(static person =>
            {
                // A record without separate parts has a name such as "Family, Given".
                var name = ReadText(person, "name").Split(',', 2);
                return ReadText(person, "nameType") == "Organizational"
                    ? new Author(ReadText(person, "name"), "", IsOrganization: true)
                    : ReadText(person, "familyName") is { Length: > 0 } family
                        ? new Author(family, ReadText(person, "givenName"))
                        : new Author(name[0], name.Length > 1 ? name[1].Trim() : "");
            })]);

        static bool IsSubtitle(JsonElement title) => ReadText(title, "titleType") == "Subtitle";
    }

    private static List<string> JoinSubtitles(IEnumerable<string> titles, IEnumerable<string> subtitles)
    {
        var all = titles.Where(static title => title.Length > 0).ToList();
        var parts = subtitles.Where(static title => title.Length > 0).ToList();
        return [.. all, .. all.SelectMany(title => parts.Select(part => $"{title}: {part}"))];
    }

    private static string ReadText(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()! : "";
    }

    private static List<JsonElement> ReadList(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? [.. value.EnumerateArray()] : [];
    }

    // Both pandoc and Crossref write a date as {"date-parts": [[2017, 8]]}. Crossref writes an unknown one as [[null]].
    private static List<string> ReadYears(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var date)
            && ReadList(date, "date-parts") is [var first, ..]
            && first[0].ValueKind is JsonValueKind.Number or JsonValueKind.String
                ? [first[0].ToString()] : [];
    }

    private sealed record Work(
        IReadOnlyList<string> Titles, IReadOnlyList<string> Years, IReadOnlyList<Author> Authors);

    private sealed record Author(string Family, string Given, string Suffix = "", bool IsOrganization = false)
    {
        public override string ToString() => $"{Given} {Family} {Suffix}".Trim();
    }
}
