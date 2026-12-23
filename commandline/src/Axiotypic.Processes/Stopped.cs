// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes;

/// <summary>What to say of a program that had to be stopped.</summary>
internal static class Stopped
{
    public static string Describe(ProcessResult result, string reason)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.IsStopIncomplete
            ? $"{result.Program} {reason}. It, or something that it started, could not be stopped and may still be running."
            : $"{result.Program} {reason}, and was stopped.";
    }
}
