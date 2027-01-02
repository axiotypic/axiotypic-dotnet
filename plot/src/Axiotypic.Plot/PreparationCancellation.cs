// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.ExceptionServices;

namespace Axiotypic.Plot;

/// <summary>Stops preparation when the caller cancels. The default value never stops it.</summary>
/// <remarks>Do not keep one in a prepared figure. A later cancellation must not reach a figure that is complete.</remarks>
/// <param name="token">The caller's token.</param>
/// <param name="onCheck">Runs before each check, so that a test can cancel at a known one.</param>
internal readonly struct PreparationCancellation(CancellationToken token, Action? onCheck = null)
{
    /// <summary>Checks the token. Call this for each row, because a sparse check could fall only on rows that a scan skips.</summary>
    /// <exception cref="OperationCanceledException">The token requests cancellation.</exception>
    public void Check()
    {
        onCheck?.Invoke();
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Sorts as <see cref="Array.Sort{T}(T[], Comparison{T})"/> does, and lets a cancellation out as it was thrown.</summary>
    /// <param name="rows">The rows to sort.</param>
    /// <param name="comparison">
    /// Compares two rows and calls <see cref="Check"/> first. A check around it would need a second delegate call for each
    /// comparison, which is slow.
    /// </param>
    /// <exception cref="OperationCanceledException">The comparison found a cancellation.</exception>
    public static void Sort(int[] rows, Comparison<int> comparison)
    {
        try
        {
            Array.Sort(rows, comparison);
        }
        catch (InvalidOperationException error) when (error.InnerException is OperationCanceledException canceled)
        {
            // Array.Sort wraps exceptions from its comparison.
            ExceptionDispatchInfo.Throw(canceled);
        }
    }
}
