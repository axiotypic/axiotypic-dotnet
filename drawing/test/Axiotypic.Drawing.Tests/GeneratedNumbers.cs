// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Tests;

/// <summary>Numbers that look random and are the same on every run and platform.</summary>
internal sealed class GeneratedNumbers(ulong seed)
{
    private ulong _state = seed;

    /// <summary>Gets the next number between two limits.</summary>
    internal double Next(double low, double high)
    {
        // SplitMix64, by Sebastiano Vigna, which he placed in the public domain.
        _state += 0x9E3779B97F4A7C15;
        var z = _state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
        z ^= z >> 31;
        return low + ((high - low) * ((z >> 11) * (1.0 / (1UL << 53))));
    }
}
