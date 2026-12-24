// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

public class BibliographyTests
{
    private const string Entries = """
        [
          { "id": "first2001", "DOI": "10.1000/abc" },
          { "id": "second2002", "URL": "https://example.org/paper" }
        ]
        """;

    [Fact]
    public void AcceptsEntriesWithADoiOrAnAddress()
    {
        Assert.Empty(Bibliography.FindProblems(Entries, [new("A.cs", "See https://doi.org/10.1000/ABC.")]));
    }

    [Fact]
    public void ReportsAnEntryWithNoDoiOrAddress()
    {
        Assert.Equal(["third2003 has no DOI and no URL."], Bibliography.FindProblems("""[{ "id": "third2003" }]""", []));
    }

    [Fact]
    public void ReportsTheSameDoiTwice()
    {
        const string Duplicates = """[{ "id": "a", "DOI": "10.1000/abc" }, { "id": "b", "DOI": "10.1000/ABC" }]""";

        Assert.Equal(["b has the same DOI as a."], Bibliography.FindProblems(Duplicates, []));
    }

    [Fact]
    public void ReportsADoiThatHasNoEntry()
    {
        Assert.Equal(
            ["A.cs cites 10.1000/xyz, which is not in the bibliography."],
            Bibliography.FindProblems(Entries, [new("A.cs", "10.1000/xyz and 10.1000/xyz again")]));
    }

    [Theory]
    [InlineData("(https://doi.org/10.1000/abc).", "10.1000/abc")]
    [InlineData("[text](https://doi.org/10.1016/0045-7825(90)90001-x)", "10.1016/0045-7825(90)90001-x")]
    [InlineData("<see href=\"https://doi.org/10.1000/abc\">", "10.1000/abc")]
    [InlineData("**10.1000/abc**", "10.1000/abc")]
    [InlineData("version 10.1/2", null)]
    public void FindsTheDoiWithoutTheTextAroundIt(string text, string? expected)
    {
        Assert.Equal(expected, Bibliography.FindDois(text).SingleOrDefault());
    }

    [Fact]
    public void ReportsTheSameKeyTwice()
    {
        const string Duplicates = """[{ "id": "a", "DOI": "10.1000/abc" }, { "id": "a", "DOI": "10.1000/xyz" }]""";

        Assert.Equal(
            ["a is the key of more than one work. Quarto would cite only the last."],
            Bibliography.FindProblems(Duplicates, []));
    }

    [Fact]
    public void ReportsAnEmptyDoiAndOneWrittenAsAnAddress()
    {
        const string Wrong = """[{ "id": "a", "DOI": "" }, { "id": "b", "DOI": "https://doi.org/10.1000/abc" }]""";

        Assert.Equal(
            [
                "a has no DOI and no URL.",
                "b has the DOI https://doi.org/10.1000/abc, which does not start with 10. Leave out the address.",
            ],
            Bibliography.FindProblems(Wrong, []));
    }
}
