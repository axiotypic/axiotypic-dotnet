// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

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

    /// <summary>Runs a program and keeps what it writes as lines.</summary>
    /// <param name="command">What to run, and how.</param>
    /// <param name="cancellationToken">Requests a stop of the program and its descendants. See <see cref="ProcessResult.IsStopIncomplete"/>.</param>
    /// <returns>The exit code and the lines. A nonzero exit code is a result, not an exception. The result holds every line,
    /// even if <see cref="ProcessCommand.OnLine"/> or <see cref="ProcessCommand.OnLineAsync"/> has dealt with it. If the output
    /// may not fit in memory, use <see cref="RunForEachLineAsync"/>.</returns>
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
    /// <exception cref="ArgumentException"><paramref name="command"/> has both an <see cref="ProcessCommand.OnLine"/> and an
    /// <see cref="ProcessCommand.OnLineAsync"/>.</exception>
    Task<ProcessTextResult> RunAsync(ProcessCommand command, CancellationToken cancellationToken = default);

    /// <summary>Runs a program and passes each line that it writes to a function, without keeping any.</summary>
    /// <remarks>
    /// <para>
    /// The run waits for each call to finish before it makes the next, whichever stream the line is from. Lines from one
    /// stream keep their order. Two lines from different streams can swap places. Calls can come on any thread. If the delegate
    /// combines several functions, the run calls each in order and waits for it before it calls the next.
    /// </para>
    /// <para>
    /// If the function is slow, the run stops reading, and the program has to wait once the operating system holds no more of
    /// its output. That time counts toward <see cref="ProcessCommand.Timeout"/>. The run itself holds at most one line from
    /// each stream, and less than 150 KB of buffers for each. A line can have up to 16,777,216 characters. If
    /// one is longer, the run does not pass it on, stops the program and throws an <see cref="InvalidDataException"/>. It does
    /// not wait for the end of the line.
    /// </para>
    /// <para>
    /// After a timeout or a cancellation, the function still gets lines until <see cref="ProcessCommand.GracePeriod"/> is over,
    /// or until <see cref="ProcessCommand.StopTimeout"/> after the program was stopped if that is sooner. The token that it
    /// got is then canceled, and it gets no more. If it then throws an <see cref="OperationCanceledException"/>, or throws one
    /// with <paramref name="cancellationToken"/> before that, the run throws its usual exception for the timeout or the
    /// cancellation. If the other stream cannot be read, the token is canceled at once. A run that ends by itself does not cancel it.
    /// </para>
    /// <para>
    /// A function that returns has dealt with its line. If it gives up on a line, let the
    /// <see cref="OperationCanceledException"/> reach the run. Otherwise the run cannot tell that the last line was missed.
    /// </para>
    /// <para>
    /// If the function throws anything else, the run stops the program and what it started, and then throws that exception.
    /// This includes an <see cref="OperationCanceledException"/> with a token that combines <paramref name="cancellationToken"/>
    /// with another, because the run cannot tell why that one was canceled.
    /// </para>
    /// <para>
    /// A function that is still busy <see cref="ProcessCommand.StopTimeout"/> after its token was canceled can outlive the run.
    /// It gets no other line.
    /// </para>
    /// <para>
    /// An implementation that does not have this method throws a <see cref="NotSupportedException"/>. <see cref="ProcessRunner"/>
    /// has it.
    /// </para>
    /// </remarks>
    /// <param name="command">What to run, and how. <see cref="ProcessCommand.Redact"/> gets each line first. The command cannot
    /// have an <see cref="ProcessCommand.OnLine"/> or an <see cref="ProcessCommand.OnLineAsync"/>.</param>
    /// <param name="onLine">Gets each line, and a token that says when to give up. See the remarks.</param>
    /// <param name="cancellationToken">Requests a stop of the program and its descendants. See <see cref="ProcessResult.IsStopIncomplete"/>.</param>
    /// <returns>The exit code, once <paramref name="onLine"/> has dealt with every line. A nonzero exit code is a result, not an
    /// exception. The result has none of the output, and <see cref="ProcessResult.EnsureCompleteOutput"/> never throws for it.</returns>
    /// <exception cref="ProgramNotFoundException">There is no such program.</exception>
    /// <exception cref="ProcessStartException">The program is there, but could not be started.</exception>
    /// <exception cref="ProcessTimeoutException">The run took longer than <see cref="ProcessCommand.Timeout"/>. If lines are
    /// missing, this is thrown even if the program had ended with 0.</exception>
    /// <exception cref="ProcessCanceledException">The run was canceled after the program had started. If lines are missing,
    /// this is thrown even if the program had ended with 0.</exception>
    /// <exception cref="InvalidDataException">The program wrote a line that is too long.</exception>
    /// <exception cref="ProcessStopException">Reading the output failed, or a function threw, and something could not be
    /// stopped. If everything was stopped, the run throws the first exception itself.</exception>
    /// <exception cref="OperationCanceledException">The run was canceled before the program had started.</exception>
    /// <exception cref="ArgumentException"><paramref name="command"/> has an <see cref="ProcessCommand.OnLine"/> or an
    /// <see cref="ProcessCommand.OnLineAsync"/>.</exception>
    /// <exception cref="NotSupportedException">This implementation does not have the method.</exception>
    Task<ProcessResult> RunForEachLineAsync(
        ProcessCommand command, Func<ProcessOutputLine, CancellationToken, ValueTask> onLine, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException($"{GetType().Name} does not implement {nameof(RunForEachLineAsync)}.");

    /// <summary>Runs a program and reads what it writes as bytes.</summary>
    /// <param name="command">What to run, and how. It cannot have an <see cref="ProcessCommand.OnLine"/>, an
    /// <see cref="ProcessCommand.OnLineAsync"/> or a <see cref="ProcessCommand.Redact"/>, which work on lines.</param>
    /// <param name="cancellationToken">Requests a stop of the program and its descendants. See <see cref="ProcessResult.IsStopIncomplete"/>.</param>
    /// <returns>The exit code and the bytes. A nonzero exit code is a result, not an exception.</returns>
    /// <inheritdoc cref="RunAsync" path="/remarks"/>
    /// <inheritdoc cref="RunAsync" path="/exception[not(@cref='T:System.ArgumentException')]"/>
    /// <exception cref="ArgumentException"><paramref name="command"/> has a function that works on lines.</exception>
    Task<ProcessBytesResult> RunForBytesAsync(ProcessCommand command, CancellationToken cancellationToken = default);

    /// <summary>Runs a program that writes straight to the terminal, or to wherever this program's own output goes.</summary>
    /// <param name="command">What to run, and how. It cannot have an <see cref="ProcessCommand.OnLine"/>, an
    /// <see cref="ProcessCommand.OnLineAsync"/> or a <see cref="ProcessCommand.Redact"/>, because nothing reads the
    /// output.</param>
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
