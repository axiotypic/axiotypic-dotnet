// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Testing;

/// <summary>Starts a measurement for a test that asserts that code allocates nothing.</summary>
internal static class AllocationCounter
{
    /// <summary>
    /// Returns <see cref="GC.GetAllocatedBytesForCurrentThread"/> at a point from which a garbage collection cannot
    /// change it. Subtract the result from a later call to that method on the same thread.
    /// </summary>
    /// <remarks>
    /// The runtime gives each thread a block of about 8 KB to allocate from. It counts the whole block, and the method
    /// subtracts the part that is still unused. When a background collection finishes marking, it takes the block away
    /// without correcting the count (void_allocation in the runtime's gc/allocation.cpp), so the unused part then looks
    /// allocated. Any test that runs in parallel can cause such a collection. A generation 0 collection takes the block
    /// away and does correct the count. The thread then has no block to lose until it allocates again.
    /// .NET 11.0.1 has this fault. https://github.com/dotnet/runtime/pull/134855 corrects it in a later runtime. Once the
    /// oldest runtime that the tests use has that change, the collection here is no longer needed.
    /// </remarks>
    public static long Start()
    {
        GC.Collect(0);
        return GC.GetAllocatedBytesForCurrentThread();
    }
}
