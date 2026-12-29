// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

public class CheckReportTests
{
    [Fact]
    public void ListsFailuresFirstAndCountsThem()
    {
        var (text, hasFailed) = CheckReport.Write(
            "Links",
            [
                new(Outcome.Uncertain, "c: HTTP 403"), new(Outcome.Failed, "b: HTTP 404"),
                new(Outcome.Failed, "a: HTTP 404"), new(Outcome.Passed, "d"),
            ],
            new HashSet<string>());

        Assert.True(hasFailed);
        Assert.Equal(
            """
            Links: 4 checked, 2 failed, 1 uncertain, 0 accepted

            Failed:
              a: HTTP 404
              b: HTTP 404

            Uncertain:
              c: HTTP 403

            """,
            text,
            ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void PassesWithUncertainResultsAndAcceptedFailures()
    {
        var (text, hasFailed) = CheckReport.Write(
            "Works", [new(Outcome.Uncertain, "a"), new(Outcome.Failed, "b")], new HashSet<string> { "b" });

        Assert.False(hasFailed);
        Assert.Contains("1 uncertain, 1 accepted", text, StringComparison.Ordinal);
        Assert.Contains("Accepted:", text, StringComparison.Ordinal);
    }

    [Fact]
    public void KeepsTextFromAServerOnOneLine()
    {
        var (text, _) = CheckReport.Write(
            "Works", [new(Outcome.Failed, "a: \"One\n::error::two\e[31m\"")], new HashSet<string>());

        Assert.Contains("  a: \"One ::error::two [31m\"", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a: \"One ##[error]two\"", "a: \"One ## [error]two\"")]
    [InlineData("a: \"One ###[add-mask]two\"", "a: \"One ### [add-mask]two\"")]
    [InlineData("a: \"One ##\n[error]two\"", "a: \"One ## [error]two\"")]
    public void WritesNoCommandToTheRunnerInsideALine(string finding, string expected)
    {
        var (text, _) = CheckReport.Write("Works", [new(Outcome.Failed, finding)], new HashSet<string>());

        Assert.Contains($"  {expected}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("##[", text, StringComparison.Ordinal);
    }
}
