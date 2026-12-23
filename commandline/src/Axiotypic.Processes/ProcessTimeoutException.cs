// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes;

/// <summary>Thrown when a run took longer than <see cref="ProcessCommand.Timeout"/> and had to be stopped.</summary>
public sealed class ProcessTimeoutException : TimeoutException
{
    /// <summary>Initializes an exception.</summary>
    /// <param name="result">The output so far, and whether everything was stopped.</param>
    /// <param name="timeout">How long the run could take.</param>
    public ProcessTimeoutException(ProcessResult result, TimeSpan timeout)
        : base(Stopped.Describe(result, $"did not end within {timeout:c}"))
    {
        Result = result;
        Timeout = timeout;
    }

    /// <summary>
    /// The output so far, and whether everything was stopped. It has the type that the run would have returned, such as
    /// <see cref="ProcessTextResult"/>.
    /// </summary>
    public ProcessResult Result { get; }

    /// <summary>How long the run could take.</summary>
    public TimeSpan Timeout { get; }
}
