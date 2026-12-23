// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Nodes;

namespace Axiotypic.Engineering.Tests;

public class MethodPagesTests
{
    private static readonly MethodPage Page = new("methods/area/one.qmd", "One", ["A.B", "A.B.C(System.Int32)"]);

    [Fact]
    public void ReadsOnlyThePagesThatListApis()
    {
        const string Inspection = """
            {
              "fileInformation": {
                "index.qmd": { "metadata": { "title": "Home" } },
                "methods/area/one.qmd": { "metadata": { "title": "One", "apis": ["A.B", "A.B.C(System.Int32)"] } }
              }
            }
            """;

        var page = Assert.Single(MethodPages.Read(Inspection));

        Assert.Equal((Page.Path, Page.Title), (page.Path, page.Title));
        Assert.Equal(Page.Apis, page.Apis);
    }

    [Fact]
    public void LinksAnApiToEveryPageThatListsIt()
    {
        var text = MethodPages.WriteOverwrites([Page, new("methods/area/two.qmd", "Two", ["A.B"])]);

        Assert.Contains(
            "---\nuid: 'A.B'\nconceptual: *content\n---\n\n"
            + "**Method:** [One](../../methods/area/one.html), [Two](../../methods/area/two.html)\n",
            text,
            StringComparison.Ordinal);
        Assert.Contains("uid: 'A.B.C(System.Int32)'\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadsTheNameAndAddressOfEachApi()
    {
        const string Map = """
            ### YamlMime:XRefMap
            references:
            - uid: A.B
              name: B
              href: reference/A.B.html
              nameWithType: B
            - uid: A.B.#ctor
              href: reference/A.B.html#A_B__ctor
              nameWithType: 'B.B(''x'')'
            """;

        var links = MethodPages.ReadLinks(Map);

        Assert.Equal("api/reference/A.B.html", (string?)links["A.B"]!["href"]);
        Assert.Equal("B", (string?)links["A.B"]!["name"]);
        Assert.Equal("api/reference/A.B.html#A_B__ctor", (string?)links["A.B.#ctor"]!["href"]);
        Assert.Equal("B.B('x')", (string?)links["A.B.#ctor"]!["name"]);
    }

    [Fact]
    public void ReportsAnApiThatIsNotInTheReference()
    {
        Assert.Equal(
            ["methods/area/one.qmd names A.B.C(System.Int32), which is not in the API reference."],
            MethodPages.FindUnknownApis([Page], new JsonObject { ["A.B"] = new JsonObject() }));
    }

    [Theory]
    [InlineData("WARN: Unable to resolve link target: missing.qmd", true)]
    [InlineData("WARNING (/filters/main.lua:1) Unable to resolve crossref @eq-missing", true)]
    [InlineData("[WARNING] Citeproc: citation missing2000 not found", true)]
    [InlineData("\u001b[33mWARN: Text.\u001b[39m", true)]
    [InlineData("ERROR: Text.", true)]
    [InlineData("[1/4] methods/optimization/lbfgs.qmd", false)]
    [InlineData("Output created: obj/book/index.html", false)]
    public void FindsEachFormOfWarning(string line, bool isProblem)
    {
        Assert.Equal(isProblem ? [line] : [], MethodPages.FindProblems($"First line\n{line}\n"));
    }

    [Fact]
    public void ReportsOnlyLocalLinksWhoseFileDoesNotExist()
    {
        using var site = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(site.Path, "folder"));
        File.WriteAllText(Path.Combine(site.Path, "folder", "index.html"), "");
        File.WriteAllText(Path.Combine(site.Path, "a b.html"), "");
        File.WriteAllText(Path.Combine(site.Path, "page.html"), """
            <a href="https://example.org/x">1</a> <a href="//example.org/x">2</a> <a href="mailto:a@example.org">3</a>
            <a href="#part">4</a> <a href="">5</a> <a href="a%20b.html?q=1&amp;r=2#part">6</a> <a href="folder/">7</a>
            <a href="missing.html#part">8</a> <img src="missing.png"> <a href="/page.html">9</a>
            """);

        Assert.Equal(
            [
                "page.html links to missing.html#part, which does not exist.",
                "page.html links to missing.png, which does not exist.",
                "page.html links to /page.html, which does not exist.",
            ],
            MethodPages.FindBrokenLinks(site.Path));
    }
}
