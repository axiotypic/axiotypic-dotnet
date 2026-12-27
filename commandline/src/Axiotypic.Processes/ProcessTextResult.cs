// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Processes;

/// <summary>How a program ended, and the lines that it wrote.</summary>
public sealed class ProcessTextResult : ProcessResult
{
    /// <summary>Initializes a result. A test that stands in for <see cref="IProcessRunner"/> can make one.</summary>
    /// <param name="program">The program, as <see cref="ProcessCommand.Program"/> named it.</param>
    /// <param name="exitCode">The program's exit code.</param>
    /// <param name="lines">The lines that the program wrote. The result copies the sequence.</param>
    public ProcessTextResult(string program, int exitCode, IEnumerable<ProcessOutputLine> lines)
        : base(program, exitCode)
    {
        ArgumentNullException.ThrowIfNull(lines);
        Lines = [.. lines];
    }

    /// <summary>
    /// The lines of standard output and standard error, in the order in which they were read. Each says which one it is
    /// from.
    /// </summary>
    /// <remarks>The order is exact within each stream. Two lines from different streams can swap places.</remarks>
    public IReadOnlyList<ProcessOutputLine> Lines { get; }

    /// <summary>The lines of standard output, with a line feed between each two.</summary>
    public string StandardOutput => field ??= Join(isError: false);

    /// <summary>The lines of standard error, with a line feed between each two.</summary>
    public string StandardError => field ??= Join(isError: true);

    internal override string ReadError() => StandardError;

    private string Join(bool isError) => string.Join('\n', Lines.Where(line => line.StandardError == isError).Select(line => line.Content));
}
