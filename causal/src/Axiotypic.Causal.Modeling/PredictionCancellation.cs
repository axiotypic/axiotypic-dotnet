// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

internal enum PredictionStep { TreatedPredictor, ControlPredictor, Difference, StandardError, Interval }

// Tests observe each check to request cancellation at a known row without racing a timer.
internal readonly struct PredictionCancellation(CancellationToken token, Action<PredictionStep, int>? observe = null)
{
    // The regression solver also checks every 256 rows. Keep this a power of two.
    internal const int BlockSize = 256;

    internal CancellationToken Token => token;

    internal void Check(PredictionStep step) => CheckRow(step, 0);

    internal void CheckRow(PredictionStep step, int row)
    {
        if ((row & (BlockSize - 1)) == 0)
        {
            observe?.Invoke(step, row);
            token.ThrowIfCancellationRequested();
        }
    }
}
