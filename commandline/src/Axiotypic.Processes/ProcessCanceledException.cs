// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes;

/// <summary>Thrown when a run was canceled after its program had started, and the program was stopped.</summary>
public sealed class ProcessCanceledException : OperationCanceledException
{
    /// <summary>Initializes an exception.</summary>
    /// <param name="result">The output so far, and whether everything was stopped.</param>
    /// <param name="cancellationToken">The token that canceled the run.</param>
    public ProcessCanceledException(ProcessResult result, CancellationToken cancellationToken)
        : base(Stopped.Describe(result, "was canceled"), cancellationToken)
    {
        Result = result;
    }

    /// <summary>
    /// The output so far, and whether everything was stopped. It has the type that the run would have returned, such as
    /// <see cref="ProcessTextResult"/>.
    /// </summary>
    public ProcessResult Result { get; }
}
