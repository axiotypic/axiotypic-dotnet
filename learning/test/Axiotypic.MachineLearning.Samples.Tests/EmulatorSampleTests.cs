// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Samples;

[Trait("Tier", "Functional")]
public sealed class EmulatorSampleTests
{
    // A calculation in NumPy with 80-bit solves, from the same design and measurements, gives every number here. It shares
    // no code with the library.
    [Fact]
    public async Task TheEmulatorKnowsNewTimesBetterThanNewSettings()
    {
        // Each version takes 12 to 16 seconds alone, mostly in exact arithmetic for the joint predictions. On a slow CI machine
        // that ran the Bayesian tests too, each has taken more than five minutes.
        var limit = TimeSpan.FromMinutes(10);
        Assert.Equal([
            "The design has 45 rows from 9 settings at 5 times.",
            "Test | RMSE | Interval width | Missed | Predictions",
            "Held-out settings | 0.1136 | 0.6977 | 0 | 45",
            "Held-out times, 4 to 8 | 0.0073 | 0.0529 | 0 | 27",
            "Held-out times, 2 and 10 | 0.0470 | 0.1142 | 2 | 18",
            "Mean of the other settings | 0.4569 |  |  | 45",
            "Rejected: Group 1 is on both sides of the split.",
            "Rejected: The scales use rows other than the training rows.",
            "Method | Interval width | Missed | Plants",
            "Simulator | 0.033 | 1 | 200",
            "Emulator, mean only | 0.033 | 72 | 200",
            "Emulator, separate times | 0.062 | 24 | 200",
            "Emulator, joint times | 0.090 | 11 | 200"
        ], await SampleOutput.BothLanguagesAsync("Emulator", limit));
    }
}
