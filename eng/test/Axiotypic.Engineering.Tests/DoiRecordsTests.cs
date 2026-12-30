// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;

namespace Axiotypic.Engineering.Tests;

public sealed class DoiRecordsTests : IDisposable
{
    private const string Entry = """
        { "id": "eshof2005", "DOI": "10.1000/abc", "title": "The $\\alpha$ method: A review",
          "issued": { "date-parts": [[2005]] },
          "author": [{ "family": "Björck", "given": "A. Colin" },
                     { "family": "Eshof", "given": "Jasper", "non-dropping-particle": "van den" }] }
        """;

    private const string Title = "\"title\": [\"The α Method: A Review\"]";
    private const string Year = "\"issued\": { \"date-parts\": [[2005, 3]] }";
    private const string Authors =
        "\"author\": [{ \"family\": \"Björck\", \"given\": \"A. Colin\" }, { \"family\": \"van den Eshof\", \"given\": \"Jasper\" }]";

    private const string Name = "eshof2005 (https://doi.org/10.1000/abc)";

    private readonly FakeWeb _web = new();

    public void Dispose()
    {
        _web.Dispose();
    }

    [Theory]
    [InlineData(Title, Year, Authors)]
    // A subtitle in its own field, markup, and the number that an old journal gave the article.
    [InlineData("\"title\": [\"The α method\"], \"subtitle\": [\"A review\"]", Year, Authors)]
    [InlineData("\"title\": [\"LXXVI.\\n <i>The &alpha; method:</i> a review\"]", Year, Authors)]
    // Online in 2004 and in print in 2005.
    [InlineData(Title, "\"issued\": { \"date-parts\": [[2004]] }, \"published-print\": { \"date-parts\": [[2005]] }", Authors)]
    // The same person twice.
    [InlineData(Title, Year, "\"author\": [{ \"family\": \"Björck\", \"given\": \"A.\" }, { \"family\": \"Björck\", \"given\": \"A.\" }, { \"family\": \"van den Eshof\", \"given\": \"J.\" }]")]
    // Names divided in other places.
    [InlineData(Title, Year, "\"author\": [{ \"family\": \"Colin Björck\", \"given\": \"A.\" }, { \"family\": \"ESHOF\", \"given\": \"Jasper van den\" }]")]
    public async Task AcceptsTheSameWorkWrittenInAnotherWay(string title, string year, string authors)
    {
        Assert.Equal(new Finding(Outcome.Passed, Name), await CheckAsync(Entry, title, year, authors));
    }

    [Theory]
    [InlineData("\"title\": [\"Another method: A review\"]", Year, Authors, "title: \"The $\\alpha$ method: A review\", but Crossref has \"Another method: A review\"")]
    [InlineData(Title, "\"issued\": { \"date-parts\": [[2015]] }", Authors, "year: \"2005\", but Crossref has \"2015\"")]
    [InlineData(Title, Year, "\"author\": [{ \"family\": \"Björck\", \"given\": \"A.\" }]", "authors: \"A. Colin Björck / Jasper van den Eshof\", but Crossref has \"A. Björck\"")]
    [InlineData(Title, Year, "\"author\": [{ \"family\": \"Miller\", \"given\": \"A.\" }, { \"family\": \"van den Eshof\", \"given\": \"J.\" }]", "authors:")]
    [InlineData(Title, Year, "\"author\": [{ \"family\": \"Björck\", \"given\": \"B.\" }, { \"family\": \"van den Eshof\", \"given\": \"J.\" }]", "authors:")]
    [InlineData(Title, Year, "\"author\": [{ \"family\": \"van den Eshof\", \"given\": \"J.\" }, { \"family\": \"Björck\", \"given\": \"A.\" }]", "authors:")]
    // A detail that the record lacks does not hide one that is wrong.
    [InlineData(Title, "\"issued\": { \"date-parts\": [[2015]] }", "\"author\": []", "year:")]
    public async Task FailsWhenADetailDiffers(string title, string year, string authors, string expected)
    {
        var finding = await CheckAsync(Entry, title, year, authors);

        Assert.Equal(Outcome.Failed, finding.Outcome);
        Assert.StartsWith($"{Name}: {expected}", finding.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"issued\": { \"date-parts\": [[null]] }", Authors, "Crossref has no year")]
    [InlineData(Year, "\"publisher\": \"A\"", "Crossref has no authors")]
    public async Task IsUncertainWhenTheRecordLacksADetail(string year, string authors, string expected)
    {
        Assert.Equal(new Finding(Outcome.Uncertain, $"{Name}: {expected}"), await CheckAsync(Entry, Title, year, authors));
    }

