// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Benchmarking.Suite;

/// <summary>
/// Random numbers for the inputs of a case. A generator of the library would tie the inputs to the version that is
/// timed. This is SplitMix64, from <see href="https://doi.org/10.1145/2714064.2660195">Steele and others (2014)</see>.
/// </summary>
internal sealed class FixedRandom(ulong seed)
{
    private ulong _state = seed;

    /// <summary>Returns a number from 0 up to but not including 1.</summary>
    internal double Next()
    {
        _state += 0x9E3779B97F4A7C15;
        var mixed = _state;
        mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9;
        mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EB;
        return ((mixed ^ (mixed >> 31)) >> 11) * (1.0 / (1UL << 53));
    }

    internal double[] Values(int count) => [.. Enumerable.Range(0, count).Select(_ => Next())];
}
