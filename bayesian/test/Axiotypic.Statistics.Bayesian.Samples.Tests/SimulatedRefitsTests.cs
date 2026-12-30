// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class SimulatedRefitsTests
{
    [Fact]
    public async Task BothLanguagesRefitOneFailureOfEachKind()
    {
        var lines = await SampleProgram.OutputAsync("SimulatedRefits.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("SimulatedRefits.fsx"));

        // Platforms round differently, so one of the three refits can go the other way.
        Assert.InRange(PassesOnSimulatedData(SampleTable.Section(lines, "One center")), 2, 3);
        Assert.InRange(PassesOnSimulatedData(SampleTable.Section(lines, "Clinic effects")), 0, 1);
    }

    private static int PassesOnSimulatedData(string[] section)
    {
        var table = new SampleTable(section, "Data");
        Assert.Equal(["Original", "Same data again", "Simulated 1", "Simulated 2", "Simulated 3"], table.Labels);
        Assert.Equal("False", table["Original", "Passed"]);

        // Every simulated dataset comes from one chain, with its own draw and seeds.
        var simulated = table.Rows.Skip(2).ToArray();
        Assert.Single(simulated.Select(row => row["Chain"]).Distinct());
        Assert.Equal(["332", "665", "999"], simulated.Select(row => row["Draw"]));
        Assert.Equal(["142", "143", "144"], simulated.Select(row => row["Data seed"]));
        Assert.Equal(["41", "42", "242", "243", "244"], table.Rows.Select(row => row["Fit seed"]));

        // The last column repeats the sampling check, and the last line counts it.
        Assert.All(table.Rows, row => Assert.Equal(row["Findings"] == "0", row["Passed"] == "True"));
        var passed = simulated.Count(row => row["Passed"] == "True");
        Assert.Contains($"The failure did not recur in {passed} of 3 simulated datasets.", section);
        return passed;
    }
}
