// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.ExceptionServices;

namespace Axiotypic.Processes;

/// <summary>Finds, runs and stops other programs.</summary>
/// <remarks>
/// <para>
/// A run that captures output puts the program apart from the terminal, so Ctrl+C reaches this program alone. Cancel the
/// run to stop the program.
/// </para>
/// <para>
/// A run ends when the program has ended and nothing holds its output open. A program that leaves another behind to write
/// to the same output keeps the run going, until that one ends too or the run is stopped.
/// </para>
/// <para>The runner has no state, so any number of runs can go on at the same time.</para>
/// </remarks>
public sealed class ProcessRunner : IProcessRunner
{
    /// <inheritdoc/>
    public string? Find(string program)
    {
        ProgramPath.Check(program, nameof(program));
        return ProgramPath.Find(program, Environment.GetEnvironmentVariable("PATH"));
    }

    /// <inheritdoc/>
    public Task<ProcessTextResult> RunAsync(ProcessCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return RunAsync(command, new LineCapture(command), cancellationToken);
    }

    /// <inheritdoc/>
    public Task<ProcessBytesResult> RunForBytesAsync(ProcessCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.RequireNoLineFunctions();
        return RunAsync(command, new ByteCapture(command), cancellationToken);
    }

    /// <inheritdoc/>
    public Task<ProcessResult> RunInTerminalAsync(ProcessCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.RequireNoLineFunctions();
        return RunAsync(command, new NoCapture(command), cancellationToken);
    }

    private async Task<TResult> RunAsync<TResult>(ProcessCommand command, OutputCapture<TResult> capture, CancellationToken cancellationToken)
        where TResult : ProcessResult
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = Find(command.Program) ?? throw new ProgramNotFoundException(command.Program);
        // Text that the encoding cannot write fails here, before there is a program to stop.
        var input = command.Encoding.GetBytes(command.Input ?? "");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var finished = new CancellationTokenSource();
        using var program = RunningProgram.Start(path, command, capture.IsCaptured);
        limit.CancelAfter(command.Timeout);

        // On another thread, so that a caller's function that never returns cannot hold up the stop.
        var reading = Task.Run(() => capture.ReadAsync(program.Process, finished.Token), CancellationToken.None);
        _ = program.WriteInputAsync(input, finished.Token);
        await ReadToEndAsync(reading, capture, limit.Token).ConfigureAwait(false);
        // A program can close its output and run on. After a failure, nothing should wait for it.
        var isRead = reading.IsCompletedSuccessfully && !capture.CallerFailure.IsCompleted;
        if (isRead)
        {
            await program.Process.WaitForExitAsync(limit.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        var isEnded = isRead && program.Process.HasExited;
        // The caller can also cancel while the program is being stopped for running too long.
        var isCanceled = cancellationToken.IsCancellationRequested;
        // The program can end between the limit and the lines above. What it started must be stopped all the same.
        var isStopped = (isEnded && !limit.IsCancellationRequested) || await StopAsync(program, reading, capture, command.StopTimeout).ConfigureAwait(false);

        // Before the reading is canceled below, only a broken stream can have failed it.
        var failure = capture.CallerFailure.IsCompleted ? await capture.CallerFailure.ConfigureAwait(false) : reading.Exception?.InnerException;
        var isOutputIncomplete = failure is { } || !reading.IsCompletedSuccessfully;
        capture.Close();
        // Nothing waits for the writing. Windows may not be able to cancel it, and something that the program left running
        // can hold the input open without reading it.
        await finished.CancelAsync().ConfigureAwait(false);
        var result = capture.CreateResult(program.Process.HasExited ? program.Process.ExitCode : -1, isStopIncomplete: !isStopped, isOutputIncomplete);
        if (failure is { })
        {
            if (!isStopped)
            {
                throw new ProcessStopException(result, failure);
            }

            // The same exception, with the stack trace that it had.
            ExceptionDispatchInfo.Throw(failure);
        }

        // One that had already succeeded did all of its work, so its caller must hear of that. A stopped one never ends
        // with 0.
        return isEnded || result.ExitCode is 0 ? result
            : isCanceled ? throw new ProcessCanceledException(result, cancellationToken)
            : throw new ProcessTimeoutException(result, command.Timeout);
    }

    /// <summary>Waits for the end of the output, a failure of the caller's function or the limit, whichever is first.</summary>
    private static async Task ReadToEndAsync<TResult>(Task reading, OutputCapture<TResult> capture, CancellationToken limit)
        where TResult : ProcessResult
    {
        Task first = Task.WhenAny(reading, capture.CallerFailure);
        await first.WaitAsync(limit).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    private static async Task<bool> StopAsync<TResult>(RunningProgram program, Task reading, OutputCapture<TResult> capture, TimeSpan timeout)
        where TResult : ProcessResult
    {
        using var limit = new CancellationTokenSource(timeout);
        var isStopped = await program.StopAsync(limit.Token).ConfigureAwait(false);
        await reading.WaitAsync(limit.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        // Something that is still running holds an output that stays open, unless the caller's function is what the
        // reading waits for.
        return isStopped && (reading.IsCompleted || capture.IsCallerBusy);
    }
}
