// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A snapshot of one refit's progress. Event order does not change the final report order.</summary>
/// <remarks>
/// <para>
/// <b>Delivery.</b> An attempt sends <see cref="RefitStatus.Running"/> before it builds its model. If the sampling checks
/// pass, it sends <see cref="RefitStatus.Scoring"/> or <see cref="RefitStatus.Estimating"/>. It then sends its outcome.
/// A forecast that reuses an earlier fit also sends Scoring. An attempt that never starts sends nothing.
/// </para>
/// <para>
/// <b>Threads.</b> The refit calls the callback on its own worker thread and waits for it to return. Calls never overlap,
/// so a slow callback holds up every worker that has something to report. Forecasts run on the calling thread. For the
/// other operations, the workers argument limits how many refits run at the same time. Each refit runs its chains on one
/// worker, whatever <see cref="NutsOptions.MaxDegreeOfParallelism"/> you set.
/// </para>
/// <para>
/// <b>Exceptions.</b> If the callback throws, the report keeps the exception in its ProgressFailure property and the
/// callback gets no more reports. The refits continue, and their results, statuses and counts do not change. To stop the
/// work, cancel the token instead. An <see cref="OperationCanceledException"/> that the callback throws after the caller
/// cancels that token is not a failure. An <see cref="OutOfMemoryException"/> ends the whole call.
/// </para>
/// <para>
/// <b>Partial reports.</b> After a cancellation the call returns a report. It keeps the finished attempts and marks the
/// others <see cref="RefitStatus.Canceled"/> or <see cref="RefitStatus.NotStarted"/>.
/// </para>
/// </remarks>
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
