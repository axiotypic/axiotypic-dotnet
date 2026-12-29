// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;

namespace Axiotypic.Engineering.Tests;

public sealed class ExternalLinksTests : IDisposable
{
    private readonly FakeWeb _web = new();

    public void Dispose()
    {
        _web.Dispose();
    }

    [Theory]
    [InlineData("See [text](https://example.org/a).", "https://example.org/a")]
    [InlineData("[a](https://example.org/a_(b))", "https://example.org/a_(b)")]
    [InlineData("[a](https://example.org/a){target=_blank}", "https://example.org/a")]
    [InlineData("[https://example.org/a](page.qmd)", "https://example.org/a")]
    [InlineData("<https://example.org/a>, or https://example.org/a.", "https://example.org/a")]
    [InlineData("https://example.org/a#one and https://example.org/a#two", "https://example.org/a")]
    [InlineData("""{ "footer": "<a href=\"https://example.org/a\">a</a>" }""", "https://example.org/a")]
    [InlineData("Open `http://localhost:8080/`.", null)]
    [InlineData("https://doi.org/10.1000/abc", null)]
    public void FindsTheAddressWithoutTheTextAroundIt(string text, string? expected)
    {
        Assert.Equal(expected, ExternalLinks.Find([new("a.qmd", text)], "[]").Keys.SingleOrDefault());
    }

    [Fact]
    public void ListsEveryFileAndWorkWithTheSameAddress()
    {
        const string Works = """[{ "id": "first2001", "URL": "https://example.org/a" }, { "id": "second2002", "DOI": "10.1000/abc" }]""";

        var link = Assert.Single(ExternalLinks.Find([new("b.md", "https://example.org/a"), new("a.qmd", "https://example.org/a")], Works));

        Assert.Equal(["a.qmd", "b.md", "first2001"], link.Value);
    }

    [Theory]
    [InlineData(200, Outcome.Passed)]
    [InlineData(404, Outcome.Failed)]
    [InlineData(403, Outcome.Uncertain)]
    public async Task FailsOnlyIfThePageIsCertainlyMissing(int status, object outcome)
    {
        _web.Respond = _ => new((HttpStatusCode)status);

        var finding = await ExternalLinks.CheckAsync("https://example.org/a", ["a.qmd"], _web.Client, static _ => false);

        Assert.Equal(outcome, finding.Outcome);
        Assert.StartsWith("https://example.org/a (in a.qmd)", finding.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/a%20b.md", Outcome.Passed)]
    [InlineData("https://github.com/axiotypic/axiotypic-dotnet/tree/main/docs/c.md", Outcome.Failed)]
    public async Task LooksForOurOwnFilesInTheCheckout(string address, object outcome)
    {
        var finding = await ExternalLinks.CheckAsync(address, ["a.qmd"], _web.Client, static path => path == "docs/a b.md");

        Assert.Equal(outcome, finding.Outcome);
        Assert.Empty(_web.Requests);
    }

    [Fact]
    public async Task FailsOnTextThatIsNotAnAddress()
    {
        var finding = await ExternalLinks.CheckAsync("https://", ["a.qmd"], _web.Client, static _ => true);

        Assert.Equal(new Finding(Outcome.Failed, "https:// (in a.qmd): not a valid address"), finding);
    }
}
