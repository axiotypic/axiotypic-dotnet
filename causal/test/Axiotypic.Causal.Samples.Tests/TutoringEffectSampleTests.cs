// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Samples;

[Trait("Tier", "Functional")]
public sealed class TutoringEffectSampleTests
{
    [Theory]
    [InlineData("TutoringEffect.cs")]
    [InlineData("TutoringEffect.fsx")]
    public async Task TheProgramAveragesBothPredictionsOverTheSameStudents(string sample)
    {
        // The two prior attainment groups have equal weight. The variance is 173/32000.
        var lines = await SampleProgram.OutputAsync(sample);
        Assert.Equal([
            "ControlProbability 0.45",
            "TreatedProbability 0.60",
            "ProbabilityDifference 0.15",
            "Standard error 0.0735272",
            "95% confidence interval [0.0058893, 0.2941107]"
        ], lines);
    }
}
