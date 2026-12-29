// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Samples;

[Trait("Tier", "Functional")]
public sealed class ScoreBatchesSampleTests
{
    [Fact]
    public async Task AFinalBatchWithNoObservedHoursUsesTheSameTrainingMean()
    {
        const string Headings = "Case | Predicted score";
        string[] scores = ["006 | 6.181818181818182", "007 | 7.5606060606060606", "008 | 6.181818181818182"];

        // Each batch has a table of its own, so only the headings between the scores depend on the size.
        var apart = await SampleOutput.BothLanguagesAsync("ScoreBatches");
        Assert.Equal([Headings, .. scores[..2], Headings, scores[2]], apart);
        foreach (var sample in new[] { "ScoreBatches.cs", "ScoreBatches.fsx" })
        {
            var together = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, "3");
            together.EnsureSuccess();
            Assert.Equal([Headings, .. scores], SampleOutput.Rows(together.StandardOutput.Split('\n')));
        }
    }
}