    [Theory]
    [InlineData("National Academies", Outcome.Passed)]
    [InlineData("Another Academy", Outcome.Failed)]
    public async Task LooksForAnOrganizationAmongTheOnesInTheRecord(string organization, object outcome)
    {
        var entry = $$"""
            { "id": "a", "DOI": "10.1000/abc", "title": "The α method: A review", "issued": { "date-parts": [["2005"]] },
              "author": [{ "literal": "{{organization}}" }] }
            """;

        var finding = await CheckAsync(
            entry, Title, Year, "\"author\": [{ \"name\": \"A Committee\" }, { \"name\": \"National Academies\" }]");

        Assert.Equal(outcome, finding.Outcome);
    }

    [Theory]
    [InlineData("""{ "name": "Eshof, Jasper van den", "familyName": "Eshof", "givenName": "Jasper van den" }""", Outcome.Passed)]
    [InlineData("""{ "name": "van den Eshof, Jasper" }""", Outcome.Passed)]
    [InlineData("""{ "name": "Another, Jasper" }""", Outcome.Failed)]
    public async Task ComparesAWorkThatDataCiteRegistered(string author, object outcome)
    {
        Respond(dataCite: $$"""
            { "data": { "attributes": { "titles": [{ "title": "The α method" }, { "title": "A review", "titleType": "Subtitle" }],
              "publicationYear": 2005, "creators": [{ "name": "Björck, A. Colin" }, {{author}}] } } }
            """);

        var finding = await CheckAsync(Entry);

        Assert.Equal(outcome, finding.Outcome);
        Assert.Equal("https://api.datacite.org/dois/10.1000%2Fabc", _web.Requests[^1]);
    }

    [Theory]
    [InlineData(2004, Outcome.Passed)]
    [InlineData(2003, Outcome.Failed)]
    public async Task AcceptsTheYearOfAnyVersionOfAPreprint(int year, object outcome)
    {
        Respond(dataCite: """
            { "data": { "attributes": { "titles": [{ "title": "A" }], "creators": [{ "name": "B, C." }], "publicationYear": 2002,
              "dates": [{ "date": "2004-09-14T01:03:56Z", "dateType": "Submitted" }, { "date": "2003", "dateType": "Collected" }] } } }
            """);

        var finding = await CheckAsync($$"""
            { "id": "a", "DOI": "10.1000/abc", "title": "A", "issued": { "date-parts": [[{{year}}]] }, "author": [{ "family": "B", "given": "C." }] }
            """);

        Assert.Equal(outcome, finding.Outcome);
    }

    [Theory]
    [InlineData("""[{ "DOI": "10.1000/abc", "status": "DOI does not exist" }]""", Outcome.Failed, "DOI does not exist")]
    [InlineData("""[{ "DOI": "10.1000/abc", "RA": "JaLC" }]""", Outcome.Uncertain, "registered with JaLC, and this check found no record to compare")]
    public async Task AsksWhoRegisteredADoiThatNeitherAgencyKnows(string agencies, object outcome, string expected)
    {
        Respond(agencies: agencies);

        Assert.Equal(new Finding((Outcome)outcome, $"{Name}: {expected}"), await CheckAsync(Entry));
    }

