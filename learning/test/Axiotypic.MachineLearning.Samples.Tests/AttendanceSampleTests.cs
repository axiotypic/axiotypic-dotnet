// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Samples;

[Trait("Tier", "Functional")]
public sealed class AttendanceSampleTests
{
    [Fact]
    public async Task TheProgramPredictsTheHeldOutVisitAndANewVisit()
    {
        Assert.Equal([
            "The predicted score for case 005 is 6.25.",
            "The root mean squared error is 0.25.",
            "The predicted score for two hours at site B is 7.55."
        ], await SampleOutput.BothLanguagesAsync("Attendance"));
    }
}
