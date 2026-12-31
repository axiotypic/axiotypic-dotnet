// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes;

/// <summary>Thrown when there is no such program.</summary>
public sealed class ProgramNotFoundException : ProcessStartException
{
    /// <summary>Initializes an exception.</summary>
    /// <param name="program">The program, as <see cref="ProcessCommand.Program"/> named it.</param>
    /// <exception cref="ArgumentException">The program is empty.</exception>
    public ProgramNotFoundException(string program)
        : base(program, Describe(program))
    {
    }

    private static string Describe(string program)
    {
        ArgumentException.ThrowIfNullOrEmpty(program);
        return Path.IsPathFullyQualified(program) ? $"'{program}' does not exist." : $"'{program}' was not found in PATH.";
    }
}
