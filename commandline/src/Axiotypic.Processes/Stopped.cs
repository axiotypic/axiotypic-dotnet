// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes;

/// <summary>What to say of a run that was stopped. The program itself may have ended, and left something else running.</summary>
internal static class Stopped
{
    /// <summary>What to add if <see cref="ProcessResult.IsStopIncomplete"/> is <see langword="true"/>.</summary>
    public const string MayStillRun = "The program, or something that it started, could not be stopped and may still be running.";

    public static string Describe(ProcessResult result, string reason)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.IsStopIncomplete
            ? $"The run of {result.Program} {reason}. {MayStillRun}"
            : $"The run of {result.Program} {reason}, and was stopped.";
    }
}
