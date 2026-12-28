// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>A snapshot of one refit's progress. The final report follows score order regardless of event order.</summary>
public sealed class RefitProgress
{
    internal RefitProgress(RefitAttempt attempt, RefitStatus status, int completed, int scheduled) =>
        (Unit, Seed, Status, Completed, Scheduled) = (attempt.Original.Unit, attempt.Options.Seed, status, completed, scheduled);

    /// <summary>Gets the original row number or group key.</summary>
    public int Unit { get; }
    /// <summary>Gets the assigned fit seed.</summary>
    public ulong Seed { get; }
    /// <summary>Gets the current stage or outcome of this unit.</summary>
    public RefitStatus Status { get; }
    /// <summary>Gets the number of finished attempts, including failures and interruptions.</summary>
    public int Completed { get; }
    /// <summary>Gets the number of warned units scheduled before starting.</summary>
    public int Scheduled { get; }
}
