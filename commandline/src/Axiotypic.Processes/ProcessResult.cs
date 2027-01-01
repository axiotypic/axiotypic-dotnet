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
    /// Whether the program, or something that it had started, may still be running although the run had to stop it. It was
    /// running after <see cref="ProcessCommand.StopTimeout"/>, or the system refused to stop it. This is also
    /// <see langword="true"/> if nothing shows whether all of it has ended. That is so on Windows if the run could not use a
    /// job. It is also so on Linux if this program had too many files open to look, or if the machine was so busy that
    /// something could not be stopped within 10 seconds and may have started another program.
    /// </summary>
    /// <remarks>
    /// On Linux and macOS, a run in the terminal does not see a program whose parent had already ended. Any other run sees one
    /// unless it has moved to another session and no longer holds the output open.
    /// </remarks>
    public bool IsStopIncomplete { get; init; }

    /// <summary>
    /// Whether the result may lack some of the output. After a timeout or a cancellation, this happens when
    /// <see cref="ProcessCommand.OnLine"/> or <see cref="ProcessCommand.Redact"/> is still busy after
    /// <see cref="ProcessCommand.StopTimeout"/>, or something that is still running holds the output open. It is also
    /// <see langword="true"/> in a <see cref="ProcessStopException"/>.
    /// </summary>
    /// <remarks>
    /// The exit code can still be 0, because the program had ended by itself before the run was stopped. This is then also
    /// <see langword="true"/> if the run stopped something that the program had left behind, which could have written more.
    /// <see cref="IProcessRunner.RunForEachLineAsync"/> keeps no output. There, this says whether its function may have missed
    /// some, and it can be <see langword="true"/> only in the result of an exception.
    /// </remarks>
    public bool IsOutputIncomplete { get; init; }

    /// <summary>Throws unless the exit code is 0.</summary>
    /// <exception cref="ProcessFailedException">The exit code is not 0. The message names the program, the exit code and
    /// any captured standard error. The output can repeat arguments or secrets. Only a run that reads lines can apply
    /// <see cref="ProcessCommand.Redact"/>. A byte result includes the decoded error stream in the message. A run that keeps
    /// no output has no standard error to include.</exception>
    public void EnsureSuccess()
    {
        if (ExitCode is not 0)
        {
            throw new ProcessFailedException(this);
        }
    }

    internal virtual string ReadError() => "";
}
