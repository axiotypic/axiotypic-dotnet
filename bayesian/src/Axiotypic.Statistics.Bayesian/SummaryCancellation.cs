// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

internal enum SummaryPhase
{
    Setup,
    Quantity,
    Chains,
    PrepareRanks,
    SortRanks,
    LowerTail,
    UpperTail,
    Scores,
    Bulk,
    Fold,
    Folded,
    Moments,
    Interval,
    SortInterval,
    ScanInterval,
}

// Each table owns its checks. A test can request a stop when a phase starts without racing a timer or another call.
internal readonly struct SummaryCancellation(CancellationToken token, Action<SummaryPhase>? started = null)
{
    internal void Check() => token.ThrowIfCancellationRequested();

    internal void Start(SummaryPhase phase)
    {
        Check();
        started?.Invoke(phase);
    }
}
