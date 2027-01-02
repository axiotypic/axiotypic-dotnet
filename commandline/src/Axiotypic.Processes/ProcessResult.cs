// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes;

/// <summary>How a program ended.</summary>
public class ProcessResult
{
    /// <summary>Initializes a result. A test that stands in for <see cref="IProcessRunner"/> can make one.</summary>
    /// <param name="program">The program, as <see cref="ProcessCommand.Program"/> named it.</param>
    /// <param name="exitCode">The program's exit code.</param>
    public ProcessResult(string program, int exitCode)
    {
        ArgumentException.ThrowIfNullOrEmpty(program);
        Program = program;
        ExitCode = exitCode;
    }

    /// <summary>The program, as <see cref="ProcessCommand.Program"/> named it.</summary>
    public string Program { get; }

    /// <summary>
    /// The program's exit code. If the run killed the program, it is 137 on Linux and macOS and -1 on Windows. If the program
    /// ended when the run asked it to, it is the program's own code, or 143 if the program does not handle the request. It is
    /// -1 if the program had to be stopped and could not be.
    /// </summary>
    public int ExitCode { get; }

    /// <summary>
    /// Whether the exit code is 0. It does not say whether the result has all of the output, as
    /// <see cref="IsOutputComplete"/> does, or whether the run could stop everything, as <see cref="IsStopIncomplete"/> does.
    /// </summary>
    public bool IsSuccess => ExitCode is 0;

    /// <summary>
    /// Whether the program, or something that it had started, may still be running although the run had to stop it. It was
    /// running after <see cref="ProcessCommand.StopTimeout"/>, or the system refused to stop it. This is also
    /// <see langword="true"/> if nothing shows whether all of it has ended. That is so on Windows if the run could not use a
    /// job. It is also so on Linux if this program had too many files open to look, or if the machine was so busy that
    /// something could not be stopped within 10 seconds and may have started another program.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see langword="false"/> does not show that nothing is running. A run that ends by itself stops nothing and does not look.
    /// The program can have left another one running that writes its output elsewhere.
    /// </para>
    /// <para>
    /// On Linux and macOS, a run in the terminal does not see a program whose parent had already ended. Any other run sees one
    /// unless it has moved to another session and no longer holds the output open.
    /// </para>
    /// </remarks>
    public bool IsStopIncomplete { get; init; }

    /// <summary>
    /// Whether the result may lack some of the output, or <see cref="ProcessCommand.OnLineAsync"/> may have missed some. After
    /// a timeout or a cancellation, this happens when a function of the command is still busy after
    /// <see cref="ProcessCommand.StopTimeout"/>, when <see cref="ProcessCommand.OnLineAsync"/> gave up, or when something that
    /// is still running holds the output open. It is also <see langword="true"/> in a <see cref="ProcessStopException"/>.
    /// </summary>
    /// <remarks>
    /// The exit code can still be 0, because the program had ended by itself before the run was stopped. This is then also
    /// <see langword="true"/> if the run stopped something that the program had left behind, which could have written more.
    /// <see cref="IProcessRunner.RunForEachLineAsync"/> keeps no output. There, this says whether its function may have missed
    /// some, and it can be <see langword="true"/> only in the result of an exception.
    /// </remarks>
    public bool IsOutputIncomplete { get; init; }

    /// <summary>
    /// Whether the result has all of the output that the run captured, and any <see cref="ProcessCommand.OnLineAsync"/> dealt
    /// with each line of it. It is the opposite of <see cref="IsOutputIncomplete"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A program that failed or was stopped may have had more to write, even if the result has all that it wrote. So the
    /// result in a <see cref="ProcessTimeoutException"/> or a <see cref="ProcessCanceledException"/> can have complete output
    /// that is only part of an answer. This is so even if the exit code is 0, because a program can end with 0 after the run
    /// asks it to end.
    /// </para>
    /// <para>
    /// <see cref="IProcessRunner.RunInTerminalAsync"/> captures nothing, so its result lacks nothing and this is
    /// <see langword="true"/>. It does not say what reached the terminal. It is also <see langword="true"/> for every result
    /// that <see cref="IProcessRunner.RunForEachLineAsync"/> returns, because that run throws if its function missed a line.
    /// </para>
    /// </remarks>
    public bool IsOutputComplete => !IsOutputIncomplete;

    /// <summary>Throws unless the exit code is 0. It checks nothing else.</summary>
    /// <remarks>
    /// A run with a timeout or a cancellation can return the exit code 0 and only part of the output. Call
    /// <see cref="EnsureCompleteOutput"/> too before you rely on the output. Check <see cref="IsStopIncomplete"/> to learn
    /// whether the run could not confirm that it stopped everything.
    /// </remarks>
    /// <exception cref="ProcessFailedException">The exit code is not 0. The message names the program, the exit code and
    /// any captured standard error. The output can repeat arguments or secrets. Only a run that reads lines can apply
    /// <see cref="ProcessCommand.Redact"/>. A byte result includes the decoded error stream in the message. A run that keeps
    /// no output has no standard error to include.</exception>
    public void EnsureSuccess()
    {
        if (!IsSuccess)
        {
            throw new ProcessFailedException(this);
        }
    }

    /// <summary>
    /// Throws if the result may lack some of the output, or <see cref="ProcessCommand.OnLineAsync"/> may have missed some. It
    /// checks nothing else.
    /// </summary>
    /// <remarks>
    /// Call <see cref="EnsureSuccess"/> first, because a program that failed may not have written all of its answer. This never
    /// throws for a result of <see cref="ProcessRunner.RunInTerminalAsync"/>, which captures nothing, or for one that
    /// <see cref="ProcessRunner.RunForEachLineAsync"/> returns. It does not check <see cref="IsStopIncomplete"/>.
    /// </remarks>
    /// <exception cref="ProcessOutputIncompleteException"><see cref="IsOutputIncomplete"/> is <see langword="true"/>. The
    /// exception has this result, with the output so far. The message does not include any output.</exception>
    public void EnsureCompleteOutput()
    {
        if (IsOutputIncomplete)
        {
            throw new ProcessOutputIncompleteException(this);
        }
    }

    internal virtual string ReadError() => "";
}
