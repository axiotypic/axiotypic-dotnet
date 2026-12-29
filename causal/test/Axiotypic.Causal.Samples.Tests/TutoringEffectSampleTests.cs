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
            "Measure                 Estimate  Std. error       Lower     Upper",
            "----------------------  --------  ----------  ----------  --------",
            "Control probability         0.45",
            "Treated probability          0.6",
            "Probability difference      0.15   0.0735272  0.00588932  0.294111",
            "",
            "Control sets tutoring = 0. Treatment sets tutoring = 1.",
            "All 200 training rows, equally weighted. The difference is treated minus control.",
            "Lower and Upper give the 95% confidence interval for the difference.",
            "Some numbers are rounded to 6 significant digits or to a whole number."
        ], lines);
    }
}
