// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Samples;

[Trait("Tier", "Functional")]
public sealed class ScoreBatchesSampleTests
{
    [Theory]
    [InlineData("ScoreBatches.cs")]
    [InlineData("ScoreBatches.fsx")]
    public async Task AFinalBatchWithNoObservedHoursUsesTheSameTrainingMean(string sample)
    {
        var split = await SampleProgram.OutputAsync(sample);
        var together = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, "3");
        together.EnsureSuccess();
        Assert.Equal([
            "Case 006 predicted score 6.181818181818182",
            "Case 007 predicted score 7.5606060606060606",
            "Case 008 predicted score 6.181818181818182"
        ], split);
        Assert.Equal(split, together.StandardOutput.Split('\n'));
    }
}
