// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Testing;

/// <summary>Counts the bytes that the current thread allocates, for a test that asserts how many there are.</summary>
internal static class AllocationCounter
{
    /// <summary>
    /// Returns <see cref="GC.GetAllocatedBytesForCurrentThread"/> at a point from which a garbage collection cannot
    /// change it. Subtract the result from a later call to that method on the same thread. If another test in the
    /// project unloads an assembly, and the code uses a cache that the remarks name, use
    /// <see cref="Allocated(Func{object})"/> instead.
    /// </summary>
    /// <remarks>
    /// The runtime gives each thread a block of about 8 KB to allocate from. It counts the whole block, and the method
    /// subtracts the part that is still unused. When a background collection finishes marking, it takes the block away
    /// without correcting the count (void_allocation in the runtime's gc/allocation.cpp), so the unused part then looks
    /// allocated. Any test that runs in parallel can cause such a collection. A generation 0 collection takes the block
    /// away and does correct the count. The thread then has no block to lose until it allocates again.
    /// .NET 11.0.1 has this fault. https://github.com/dotnet/runtime/pull/134855 corrects it in a later runtime. Once the
    /// oldest runtime that the tests use has that change, the collection here is no longer needed.
    /// <para>
    /// This cannot prevent a second cause. The runtime keeps one cache for type casts and one for calls to generic
    /// virtual methods, such as those of a frozen dictionary's alternate lookup. Unloading an assembly drops both
    /// (GCLoaderAllocators in the runtime). The next call that needs one allocates it again on its own thread, which
    /// can take more than 100 KB.
    /// </para>
    /// </remarks>
    public static long Start()
    {
        GC.Collect(0);
        return GC.GetAllocatedBytesForCurrentThread();
    }

    /// <summary>
    /// Returns the bytes that <paramref name="call"/> allocates on this thread, as the median of nine counts. Use it
    /// for code that rents arrays from the shared pool. Use it too for code that uses a runtime cache which another
    /// test in the project can clear by unloading an assembly. One count can then be wrong. The median hides an
    /// allocation that only the first call makes, so keep <see cref="Start"/> for other code.
    /// </summary>
    /// <remarks>
    /// A parallel test can take an array that the code left in the pool, and the pool can drop one after a full
    /// collection. The code then allocates another. A spare array in the pool can instead hide one that the code never
    /// returns, so the smallest count is not safe either. After the thread allocates, a background collection can also
    /// add the unused part of its block, which <see cref="Start"/> cannot prevent.
    /// </remarks>
    /// <param name="call">The code to measure. Its result is kept so that the compiler cannot remove the work.</param>
    public static long Allocated(Func<object> call) => Allocated(() => call, static prepared => prepared());

    /// <summary>
    /// Returns the bytes that <paramref name="call"/> allocates, as <see cref="Allocated(Func{object})"/> does, but
    /// gives each count a new object. Use it for an object that keeps its first result.
    /// </summary>
    /// <param name="prepare">Makes the object for one count. What this allocates is not counted.</param>
    /// <param name="call">The code to measure.</param>
    public static long Allocated<T>(Func<T> prepare, Func<T, object> call)
    {
        var counts = new long[9];
        for (var i = 0; i < counts.Length; i++)
        {
            var prepared = prepare();
            var before = Start();
            GC.KeepAlive(call(prepared));
            counts[i] = GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Array.Sort(counts);
        return counts[counts.Length / 2];
    }
}
