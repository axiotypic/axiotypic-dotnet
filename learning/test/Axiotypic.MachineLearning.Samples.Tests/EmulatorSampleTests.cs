// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Samples;

[Trait("Tier", "Functional")]
public sealed class EmulatorSampleTests
{
    // A calculation in NumPy with 80-bit solves, from the same design and measurements, gives every number here. It shares
    // no code with the library.
    [Theory]
    [InlineData("Emulator.cs")]
    [InlineData("Emulator.fsx")]
    public async Task TheEmulatorKnowsNewTimesBetterThanNewSettings(string sample)
    {
        var lines = await SampleProgram.OutputAsync(sample);
        Assert.Equal([
            "45 runs: 9 settings at 5 times",
            "Held-out settings: error 0.1136, interval width 0.6977, missed 0 of 45",
            "Held-out times, 4 to 8: error 0.0073, interval width 0.0529, missed 0 of 27",
            "Held-out times, 2 and 10: error 0.0470, interval width 0.1142, missed 2 of 18",
            "Mean of the other settings: error 0.4569",
            "Rejected: Group 1 is on both sides of the split.",
            "Rejected: The scales use rows other than the training rows.",
            "Simulator: interval width 0.033, missed 1 of 200",
            "Emulator, mean only: interval width 0.033, missed 72 of 200",
            "Emulator, separate times: interval width 0.062, missed 24 of 200",
            "Emulator, joint times: interval width 0.090, missed 11 of 200"
        ], lines);
    }
}
