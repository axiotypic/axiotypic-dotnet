// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Threading.Channels;

namespace StudyDesigner.Core.Simulation;

public class SimulationRunnerTests
{
    private static readonly StudyExample s_small = Examples.Simulation with { Studies = 20, Sizes = "10, 12" };
    private readonly Channel<SimulationState> _states = Channel.CreateUnbounded<SimulationState>();

    [Fact]
    public async Task FinishedRunner_CanStopDiscardAndStartAgain()
    {
        using var runner = CreateRunner();

        runner.Start(new SimulationState(s_small.ToMeans()));
        var first = await ReadEndAsync();
        runner.Stop();
        runner.Discard();
        runner.Start(new SimulationState((s_small with { Sizes = "11" }).ToMeans()));
        var second = await ReadEndAsync();

        Assert.Equal([10, 12], first.Finished.Select(size => size.Size));
        Assert.Equal([11], second.Finished.Select(size => size.Size));
        Assert.False(second.IsStopped);
    }

    [Fact]
    public async Task StoppedRunner_ReportsThatItStopped()
    {
        using var runner = CreateRunner();

        runner.Start(new SimulationState((s_small with { Studies = 5000 }).ToMeans()));
        await _states.Reader.ReadAsync(TestContext.Current.CancellationToken);
        runner.Stop();
        var end = await ReadEndAsync();

        Assert.True(end.IsStopped);
        Assert.Empty(end.Finished);
    }

    [Fact]
    public async Task NewStart_SilencesTheOneBefore()
    {
        using var runner = CreateRunner();

        runner.Start(new SimulationState((s_small with { Studies = 5000 }).ToMeans()));
        await _states.Reader.ReadAsync(TestContext.Current.CancellationToken);
        runner.Start(new SimulationState(s_small.ToMeans()));
        var end = await ReadEndAsync();

        Assert.Equal(20, end.Inputs.Bayesian.Studies);
        Assert.False(end.IsStopped);
    }

    [Fact]
    public async Task Failure_IsReported()
    {
        var failure = new TaskCompletionSource<Exception>();
        using var runner = new SimulationRunner(
            _ => throw new InvalidOperationException("The page failed."), failure.SetResult, workers: 1);

        runner.Start(new SimulationState(s_small.ToMeans()));
        var exception = await failure.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal("The page failed.", exception.Message);
    }

    private SimulationRunner CreateRunner() => new(
        state => _states.Writer.TryWrite((SimulationState)state), exception => _states.Writer.TryComplete(exception), Environment.ProcessorCount);

    private async Task<SimulationState> ReadEndAsync()
    {
        await foreach (var state in _states.Reader.ReadAllAsync(TestContext.Current.CancellationToken))
        {
            if (state.Running is null)
            {
                return state;
            }
        }

        throw new InvalidOperationException("The simulation reported no end.");
    }
}
