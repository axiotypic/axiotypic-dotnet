// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Stops equality and hashing before collections that are nested too deeply use up the stack.
/// </summary>
internal static class NestingGuard
{
    /// <summary>
    /// Throws <see cref="InsufficientExecutionStackException"/> if little of the stack is left. A caller can catch that,
    /// but a stack overflow ends the process.
    /// </summary>
    /// <param name="count">The number of items that the caller is about to compare or hash.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EnsureStack<TItem>(int count)
    {
        // An item without references cannot hold another collection, and then the compiled code has no check at all.
        if (RuntimeHelpers.IsReferenceOrContainsReferences<TItem>() && count != 0)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
        }
    }
}
