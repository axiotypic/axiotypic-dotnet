// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A snapshot of one refit's progress. Event order does not change the final report order.</summary>
public sealed class RefitProgress
{
    internal RefitProgress(RefitJob attempt, RefitStatus status, int completed, int scheduled) =>
        (Unit, Seed, Status, Completed, Scheduled) = (attempt.Key, attempt.Options.Seed, status, completed, scheduled);

    /// <summary>Gets the original unit key, the cross-validation fold key or the exclusive forecast cutoff.</summary>
    public int Unit { get; }
    /// <summary>Gets the assigned fit seed.</summary>
    public ulong Seed { get; }
    /// <summary>Gets the current stage or outcome of this unit.</summary>
    public RefitStatus Status { get; }
    /// <summary>Gets the number of finished attempts, including failures and interruptions.</summary>
    public int Completed { get; }
    /// <summary>Gets the number of refits scheduled before starting.</summary>
    public int Scheduled { get; }
}
