// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Simulation;

namespace StudyDesigner.Core.Pages;

public class SimulationPageTests
{
    private static readonly SimulationState s_new = new(Examples.Simulation.ToMeans());

    [Fact]
    public void NewSimulation_WaitsForThePerson()
    {
        var page = SimulationPage.Create(s_new);

        Assert.Equal(NoticeAction.Simulate, page.Notice?.Action);
        Assert.StartsWith("1,800 studies in all, 200 for each size and truth.", page.Notice?.Message, StringComparison.Ordinal);
        Assert.Null(page.Progress);
        Assert.Empty(page.Tiles);
        Assert.Null(page.Table);
        Assert.Equal("priors", Assert.Single(page.Charts).Key);
    }

    [Fact]
    public void RunningSimulation_ShowsWhatIsReady()
    {
        var page = SimulationPage.Create(s_new with
        {
            Finished = [Results.Create(50, 0.6), Results.Create(70, 0.8)],
            Running = 90,
            FinishedStudies = 300,
        });

        Assert.Equal(
            new(false, "Simulating 90 per group", "300 of 600 studies finished. The results for 50 and 70 are ready.",
                NoticeAction.Cancel), page.Notice);
        Assert.Equal(2.5 / 3, page.Progress!.Value, 1e-12);

        // The tiles show the largest size that has finished.
        Assert.Equal(("Claims a gain of 5", "80.0%", "75.0% to 85.0%, 70 per group"),
            (page.Tiles[0].Label, page.Tiles[0].Value, page.Tiles[0].Caption));
        Assert.Equal(["Gain of 5", "Claims a gain", "60.0% (55.0 to 65.0)", "80.0% (75.0 to 85.0)", "Running"], page.Table!.Rows[1]);
    }

    [Fact]
    public void StoppedSimulation_KeepsWhatHasFinished()
    {
        var page = SimulationPage.Create(s_new with { Finished = [Results.Create(50, 0.6)], IsStopped = true });

        Assert.Equal(new(false, "The simulation was stopped",
            "Start it again to simulate every size. The results for 50 are ready.", NoticeAction.Simulate), page.Notice);
        Assert.Equal("Not run", page.Table!.Rows[0][^1]);
    }

    [Fact]
    public void StudiesWithoutAnAnswer_AreReported()
    {
        var all = s_new with { Finished = [Results.Create(50, 0.6), Results.Create(70, 0.8), Results.Create(90, 0.9, withoutAnswer: 3)] };

        Assert.Equal("3 of 1,800 studies have no answer", SimulationPage.Create(all).Notice?.Title);
        Assert.Null(SimulationPage.Create(s_new with { Finished = [.. all.Finished.Take(2), Results.Create(90, 0.9)] }).Notice);
        Assert.Equal("61.5–63.0%", ShareText.Value(new(0.615, 0.63, 0.56, 0.69)));
    }
}
