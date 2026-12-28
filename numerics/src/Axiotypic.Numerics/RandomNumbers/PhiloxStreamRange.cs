// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.RandomNumbers;

/// <summary>A contiguous assignment of logical jobs under one Philox key, independent of worker order.</summary>
public sealed record PhiloxStreamRange
{
    /// <summary>Assigns a nonempty range of children. Both endpoints and the run must fit in unsigned 32-bit words.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The operation, run or child range is invalid.</exception>
    public PhiloxStreamRange(ulong seed, RandomStreamOperation operation, long count, long run = 0, long first = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(first);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(first, (long)uint.MaxValue);
        PhiloxStreams.Validate(operation, run, first);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, uint.MaxValue - first + 1);
        (Seed, Operation, Run, First, Count) = (seed, operation, run, first, count);
    }

    /// <summary>Gets the generator and key layout.</summary>
    public string Scheme { get; } = PhiloxStreams.Scheme;
    /// <summary>Gets the unsigned seed.</summary>
    public ulong Seed { get; }
    /// <summary>Gets the permanent operation ID.</summary>
    public RandomStreamOperation Operation { get; }
    /// <summary>Gets the run index.</summary>
    public long Run { get; }
    /// <summary>Gets the first child index, inclusive.</summary>
    public long First { get; }
    /// <summary>Gets the number of children.</summary>
    public long Count { get; }

    /// <summary>Returns the shared children, or null for disjoint assignments.</summary>
    public PhiloxStreamRange? Intersect(PhiloxStreamRange other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var start = Math.Max(First, other.First);
        var end = Math.Min(First + Count, other.First + other.Count);
        return Seed == other.Seed && Operation == other.Operation && Run == other.Run && start < end
            ? new(Seed, Operation, end - start, Run, start) : null;
    }
}
