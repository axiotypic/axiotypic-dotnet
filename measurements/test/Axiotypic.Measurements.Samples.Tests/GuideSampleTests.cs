// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements.Samples;

[Trait("Tier", "Functional")]
public sealed class GuideSampleTests
{
    /// <summary>Each program is on a page in <c>site/guides/measurements</c>, beside the output that is saved with it.</summary>
    [Theory]
    [InlineData("Survey")]
    [InlineData("Recording")]
    [InlineData("Exchange")]
    [InlineData("Summaries")]
    [InlineData("Durations")]
    [InlineData("CompleteCases")]
    public async Task BothProgramsPrintTheOutputOnThePage(string sample)
    {
        var path = Path.Combine(SampleProgram.DirectoryFor(sample), $"{sample}.txt");
        var expected = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);

        Assert.NotEmpty(expected);
        Assert.Equal(expected, await SampleProgram.OutputAsync($"{sample}.cs"));
        Assert.Equal(expected, await SampleProgram.OutputAsync($"{sample}.fsx"));
    }
}
