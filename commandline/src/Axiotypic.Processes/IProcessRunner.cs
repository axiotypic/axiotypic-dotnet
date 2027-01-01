// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes;

/// <summary>Finds and runs other programs. A test can put its own in place of <see cref="ProcessRunner"/>.</summary>
public interface IProcessRunner
{
    /// <summary>Finds a candidate file without starting it. Startup can still fail.</summary>
    /// <param name="program">A name to look for in <c>PATH</c>, or a full path.</param>
    /// <returns>The program's full path, or <see langword="null"/> if there is none.</returns>
    /// <exception cref="ArgumentException"><paramref name="program"/> is blank, contains a null character or is a relative path.</exception>
    /// <exception cref="ProcessStartException">The program is there, but Windows cannot start it without a shell, as with
    /// a batch file.</exception>
    string? Find(string program);

    /// <summary>Runs a program and reads what it writes as lines.</summary>
    /// <param name="command">What to run, and how.</param>
    /// <param name="cancellationToken">Requests a stop of the program and its descendants. See <see cref="ProcessResult.IsStopIncomplete"/>.</param>
    /// <returns>The exit code and the lines. A nonzero exit code is a result, not an exception.</returns>
    /// <remarks>
    /// If the program had already ended with the exit code 0 when a timeout or a cancellation stopped the run, the run returns
    /// a result that may lack some of the output. <see cref="ProcessResult.EnsureSuccess"/> checks only the exit code. Call
    /// <see cref="ProcessResult.EnsureCompleteOutput"/> too before you rely on the output. Neither checks
    /// <see cref="ProcessResult.IsStopIncomplete"/>.
    /// </remarks>
    /// <exception cref="ProgramNotFoundException">There is no such program.</exception>
    /// <exception cref="ProcessStartException">The program is there, but could not be started.</exception>
    /// <exception cref="ProcessTimeoutException">The run took longer than <see cref="ProcessCommand.Timeout"/>. The exception
    /// has the output so far.</exception>
    /// <exception cref="ProcessCanceledException">The run was canceled after the program had started. The exception has the
    /// output so far.</exception>
    /// <exception cref="ProcessStopException">Reading the output failed, or a function in the command threw, and something
    /// could not be stopped. If everything was stopped, the run throws the first exception itself.</exception>
    /// <exception cref="OperationCanceledException">The run was canceled before the program had started.</exception>
    Task<ProcessTextResult> RunAsync(ProcessCommand command, CancellationToken cancellationToken = default);

    /// <summary>Runs a program and reads what it writes as bytes.</summary>
    /// <param name="command">What to run, and how. It cannot have an <see cref="ProcessCommand.OnLine"/> or a
    /// <see cref="ProcessCommand.Redact"/>, which work on lines.</param>
    /// <param name="cancellationToken">Requests a stop of the program and its descendants. See <see cref="ProcessResult.IsStopIncomplete"/>.</param>
    /// <returns>The exit code and the bytes. A nonzero exit code is a result, not an exception.</returns>
    /// <inheritdoc cref="RunAsync" path="/remarks"/>
    /// <inheritdoc cref="RunAsync" path="/exception"/>
    /// <exception cref="ArgumentException"><paramref name="command"/> has a function that works on lines.</exception>
    Task<ProcessBytesResult> RunForBytesAsync(ProcessCommand command, CancellationToken cancellationToken = default);

    /// <summary>Runs a program that writes straight to the terminal, or to wherever this program's own output goes.</summary>
    /// <param name="command">What to run, and how. It cannot have an <see cref="ProcessCommand.OnLine"/> or a
    /// <see cref="ProcessCommand.Redact"/>, because nothing reads the output.</param>
    /// <param name="cancellationToken">Requests a stop of the program and its descendants. On Linux and macOS, it cannot reach a program
    /// whose parent has ended.</param>
    /// <returns>The exit code. The result has no output, so <see cref="ProcessResult.EnsureCompleteOutput"/> never throws for
    /// it.</returns>
    /// <exception cref="ProgramNotFoundException">There is no such program.</exception>
    /// <exception cref="ProcessStartException">The program is there, but could not be started.</exception>
    /// <exception cref="ProcessTimeoutException">The program ran for longer than
    /// <see cref="ProcessCommand.Timeout"/>.</exception>
    /// <exception cref="ProcessCanceledException">The run was canceled after the program had started.</exception>
    /// <exception cref="OperationCanceledException">The run was canceled before the program had started.</exception>
    /// <exception cref="ArgumentException"><paramref name="command"/> has a function that works on lines.</exception>
    Task<ProcessResult> RunInTerminalAsync(ProcessCommand command, CancellationToken cancellationToken = default);
}
