// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes;

/// <summary>Thrown by <see cref="ProcessResult.EnsureSuccess"/> for a program that ended with a nonzero exit code.</summary>
public sealed class ProcessFailedException : Exception
{
    /// <summary>Initializes an exception.</summary>
    /// <param name="result">How the program ended.</param>
    public ProcessFailedException(ProcessResult result)
        : base(Describe(result))
    {
        Result = result;
    }

    /// <summary>How the program ended, and what it wrote.</summary>
    public ProcessResult Result { get; }

    private static string Describe(ProcessResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var error = result.ReadError().Trim();
        return $"{result.Program} failed with exit code {result.ExitCode}{(error.Length is 0 ? "." : $": {error}")}";
    }
}
