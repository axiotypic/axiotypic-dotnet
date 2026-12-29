// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Samples;

[Trait("Tier", "Functional")]
public sealed class AttendanceSampleTests
{
    [Theory]
    [InlineData("Attendance.cs")]
    [InlineData("Attendance.fsx")]
    public async Task TheProgramPredictsTheHeldOutVisitAndANewVisit(string sample)
    {
        var lines = await SampleProgram.OutputAsync(sample);
        Assert.Equal([
            "Case 005 prediction 6.25",
            "Root mean squared error 0.25",
            "Two hours at site B 7.55"
        ], lines);
    }
}
