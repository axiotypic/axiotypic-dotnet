// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes;

/// <summary>Thrown by <see cref="ProcessResult.EnsureCompleteOutput"/> for a result that may lack some of the output.</summary>
public sealed class ProcessOutputIncompleteException : Exception
{
    /// <summary>Initializes an exception.</summary>
    /// <param name="result">How the program ended, and the output so far.</param>
    public ProcessOutputIncompleteException(ProcessResult result)
        : base(Describe(result))
    {
        Result = result;
    }

    /// <summary>
    /// How the program ended, and the output so far. This is the instance that was checked, so it has the type that the run
    /// returned, such as <see cref="ProcessTextResult"/>.
    /// </summary>
    public ProcessResult Result { get; }

    private static string Describe(ProcessResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var description = $"The output of {result.Program} may be incomplete, because the run was stopped.";
        return result.IsStopIncomplete ? $"{description} {Stopped.MayStillRun}" : description;
    }
}
