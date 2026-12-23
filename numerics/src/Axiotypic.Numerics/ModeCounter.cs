// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

/// <summary>Finds the most frequent of the values added, and of those the first to reach that frequency.</summary>
internal struct ModeCounter<T>(int capacity)
    where T : struct, INumberBase<T>
{
    // The default hash of a number is fast, but it is easy to choose numbers that share one, and each lookup would then
    // compare them all. This limits how many a lookup can meet before the hash changes to one with random keys.
    private const int MaxDefaultHashes = 1_000;

    private Dictionary<T, long> _counts = new(Math.Min(capacity, MaxDefaultHashes));
    private bool _isSeeded;
    private long _peak;

    /// <summary>Gets whether no value has been added.</summary>
    public readonly bool IsEmpty => _peak == 0;

    /// <summary>Gets the mode of the values added so far.</summary>
    public T Mode { get; private set; }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(T value)
    {
        var count = checked(++CollectionsMarshal.GetValueRefOrAddDefault(_counts, value, out var exists));
        if (count > _peak)
        {
            _peak = count;
            Mode = value;
        }

        if (!exists && !_isSeeded && _counts.Count > MaxDefaultHashes)
        {
            Seed();
        }
    }

    private void Seed()
    {
        _counts = new Dictionary<T, long>(_counts, SeededEqualityComparer<T>.Instance);
        _isSeeded = true;
    }
}
