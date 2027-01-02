// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Kinds;

namespace StudyDesigner.Core.Simulation;

/// <summary>Simulates every size of a page, one after the other.</summary>
public static class SimulationRun
{
    private static readonly TimeSpan s_reportEvery = TimeSpan.FromMilliseconds(100);

    /// <summary>Runs the simulation on other threads.</summary>
    /// <param name="inputs">Inputs for a posterior probability without problems.</param>
    /// <param name="report">Receives the state about ten times a second and after each size.</param>
    /// <param name="workers">How many studies to analyze at once.</param>
    /// <param name="cancellationToken">Stops the simulation. The sizes that have finished stay.</param>
    /// <returns>The state at the end.</returns>
    public static async Task<SimulationState> RunAsync(
        MeansInputs inputs, Action<SimulationState> report, int workers, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(report);
        var state = new SimulationState(inputs);
        foreach (var size in inputs.Bayesian.GetSizes())
        {
            var progress = new SimulationProgress();
            state = state with { Running = size };
            report(state);
            var work = Task.Run(
                () => PosteriorSimulation.Run(inputs, size, progress, workers, cancellationToken), CancellationToken.None);
            while (await Task.WhenAny(work, Task.Delay(s_reportEvery, CancellationToken.None)).ConfigureAwait(false) != work)
            {
                report(state with { FinishedStudies = progress.Finished });
            }

            try
            {
                state = state with { Finished = state.Finished.Add(await work.ConfigureAwait(false)) };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return state with { Running = null, IsStopped = true };
            }
        }

        return state with { Running = null };
    }
}
