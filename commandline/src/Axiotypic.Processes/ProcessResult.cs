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
    /// The program's exit code. It is -1 in the exception for a program that had to be stopped and could not be.
    /// </summary>
    public int ExitCode { get; }

    /// <summary>
    /// Whether the program, or something that it had started, had to be stopped and was still running after
    /// <see cref="ProcessCommand.StopTimeout"/>. It is also <see langword="true"/> after each stop on Windows that could not
    /// use a job, because nothing then shows whether all of it has ended.
    /// </summary>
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
    /// </remarks>
    public bool IsOutputIncomplete { get; init; }

    /// <summary>Throws unless the exit code is 0.</summary>
    /// <exception cref="ProcessFailedException">The exit code is not 0. The message has the program, the exit code and what
    /// the program wrote to standard error. It never has the arguments, which can hold a secret.</exception>
    public void EnsureSuccess()
    {
        if (ExitCode is not 0)
        {
            throw new ProcessFailedException(this);
        }
    }

    internal virtual string ReadError() => "";
}
