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
            "Measure                Estimate   Lower 95%  Upper 95%",
            "---------------------  --------  ----------  ---------",
            "ControlProbability         0.45",
            "TreatedProbability          0.6",
            "ProbabilityDifference      0.15  0.00588932   0.294111",
            "",
            "Some numbers are rounded to 6 significant digits or to a whole number.",
            "",
            "The standard error of the difference is 0.0735."
        ], lines);
    }
}