    [Theory]
    [InlineData("<html>")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{ "message": { "items": [1] } }""")]
    [InlineData("""{ "message": { "items": [{ "DOI": "10.1000/abc", "title": [1], "issued": { "date-parts": [[]] } }] } }""")]
    public async Task IsUncertainAboutARecordThatItCannotRead(string record)
    {
        Respond(crossref: record);

        Assert.Equal(Outcome.Uncertain, (await CheckAsync(Entry)).Outcome);
    }

    [Fact]
    public async Task IsUncertainWhenCrossrefDoesNotAnswer()
    {
        _web.Respond = static _ => new(HttpStatusCode.Forbidden);

        Assert.Equal(new Finding(Outcome.Uncertain, $"{Name}: Crossref: HTTP 403"), await CheckAsync(Entry));
        Assert.Single(_web.Requests);
    }

    [Fact]
    public async Task LeavesOutAWorkWithNoDoi()
    {
        Assert.Empty(await DoiRecords.CheckAsync("""[{ "id": "a", "URL": "https://example.org/" }]""", _web.Client));
        Assert.Empty(_web.Requests);
    }

    [Fact]
    public async Task AsksForManyWorksAtOnceExceptOneWithACommaInItsDoi()
    {
        var entries = Enumerable.Range(0, 41).Select(static i => $$"""{ "id": "a{{i}}", "DOI": "10.1000/{{(i == 0 ? "a,b" : i)}}", "title": "A" }""");
        Respond();

        var findings = await DoiRecords.CheckAsync($"[{string.Join(',', entries)}]", _web.Client);

        Assert.Equal(41, findings.Length);
        var requests = _web.Requests.Where(static address => address.StartsWith("https://api.crossref.org/", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, requests.Count);
        Assert.Contains(requests, static address => address.Contains("&filter=doi:10.1000%2F1,doi:10.1000%2F2,", StringComparison.Ordinal));
        Assert.Contains(requests, static address => address.EndsWith("&filter=doi:10.1000%2F40", StringComparison.Ordinal));
        Assert.Contains("https://api.crossref.org/works/10.1000%2Fa%2Cb", requests);
    }

    [Theory]
    [InlineData(2005, Outcome.Passed)]
    [InlineData(2015, Outcome.Failed)]
    public async Task ComparesAWorkWithACommaInItsDoi(int year, object outcome)
    {
        Respond(crossref: $$"""{ "message": { "DOI": "10.1000/a,b", {{Title}}, "issued": { "date-parts": [[{{year}}]] }, {{Authors}} } }""");

        var finding = await CheckAsync(Entry.Replace("10.1000/abc", "10.1000/a,b", StringComparison.Ordinal));

        Assert.Equal(outcome, finding.Outcome);
        Assert.Equal(["https://api.crossref.org/works/10.1000%2Fa%2Cb"], _web.Requests);
    }

    [Theory]
    [InlineData(404, Outcome.Failed, 3)]
    [InlineData(403, Outcome.Uncertain, 1)]
    public async Task LooksElsewhereForADoiWithACommaOnlyIfCrossrefHasNone(int status, object outcome, int requests)
    {
        _web.Respond = address => new Uri(address).Host == "doi.org"
            ? new(HttpStatusCode.OK) { Content = new StringContent("[{ \"status\": \"DOI does not exist\" }]") }
            : new((HttpStatusCode)status);

        var finding = await CheckAsync(Entry.Replace("10.1000/abc", "10.1000/a,b", StringComparison.Ordinal));

        Assert.Equal(outcome, finding.Outcome);
        Assert.Equal(requests, _web.Requests.Count);
    }

    [Theory]
    [InlineData("Determinants of $2\\times 2$ matrices", "Determinants of 2 × 2 matrices")]
    [InlineData("Nested Rˆ", "Nested R-hat")]
    [InlineData("The QR &amp; QL algorithms", "The QR & QL algorithms")]
    [InlineData("Goodness‐of‐fit", "goodness of fit")]
    public void SimplifiesTwoWaysToWriteATitle(string left, string right)
    {
        Assert.Equal(DoiRecords.Simplify(left), DoiRecords.Simplify(right));
    }

    private Task<Finding> CheckAsync(string entry, string title, string year, string authors)
    {
        Respond(crossref: $$"""{ "message": { "items": [{ "DOI": "10.1000/ABC", {{title}}, {{year}}, {{authors}} }] } }""");
        return CheckAsync(entry);
    }

    private async Task<Finding> CheckAsync(string entry)
    {
        return Assert.Single(await DoiRecords.CheckAsync($"[{entry}]", _web.Client));
    }

    // A search with no result is an empty list. Elsewhere, no record means 404.
    private void Respond(string crossref = """{ "message": { "items": [] } }""", string? dataCite = null, string? agencies = null)
    {
        _web.Respond = address => (new Uri(address).Host switch
        {
            "api.crossref.org" => crossref,
            "api.datacite.org" => dataCite,
            _ => agencies,
        }) is { } text ? new(HttpStatusCode.OK) { Content = new StringContent(text) } : new(HttpStatusCode.NotFound);
    }
}
