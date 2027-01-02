// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Kinds;

namespace StudyDesigner.Core.Simulation;

public class SimulationRunTests
{
    private static readonly MeansInputs s_small = (Examples.Simulation with { Studies = 20, Sizes = "10, 12" }).ToMeans();

    [Fact]
    public async Task Run_ReportsEachSize()
    {
        var states = new List<SimulationState>();
        var last = await SimulationRun.RunAsync(
            s_small, states.Add, Environment.ProcessorCount, TestContext.Current.CancellationToken);

        Assert.Equal([10, 12], last.Finished.Select(size => size.Size));
        Assert.Null(last.Running);
        Assert.False(last.IsStopped);
        Assert.Equal(1, last.Share);
        Assert.Equal([10, 12], states.Select(state => state.Running!.Value).Distinct());
        Assert.Single(states.Last().Finished);
        Assert.Equal(states.OrderBy(state => state.Share), states);
    }

    [Fact]
    public async Task StoppedRun_KeepsTheSizesThatHaveFinished()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var last = await SimulationRun.RunAsync(s_small, state =>
        {
            if (state.Running == 12)
            {
                source.Cancel();
            }
        }, Environment.ProcessorCount, source.Token);

        Assert.Equal(10, Assert.Single(last.Finished).Size);
        Assert.Null(last.Running);
        Assert.True(last.IsStopped);
    }

    [Fact]
    public void Results_HoldForInputsThatASimulationDoesNotUse()
    {
        var state = new SimulationState(Examples.Simulation.ToMeans());

        Assert.True(state.IsFor((Examples.Simulation with { TargetPercent = 90, Size = 3, Level = 0.1 }).ToInputs()));
        Assert.False(state.IsFor((Examples.Simulation with { Gain = 4 }).ToInputs()));
        Assert.False(state.IsFor((Examples.Simulation with { NarrowWidth = 6 }).ToInputs()));
        Assert.False(state.IsFor((Examples.Simulation with { GainStandardDeviation = 2 }).ToInputs()));
    }
}
