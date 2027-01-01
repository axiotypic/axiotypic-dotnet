// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Simulation;

/// <summary>Runs one simulation at a time for a page whose inputs can change at any moment.</summary>
public sealed class SimulationRunner : IDisposable
{
    private readonly Lock _lock = new();
    private readonly Action<SimulationState> _report;
    private readonly Action<Exception> _failed;
    private readonly int _workers;
    private CancellationTokenSource? _current;

    /// <summary>Creates the runner. It is idle until <see cref="Start"/>.</summary>
    /// <param name="report">Receives each state, on a worker thread.</param>
    /// <param name="failed">Receives an exception from the simulation, on a worker thread.</param>
    /// <param name="workers">How many studies to analyze at once.</param>
    public SimulationRunner(Action<SimulationState> report, Action<Exception> failed, int workers)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(failed);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workers);
        (_report, _failed, _workers) = (report, failed, workers);
    }

    /// <summary>Starts a simulation. It replaces one that still runs.</summary>
    /// <param name="inputs">Inputs for a posterior probability without problems.</param>
    public void Start(StudyInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        Discard();
        var source = new CancellationTokenSource();
        lock (_lock)
        {
            _current = source;
        }

        _ = RunAsync(inputs, source).ContinueWith(task => _failed(task.Exception!.InnerException!), CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    /// <summary>Stops the simulation and reports the sizes that have finished.</summary>
    public void Stop()
    {
        lock (_lock)
        {
            _current?.Cancel();
        }
    }

    /// <summary>Stops the simulation and reports nothing more about it, because its inputs no longer hold.</summary>
    public void Discard()
    {
        lock (_lock)
        {
            _current?.Cancel();
            _current?.Dispose();
            _current = null;
        }
    }

    /// <inheritdoc/>
    public void Dispose() => Discard();

    private async Task RunAsync(StudyInputs inputs, CancellationTokenSource source)
    {
        try
        {
            Report(await SimulationRun.RunAsync(inputs, Report, _workers, source.Token).ConfigureAwait(false));
        }
        finally
        {
            lock (_lock)
            {
                if (_current == source)
                {
                    // Nothing is left to cancel. A later Stop or Discard must not touch this source.
                    _current = null;
                    source.Dispose();
                }
            }
        }

        void Report(SimulationState state)
        {
            bool isCurrent;
            lock (_lock)
            {
                isCurrent = _current == source;
            }

            if (isCurrent)
            {
                _report(state);
            }
        }
    }
}
