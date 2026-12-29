// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

// Tests can request cancellation at a particular visit without relying on the speed of a worker.
internal enum OutcomeStep
{
    CheckOutcome,
    FindFirstRow,
    CheckGroup,
    CountUnits,
    StartBlock,
    PlaceUnit,
    ShuffleBlock,
    Swap,
    ExpandRow,
}

internal readonly struct OutcomeCancellation(Action<OutcomeStep>? observe, CancellationToken token)
{
    internal void Check() => token.ThrowIfCancellationRequested();

    internal void Check(int index)
    {
        if ((index & 255) == 0)
        {
            Check();
        }
    }

    internal void Visit(OutcomeStep step, int index)
    {
        Check(index);
        observe?.Invoke(step);
    }
}
