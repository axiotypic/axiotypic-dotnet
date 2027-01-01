// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

/// <summary>
/// Does slow work away from the UI thread, one piece at a time. While one piece runs, only the newest request waits. A person who
/// drags a slider then sees results as fast as the computer makes them, and the last result is always for the last value.
/// </summary>
/// <typeparam name="TRequest">What the work needs.</typeparam>
/// <typeparam name="TResult">What the work gives.</typeparam>
public sealed class LatestWork<TRequest, TResult> : IDisposable
{
    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _source = new();
    private readonly CancellationToken _stopped;
    private readonly Func<TRequest, CancellationToken, TResult> _work;
    private readonly Action<TResult> _succeeded;
    private readonly Action<Exception> _failed;
    private (TRequest Request, bool IsWaiting) _next;
    private bool _isRunning;

    /// <summary>Creates the worker. It is idle until the first request.</summary>
    /// <param name="work">The work.</param>
    /// <param name="succeeded">Receives each result, on a worker thread.</param>
    /// <param name="failed">Receives an exception from the work, on a worker thread.</param>
    public LatestWork(Func<TRequest, CancellationToken, TResult> work, Action<TResult> succeeded, Action<Exception> failed)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(succeeded);
        ArgumentNullException.ThrowIfNull(failed);
        (_work, _succeeded, _failed) = (work, succeeded, failed);
        _stopped = _source.Token;
    }

    /// <summary>Asks for a result. It replaces a request that still waits.</summary>
    /// <param name="request">What the work needs.</param>
    public void Request(TRequest request)
    {
        lock (_lock)
        {
            _next = (request, true);
            if (_isRunning || _stopped.IsCancellationRequested)
            {
                return;
            }

            _isRunning = true;
        }

        _ = Task.Run(Run).ContinueWith(
            task =>
            {
                lock (_lock)
                {
                    _isRunning = false;
                }

                _failed(task.Exception!.InnerException!);
            },
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    /// <summary>Stops the work. No result arrives after it, except one that is already on its way.</summary>
    public void Dispose()
    {
        if (!_stopped.IsCancellationRequested)
        {
            _source.Cancel();
            _source.Dispose();
        }
    }

    private void Run()
    {
        while (TryTake(out var request))
        {
            TResult result;
            try
            {
                result = _work(request, _stopped);
            }
            catch (OperationCanceledException) when (_stopped.IsCancellationRequested)
            {
                return;
            }

            if (_stopped.IsCancellationRequested)
            {
                return;
            }

            _succeeded(result);
        }
    }

    private bool TryTake(out TRequest request)
    {
        lock (_lock)
        {
            (request, _isRunning) = _next;
            _next = default;
            return _isRunning;
        }
    }
}
