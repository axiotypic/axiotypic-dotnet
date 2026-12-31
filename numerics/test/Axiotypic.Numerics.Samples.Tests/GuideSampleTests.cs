// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Samples;

[Trait("Tier", "Functional")]
public sealed class GuideSampleTests
{
    /// <summary>Each program is on a page in <c>site/guides/modeling</c>, beside the output that is saved with it.</summary>
    [Theory]
    [InlineData("DesignMatrix")]
    [InlineData("Formulas")]
    [InlineData("ReferenceLevels")]
    [InlineData("VaryingEffects")]
    [InlineData("SavedSchema")]
    [InlineData("SavedPredictor")]
    [InlineData("AnalysisPlans")]
    [InlineData("RecordedRuns")]
    [InlineData("MethodCode")]
    [InlineData("Replications")]
    [InlineData("SharedReports")]
    [InlineData("Contrasts")]
    [InlineData("SuccessCounts")]
    [InlineData("EventCounts")]
    [InlineData("RowWeights")]
    [InlineData("CountTables")]
    [InlineData("ClassCounts")]
    [InlineData("LogLinearDesign")]
    public async Task BothProgramsPrintTheOutputOnThePage(string sample)
    {
        var path = Path.Combine(SampleProgram.DirectoryFor(sample), $"{sample}.txt");
        var expected = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);

        Assert.NotEmpty(expected);
        Assert.Equal(expected, await SampleProgram.OutputAsync($"{sample}.cs"));
        Assert.Equal(expected, await SampleProgram.OutputAsync($"{sample}.fsx"));
    }
}
