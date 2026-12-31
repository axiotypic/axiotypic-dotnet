// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content.Samples;

/// <summary>The sample with its output redirected, which gives plain text.</summary>
[Trait("Tier", "Functional")]
public sealed class EveryBlockTests
{
    [Theory]
    [InlineData("EveryBlock.cs")]
    [InlineData("EveryBlock.fsx")]
    public async Task RedirectedOutputIsPlainTextWithEveryColumn(string sample)
    {
        var lines = await SampleProgram.OutputAsync(sample);

        Assert.DoesNotContain(lines, line => line.Contains('\e', StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.Contains(".html", StringComparison.Ordinal));
        string[] expected =
        [
            "Dose study",
            "==========",
            "Text can be strong, stressed or code.",
            "It can have a link (https://example.com/), and the mean is 12.35.",
            "- A short item.",
            "2. Compare.",
            "(1,000 rows not shown)",
            "    if dose > 10:",
            "response[i] = beta[0] + beta[1] dose[i] + epsilon[i]",
            "The slope is beta[1].",
            "Note: A value cannot act on the terminal: \\u001B[31mthis is not red.",
            "Warning: The sample is small.",
            "Response by dose",
            "This text stands in for markup that only a web page can show.",
        ];
        Assert.All(expected, line => Assert.Contains(line, lines.Select(shown => shown.TrimEnd('\r'))));
        var headings = Assert.Single(lines, line => line.StartsWith("Day 1 ", StringComparison.Ordinal));
        Assert.Equal(80, headings.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    // On Windows the two programs can get different encodings, and then differ in the characters that one of them lacks.
    [Fact]
    public async Task BothLanguagesWriteTheSame() =>
        Assert.Equal(Comparable(await SampleProgram.OutputAsync("EveryBlock.cs")), Comparable(await SampleProgram.OutputAsync("EveryBlock.fsx")));

    private static IEnumerable<string> Comparable(string[] lines) =>
        lines.Where(line => !line.Contains("(Tokyo)", StringComparison.Ordinal)).Select(line => line.TrimEnd('\r'));
}
