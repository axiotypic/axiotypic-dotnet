// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes;

/// <summary>Thrown when a program could not be started.</summary>
/// <remarks>The message names the program and never has its arguments, which can hold a secret.</remarks>
public class ProcessStartException : Exception
{
    /// <summary>Initializes an exception.</summary>
    /// <param name="program">The program, as <see cref="ProcessCommand.Program"/> named it.</param>
    /// <param name="message">Why it could not be started.</param>
    /// <param name="innerException">The cause, if there is one.</param>
    /// <exception cref="ArgumentException">The program is empty.</exception>
    public ProcessStartException(string program, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        ArgumentException.ThrowIfNullOrEmpty(program);
        Program = program;
    }

    /// <summary>The program, as <see cref="ProcessCommand.Program"/> named it.</summary>
    public string Program { get; }
}
