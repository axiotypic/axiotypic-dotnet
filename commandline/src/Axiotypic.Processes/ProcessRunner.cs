// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Processes;

/// <summary>Finds, runs and stops other programs.</summary>
/// <remarks>
/// <para>
/// A run that captures output puts the program apart from the terminal, so Ctrl+C reaches this program alone. Cancel the
/// run to stop the program. The run then asks the program to end, where the system allows that, and kills it after
/// <see cref="ProcessCommand.GracePeriod"/>.
/// </para>
/// <para>
/// Such a run ends when the program has ended and nothing holds its output open. A program that leaves another behind to
/// write to the same output keeps the run going, until that one ends too or the run is stopped.
/// </para>
/// <para>The runner has no state, so any number of runs can go on at the same time.</para>
/// </remarks>
public sealed class ProcessRunner : IProcessRunner
{
    /// <inheritdoc/>
    public string? Find(string program)
    {
        ProgramPath.Check(program, nameof(program));
        return FindInPath(program);
    }

    /// <inheritdoc/>
    public Task<ProcessTextResult> RunAsync(ProcessCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.RequireOneLineFunction();
        return command.OnLineAsync is { } onLineAsync
            ? RunAsync(command, new AwaitedLineCapture(command, onLineAsync, cancellationToken), cancellationToken)
            : RunAsync(command, new LineCapture(command), cancellationToken);
    }

    /// <inheritdoc/>
    public Task<ProcessResult> RunForEachLineAsync(
        ProcessCommand command, Func<ProcessOutputLine, CancellationToken, ValueTask> onLine, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(onLine);
        command.RequireNoOnLine();
        return RunAsync(command, new LineStream(command, onLine, cancellationToken), cancellationToken);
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

    internal static async Task<TResult> RunAsync<TResult>(ProcessCommand command, OutputCapture<TResult> capture, CancellationToken cancellationToken)
        where TResult : ProcessResult
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = FindInPath(command.Program) ?? throw new ProgramNotFoundException(command.Program);
        // Text that the encoding cannot write fails here, before there is a program to stop.
        var input = command.Encoding.GetBytes(command.Input ?? "");
        // The caller can cancel during the search or while the input is encoded.
        cancellationToken.ThrowIfCancellationRequested();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, capture.StopToken);
        using var finished = new CancellationTokenSource();
        using var program = RunningProgram.Start(path, command, capture.IsCaptured);
        limit.CancelAfter(command.Timeout);

        var (reading, readingEnd) = capture.StartReading(program.Process, finished.Token);
        _ = program.WriteInputAsync(input, finished.Token);
        await reading.WaitAsync(limit.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        // A program can close its output and run on. After a failure, nothing should wait for it.
        var isRead = reading.IsCompletedSuccessfully;
        if (isRead)
        {
            await program.WaitForEndAsync(limit.Token).ConfigureAwait(false);
        }

        // A function that used the token of the run can have given up just before the program ended.
        var isEnded = isRead && program.Process.HasExited && !capture.HasMissedLine;
        // The caller can also cancel while the program is being stopped for running too long.
        var isCanceled = cancellationToken.IsCancellationRequested;
        // The program can end between the limit and the lines above. What it started must be stopped all the same.
        var mustStop = !isEnded || limit.IsCancellationRequested;
        if (mustStop)
        {
            capture.BeginStop(command.GracePeriod);
        }

        var (isStopped, hadLeftOther, wasAsked) = !mustStop ? (true, false, false)
            : await StopAsync(program, reading, readingEnd, command.GracePeriod, command.StopTimeout, TimeProvider.System).ConfigureAwait(false);
        // If the program ended early, the function may hear only now that it must give up, or have heard it a moment ago. The
        // caller can close what the function uses once the run is over, so the function gets the same time to end.
        if (mustStop && !readingEnd.IsCompleted && capture.EndStop() is { } sinceTold && sinceTold < command.StopTimeout)
        {
            await readingEnd.WaitAsync(command.StopTimeout - sinceTold, CancellationToken.None).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        // The reading is canceled only below, so an exception is from a stream, the encoding or the caller's function.
        var isFailed = reading.IsFaulted || reading.IsCanceled;
        var exitCode = program.Process.HasExited ? program.Process.ExitCode : -1;
        // What a successful program left behind could have written more. For any other exit code, an exception says that the
        // run was stopped.
        var isOutputIncomplete = !reading.IsCompletedSuccessfully || capture.HasMissedLine || (exitCode is 0 && !isRead && hadLeftOther);
        // Without a stop, everything has been read, and what the caller started with the token of its function can go on.
        if (mustStop)
        {
            capture.Close();
        }

        // Nothing waits for the writing. Windows may not be able to cancel it, and something that the program left running
        // can hold the input open without reading it.
        await finished.CancelAsync().ConfigureAwait(false);
        var result = capture.CreateResult(exitCode, isStopIncomplete: !isStopped, isOutputIncomplete);
        if (isFailed)
        {
            try
            {
                await reading.ConfigureAwait(false);
            }
            catch (Exception exception) when (capture.IsGivenUp(exception))
            {
                // The timeout or the cancellation below is the reason.
            }
            catch (Exception exception) when (!isStopped)
            {
                throw new ProcessStopException(result, exception);
            }
        }

        // One that had already succeeded did its own work, so its caller must hear of that. A killed one never ends with 0, but
        // one that was asked to end can, whether or not it had done its work.
        return isEnded || (exitCode is 0 && !wasAsked && !(isOutputIncomplete && capture.MustBeComplete)) ? result
            : isCanceled ? throw new ProcessCanceledException(result, cancellationToken)
            : throw new ProcessTimeoutException(result, command.Timeout);
    }

    /// <summary>Asks everything to end, and kills what does not.</summary>
    /// <returns>
    /// Whether all of it has ended, whether a program that had ended by itself had left something running, and whether the
    /// program was asked to end while it was running.
    /// </returns>
    internal static async Task<(bool IsStopped, bool HadLeftOther, bool WasAsked)> StopAsync(
        RunningProgram program, Task reading, Task readingEnd, TimeSpan gracePeriod, TimeSpan timeout, TimeProvider clock)
    {
        // The output is still read, so the caller gets what a program writes while it cleans up. As with the kill below, a
        // caller that cancels does not wait for the search.
        var (wasAsked, hadLeftBefore) = await Task.Run(() => program.EndAsync(gracePeriod, clock)).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

        // On macOS, .NET looks through every process on the system for each one that it kills in a tree. That can take
        // seconds, so it does not count as time to end, and a caller that cancels does not wait for it. If the kill is over
        // before the await, yielding still keeps the search for what is left off the caller's thread.
        var (isInReach, hadLeftOther) = await Task.Run(program.Kill).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        using var limit = new CancellationTokenSource(timeout, clock);
        var isStopped = await program.HasStoppedAsync(limit.Token).ConfigureAwait(false) && isInReach;
        await readingEnd.WaitAsync(limit.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        // The end of the output shows that nothing holds it. A reading that failed does not get there, and one that goes on
        // may be waiting only for the caller's function. So ask the system.
        isStopped = isStopped && (reading.IsCompletedSuccessfully || await program.IsOutputReleasedAsync(limit.Token).ConfigureAwait(false));
        return (isStopped, hadLeftOther || hadLeftBefore, wasAsked);
    }

    private static string? FindInPath(string program) => ProgramPath.Find(program, Environment.GetEnvironmentVariable("PATH"));
}
