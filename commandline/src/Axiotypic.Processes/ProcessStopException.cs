// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes;

/// <summary>
/// Thrown when an exception ended a run, and the program, or something that it started, could not be stopped. The
/// exception that ended the run is the <see cref="Exception.InnerException"/>.
/// </summary>
/// <remarks>
/// The exception is most often from <see cref="ProcessCommand.OnLine"/>, <see cref="ProcessCommand.OnLineAsync"/> or
/// <see cref="ProcessCommand.Redact"/>. If everything was stopped, the run throws that exception itself. A timeout and a cancellation have exceptions of their own,
/// which also say whether everything was stopped.
/// </remarks>
public sealed class ProcessStopException : Exception
{
    /// <summary>Initializes an exception.</summary>
    /// <param name="result">The output so far, and whether everything was stopped.</param>
    /// <param name="innerException">What ended the run.</param>
    public ProcessStopException(ProcessResult result, Exception innerException)
        : base(Stopped.Describe(result, "had to be stopped, because an exception was thrown while its output was read"), innerException)
    {
        ArgumentNullException.ThrowIfNull(innerException);
        Result = result;
    }

    /// <summary>
    /// The output so far, and whether everything was stopped. It has the type that the run would have returned, such as
    /// <see cref="ProcessTextResult"/>.
    /// </summary>
    public ProcessResult Result { get; }
}
