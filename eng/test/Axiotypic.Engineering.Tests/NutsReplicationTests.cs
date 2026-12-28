// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using NutsMemory;

namespace Axiotypic.Engineering.Tests;

public sealed class NutsReplicationTests
{
    private static string Study(string name) =>
        TemporaryDirectory.Source.PathTo("notes", "performance", "nuts-memory", name);

    [Fact]
    public void ReorderedRowsReproduceThePublishedSummaryAndPairedCounts()
    {
        using var dir = new TemporaryDirectory();
        var rows = File.ReadAllLines(Study("ownership.csv"));
        Array.Reverse(rows, 1, rows.Length - 1);
        var output = Compare(dir, rows);

        Assert.Equal(File.ReadAllLines(Study("ownership-summary.csv")),
            File.ReadAllLines(Path.Combine(output, "ownership-summary.csv")));
        var report = File.ReadAllText(Path.Combine(output, "comparison.md"));
        Assert.Contains("| ≥2,048 | Replication | -8.28 ", report, StringComparison.Ordinal);
        Assert.Contains("| 20/20 | 11/20 | 11/20 |", report, StringComparison.Ordinal);
        Assert.Equal(81, File.ReadAllLines(Path.Combine(output, "diagnostics.csv")).Length);
    }

    [Fact]
    public void LowerCpuDoesNotCountAsAnElapsedSaving()
    {
        using var dir = new TemporaryDirectory();
        var rows = File.ReadAllLines(Study("ownership.csv"));
        for (var i = 1; i < rows.Length; i++)
        {
            var fields = rows[i].Split(',');
            if (fields[0] != "schools" || fields[3] is not ("main" or "oneMiB"))
            {
                continue;
            }

            // The elapsed statistic for main is the median of 120, 500 and 110 ms.
            var main = fields[3] == "main";
            fields[6] = main ? "120" : "100";
            fields[7] = main ? "500" : "100";
            fields[8] = main ? "110" : "100";
            fields[9] = main ? "50" : "100";
            rows[i] = string.Join(',', fields);
        }

        var output = Compare(dir, rows);
        var lines = File.ReadAllLines(Path.Combine(output, "comparison.md"));
        var row = Assert.Single(lines, line => line.StartsWith("| 29 | Replication | -50.00 ", StringComparison.Ordinal));
        Assert.Contains("| 20.00 (20.00 to 20.00) |", row, StringComparison.Ordinal);
        Assert.EndsWith("| 4/4 | 0/4 | 0/4 |", row, StringComparison.Ordinal);
    }

    [Fact]
    public void MatchingBuildsCanDifferFromTheOriginalMachine()
    {
        using var dir = new TemporaryDirectory();
        var rows = File.ReadAllLines(Study("ownership.csv"));
        var digest = new string('A', 64);
        for (var i = 1; i <= 4; i++)
        {
            rows[i] = rows[i][..^64] + digest;
        }

        var output = Compare(dir, rows);
        var report = File.ReadAllText(Path.Combine(output, "comparison.md"));
        Assert.Contains("Review these differences", report, StringComparison.Ordinal);
        Assert.Contains(digest, File.ReadAllText(Path.Combine(output, "diagnostics.csv")), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(2, "1")]
    [InlineData(4, "8")]
    [InlineData(6, "NaN")]
    [InlineData(9, "0")]
    [InlineData(10, "-1")]
    [InlineData(17, "1")]
    [InlineData(25, "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void RejectsWrongScheduleBadMeasurementsAndDifferencesWithinAHost(int column, string value)
    {
        using var dir = new TemporaryDirectory();
        var rows = File.ReadAllLines(Study("ownership.csv"));
        var fields = rows[1].Split(',');
        fields[column] = value;
        rows[1] = string.Join(',', fields);
        Assert.Throws<InvalidDataException>(() => Compare(dir, rows));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RejectsDuplicateAndMissingMeasurements(bool duplicate)
    {
        using var dir = new TemporaryDirectory();
        var rows = File.ReadAllLines(Study("ownership.csv"));
        rows[^1] = rows[1];
        Assert.Throws<InvalidDataException>(() => Compare(dir, duplicate ? rows : rows[..^1]));
    }

    [Fact]
    public void NeverOverwritesAnExistingRun()
    {
        using var dir = new TemporaryDirectory();
        var saved = dir.Write("ownership.csv", "original data");
        Assert.Throws<IOException>(() => Replication.Run(Study(""), dir.Path, smoke: false));
        Assert.Equal("original data", File.ReadAllText(saved));
    }

    private static string Compare(TemporaryDirectory dir, string[] rows)
    {
        var output = Path.Combine(dir.Path, "analysis");
        var input = dir.Write("input.csv", string.Join('\n', rows));
        ReplicationResults.Compare(Study("ownership.csv"), input, output);
        return output;
    }
}
